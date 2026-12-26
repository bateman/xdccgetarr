//! XG's objects in memory, with every column of the store, and what changed since the last tick.
//! Nothing is ever removed here, so an index path names an object for good.

use std::collections::BTreeMap;
use std::time::{SystemTime, UNIX_EPOCH};

/// A .NET `DateTime.ToBinary()`, kept as the store has it: two bits of kind, then 100 ns ticks since
/// year 1. A local time is stored as its UTC ticks. A time of no kind (written by XG 3.3) would need
/// the time zone: the proof takes it for UTC, the port must not.
#[derive(Clone, Copy, PartialEq, Debug)]
pub struct NetDate(pub i64);

const UNIX_EPOCH_TICKS: i64 = 621_355_968_000_000_000;
const YEAR_2000_TICKS: i64 = 630_822_816_000_000_000;
const MAX_TICKS: i64 = 3_155_378_975_999_999_999;
const TICKS_PER_SECOND: i64 = 10_000_000;

impl NetDate {
    /// `DateTime.MinValue.ToUniversalTime()`: it never happened
    pub const NEVER: NetDate = NetDate(1 << 62);

    /// `DateTime.Now`
    pub fn now() -> NetDate {
        let since = SystemTime::now().duration_since(UNIX_EPOCH).unwrap_or_default();
        let ticks = UNIX_EPOCH_TICKS + (since.as_nanos() / 100) as i64;
        NetDate(ticks | i64::MIN)
    }

    /// As /api/v1 writes it: ISO 8601 in UTC without trailing zeros, nothing for a year before 2000.
    pub fn iso(self) -> Option<String> {
        let ticks = self.0 & ((1 << 62) - 1);
        if !(YEAR_2000_TICKS..=MAX_TICKS).contains(&ticks) {
            return None;
        }
        let seconds = (ticks - UNIX_EPOCH_TICKS) / TICKS_PER_SECOND;
        let (days, time) = (seconds.div_euclid(86_400), seconds.rem_euclid(86_400));
        // days to a civil date, eras of 400 years from 0000-03-01
        let z = days + 719_468;
        let era = z.div_euclid(146_097);
        let doe = z.rem_euclid(146_097);
        let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
        let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
        let mp = (5 * doy + 2) / 153;
        let day = doy - (153 * mp + 2) / 5 + 1;
        let month = if mp < 10 { mp + 3 } else { mp - 9 };
        let year = yoe + era * 400 + i64::from(month <= 2);
        let mut text = format!(
            "{year:04}-{month:02}-{day:02}T{:02}:{:02}:{:02}",
            time / 3600,
            time / 60 % 60,
            time % 60
        );
        let fraction = ticks % TICKS_PER_SECOND;
        if fraction > 0 {
            text.push('.');
            text.push_str(format!("{fraction:07}").trim_end_matches('0'));
        }
        text.push('Z');
        Some(text)
    }
}

/// The columns every table has.
pub struct Common {
    pub guid: uuid::Uuid,
    pub name: Box<str>,
    pub enabled: bool,
    pub enabled_time: NetDate,
    pub connected_time: NetDate,
    /// not stored
    pub connected: bool,
}

impl Common {
    pub fn new(name: &str) -> Common {
        Common {
            guid: uuid::Uuid::new_v4(),
            name: name.into(),
            enabled: false,
            enabled_time: NetDate::NEVER,
            connected_time: NetDate::NEVER,
            connected: false,
        }
    }
}

pub struct Server {
    pub common: Common,
    pub port: u16,
    pub channels: Vec<Channel>,
}

pub struct Channel {
    pub common: Common,
    pub topic: Option<Box<str>>,
    pub user_count: i32,
    pub ask_for_version: bool,
    pub message_after_connect: Option<Box<str>>,
    pub bots: Vec<Bot>,
}

pub struct Bot {
    pub common: Common,
    pub last_message: Option<Box<str>>,
    pub last_message_time: NetDate,
    pub last_contact: NetDate,
    pub info_speed_max: i64,
    pub info_speed_current: i64,
    pub info_slot_total: i32,
    pub info_slot_current: i32,
    pub info_queue_total: i32,
    pub info_queue_current: i32,
    pub passive_dcc_time: NetDate,
    pub packets: Vec<Packet>,
}

pub struct Packet {
    pub common: Common,
    pub id: i32,
    pub size: i64,
    pub real_size: i64,
    pub real_name: Option<Box<str>>,
    pub last_updated: NetDate,
    pub last_mentioned: NetDate,
}

impl Packet {
    pub fn title(&self) -> &str {
        match &self.real_name {
            Some(name) if !name.trim().is_empty() => name,
            _ => &self.common.name,
        }
    }

    pub fn best_size(&self) -> i64 {
        if self.real_size > 0 { self.real_size } else { self.size }
    }
}

/// Where an object is: the indexes of its server, channel, bot and packet.
#[derive(Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub enum Key {
    Server(usize),
    Channel(usize, usize),
    Bot(usize, usize, usize),
    Packet(usize, usize, usize, usize),
}

#[derive(Default)]
pub struct Model {
    pub servers: Vec<Server>,
    /// what changed since the last tick, parents first; true for a new object
    pub changed: BTreeMap<Key, bool>,
}

impl Model {
    pub fn touch(&mut self, key: Key) {
        self.changed.entry(key).or_insert(false);
    }

    pub fn added(&mut self, key: Key) {
        self.changed.insert(key, true);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn dates_read_as_dotnet_wrote_them() {
        // new DateTime(2026, 12, 22, 10, 15, 0, Utc).AddTicks(1234500).ToBinary()
        let ticks = UNIX_EPOCH_TICKS + 1_797_934_500 * TICKS_PER_SECOND + 1_234_500;
        assert_eq!(NetDate(ticks | 1 << 62).iso().unwrap(), "2026-12-22T10:15:00.12345Z");
        assert_eq!(NetDate(ticks | i64::MIN).iso().unwrap(), "2026-12-22T10:15:00.12345Z");
        assert_eq!(
            NetDate((YEAR_2000_TICKS + 59 * 86_400 * TICKS_PER_SECOND) | 1 << 62)
                .iso()
                .unwrap(),
            "2000-02-29T00:00:00Z"
        );
        assert_eq!(NetDate::NEVER.iso(), None);
        assert_eq!(NetDate(0).iso(), None);
        // MinValue in a zone east of Greenwich: below zero, wrapped
        assert_eq!(NetDate(i64::MIN | ((1 << 62) - 36_000_000_000)).iso(), None);
        assert!(NetDate::now().0 < 0 && NetDate::now().iso().is_some());
    }
}
