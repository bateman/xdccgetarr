//! xgobjects.sqlite as XG's SqliteStore writes it: same schema version, same pragmas, same values.

use std::collections::HashMap;
use std::error::Error;
use std::path::Path;

use rusqlite::{Connection, OpenFlags, Row, ToSql};

use crate::model::{Bot, Channel, Common, Key, Model, NetDate, Packet, Server};

const SCHEMA_VERSION: i64 = 1;
const SCHEMA: &str = include_str!("schema.sql");

type Result<T> = std::result::Result<T, Box<dyn Error + Send + Sync>>;

/// One statement and its values, ready for the writer: the model stays unlocked while SQLite works.
pub type Write = (&'static str, Vec<Box<dyn ToSql + Send>>);

pub struct Store {
    connection: Connection,
}

/// An empty store at `path`, where there must be none.
pub fn create(path: &Path) -> Result<Connection> {
    let mut connection = Connection::open(path)?;
    connection.pragma_update(None, "journal_mode", "WAL")?;
    let transaction = connection.transaction()?;
    transaction.execute_batch(SCHEMA)?;
    transaction.pragma_update(None, "user_version", SCHEMA_VERSION)?;
    transaction.commit()?;
    Ok(connection)
}

impl Store {
    pub fn open(path: &str) -> Result<Store> {
        let connection = Connection::open_with_flags(
            path,
            OpenFlags::SQLITE_OPEN_READ_WRITE | OpenFlags::SQLITE_OPEN_NO_MUTEX,
        )?;
        let mode: String = connection.query_row("PRAGMA journal_mode = WAL", [], |row| row.get(0))?;
        if mode != "wal" {
            return Err(format!("SQLite refused WAL mode ({mode})").into());
        }
        connection.execute_batch("PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON")?;
        let version: i64 = connection.query_row("PRAGMA user_version", [], |row| row.get(0))?;
        if version != SCHEMA_VERSION {
            return Err(format!("schema version {version}, not {SCHEMA_VERSION}").into());
        }
        Ok(Store { connection })
    }

    pub fn load(&self) -> Result<Model> {
        let mut model = Model::default();
        // the parents' GUIDs, and where they are
        let mut servers = HashMap::new();
        let mut channels = HashMap::new();
        let mut bots = HashMap::new();

        let mut query = self
            .connection
            .prepare("SELECT guid, name, enabled, enabled_time, connected_time, port FROM server ORDER BY rowid")?;
        let mut rows = query.query([])?;
        while let Some(row) = rows.next()? {
            let server = Server {
                common: common(row)?,
                port: row.get(5)?,
                channels: Vec::new(),
            };
            servers.insert(server.common.guid, model.servers.len());
            model.servers.push(server);
        }

        let mut query = self.connection.prepare(
            "SELECT guid, name, enabled, enabled_time, connected_time, server_guid, topic, user_count,
                ask_for_version, message_after_connect FROM channel ORDER BY rowid",
        )?;
        let mut rows = query.query([])?;
        while let Some(row) = rows.next()? {
            let s = servers[&guid(row, 5)?];
            let channel = Channel {
                common: common(row)?,
                topic: row.get(6)?,
                user_count: row.get(7)?,
                ask_for_version: row.get(8)?,
                message_after_connect: row.get(9)?,
                bots: Vec::new(),
            };
            let list = &mut model.servers[s].channels;
            channels.insert(channel.common.guid, (s, list.len()));
            list.push(channel);
        }

        let mut query = self.connection.prepare(
            "SELECT guid, name, enabled, enabled_time, connected_time, channel_guid, last_message, last_message_time,
                last_contact, info_speed_max, info_speed_current, info_slot_total, info_slot_current,
                info_queue_total, info_queue_current, passive_dcc_time FROM bot ORDER BY rowid",
        )?;
        let mut rows = query.query([])?;
        while let Some(row) = rows.next()? {
            let (s, c) = channels[&guid(row, 5)?];
            let bot = Bot {
                common: common(row)?,
                last_message: row.get(6)?,
                last_message_time: NetDate(row.get(7)?),
                last_contact: NetDate(row.get(8)?),
                info_speed_max: row.get(9)?,
                info_speed_current: row.get(10)?,
                info_slot_total: row.get(11)?,
                info_slot_current: row.get(12)?,
                info_queue_total: row.get(13)?,
                info_queue_current: row.get(14)?,
                passive_dcc_time: NetDate(row.get(15)?),
                packets: Vec::new(),
            };
            let list = &mut model.servers[s].channels[c].bots;
            bots.insert(bot.common.guid, (s, c, list.len()));
            list.push(bot);
        }

        let mut query = self.connection.prepare(
            "SELECT guid, name, enabled, enabled_time, connected_time, bot_guid, id, size, real_size, real_name,
                last_updated, last_mentioned FROM packet ORDER BY rowid",
        )?;
        let mut rows = query.query([])?;
        while let Some(row) = rows.next()? {
            let (s, c, b) = bots[&guid(row, 5)?];
            model.servers[s].channels[c].bots[b].packets.push(Packet {
                common: common(row)?,
                id: row.get(6)?,
                size: row.get(7)?,
                real_size: row.get(8)?,
                real_name: row.get(9)?,
                last_updated: NetDate(row.get(10)?),
                last_mentioned: NetDate(row.get(11)?),
            });
        }
        Ok(model)
    }

    /// One batch in one transaction, as XG's writer thread does.
    pub fn write(&mut self, batch: &[Write]) -> rusqlite::Result<()> {
        let transaction = self.connection.transaction()?;
        for (sql, values) in batch {
            let values: Vec<&dyn ToSql> = values.iter().map(|value| &**value as &dyn ToSql).collect();
            transaction.prepare_cached(sql)?.execute(&values[..])?;
        }
        transaction.commit()
    }
}

/// The first five columns of every query.
fn common(row: &Row) -> Result<Common> {
    Ok(Common {
        guid: guid(row, 0)?,
        name: row.get::<_, Option<Box<str>>>(1)?.unwrap_or_default(),
        enabled: row.get(2)?,
        enabled_time: NetDate(row.get(3)?),
        connected_time: NetDate(row.get(4)?),
        connected: false,
    })
}

fn guid(row: &Row, column: usize) -> Result<uuid::Uuid> {
    Ok(uuid::Uuid::try_parse(row.get_ref(column)?.as_str()?)?)
}

macro_rules! values {
    ($($value:expr),* $(,)?) => { vec![$(Box::new($value) as Box<dyn ToSql + Send>),*] };
}

/// What to write for a changed object. A GUID goes in as XG's: lowercase text with dashes.
pub fn row(model: &Model, key: Key) -> Option<Write> {
    match key {
        // the proof changes nothing of a server that is stored
        Key::Server(_) => None,
        Key::Channel(s, c) => {
            let channel = &model.servers[s].channels[c];
            Some((
                "UPDATE channel SET topic = ?2, user_count = ?3 WHERE guid = ?1",
                values![
                    channel.common.guid.to_string(),
                    channel.topic.clone(),
                    channel.user_count
                ],
            ))
        }
        Key::Bot(s, c, b) => {
            let channel = &model.servers[s].channels[c];
            let bot = &channel.bots[b];
            Some((
                "INSERT INTO bot (guid, channel_guid, name, enabled, enabled_time, connected_time, last_message,
                    last_message_time, last_contact, info_speed_max, info_speed_current, info_slot_total,
                    info_slot_current, info_queue_total, info_queue_current, passive_dcc_time)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14, ?15, ?16)
                ON CONFLICT (guid) DO UPDATE SET last_contact = excluded.last_contact",
                values![
                    bot.common.guid.to_string(),
                    channel.common.guid.to_string(),
                    bot.common.name.clone(),
                    bot.common.enabled,
                    bot.common.enabled_time.0,
                    bot.common.connected_time.0,
                    bot.last_message.clone(),
                    bot.last_message_time.0,
                    bot.last_contact.0,
                    bot.info_speed_max,
                    bot.info_speed_current,
                    bot.info_slot_total,
                    bot.info_slot_current,
                    bot.info_queue_total,
                    bot.info_queue_current,
                    bot.passive_dcc_time.0,
                ],
            ))
        }
        Key::Packet(s, c, b, p) => {
            let bot = &model.servers[s].channels[c].bots[b];
            let packet = &bot.packets[p];
            Some((
                "INSERT INTO packet (guid, bot_guid, name, enabled, enabled_time, connected_time, id, size, real_size,
                    real_name, last_updated, last_mentioned)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12)
                ON CONFLICT (guid) DO UPDATE SET name = excluded.name, size = excluded.size,
                    last_updated = excluded.last_updated, last_mentioned = excluded.last_mentioned",
                values![
                    packet.common.guid.to_string(),
                    bot.common.guid.to_string(),
                    packet.common.name.clone(),
                    packet.common.enabled,
                    packet.common.enabled_time.0,
                    packet.common.connected_time.0,
                    packet.id,
                    packet.size,
                    packet.real_size,
                    packet.real_name.clone(),
                    packet.last_updated.0,
                    packet.last_mentioned.0,
                ],
            ))
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Until the port replaces it, the .NET version must find the tables it knows.
    #[test]
    fn the_schema_is_that_of_dotnet() {
        let source = include_str!("../../XG.DB/SqliteStore.cs").replace('\r', "");
        let text = |name: &str| {
            let (_, rest) = source.split_once(&format!("const string {name} = @\"\n")).unwrap();
            rest.split_once("\";").unwrap().0.to_string()
        };
        assert_eq!(SCHEMA, text("Schema") + &text("HistorySchema"));
    }
}
