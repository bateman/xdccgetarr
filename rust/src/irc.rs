//! One IRC connection per server, enough to be connected, join and index what bots announce.
//! Only loopback addresses: the proof must never reach a real network.

use std::error::Error;
use std::net::{IpAddr, Ipv4Addr};
use std::sync::{Arc, LazyLock};
use std::time::Duration;

use regex::{Regex, RegexBuilder};
use tokio::io::{AsyncBufReadExt, AsyncRead, AsyncReadExt, AsyncWrite, AsyncWriteExt, BufReader};
use tokio::net::TcpStream;
use tokio_rustls::TlsConnector;
use tokio_rustls::rustls::client::danger::{HandshakeSignatureValid, ServerCertVerified, ServerCertVerifier};
use tokio_rustls::rustls::crypto::{CryptoProvider, aws_lc_rs, verify_tls12_signature, verify_tls13_signature};
use tokio_rustls::rustls::pki_types::{CertificateDer, ServerName, UnixTime};
use tokio_rustls::rustls::{ClientConfig, DigitallySignedStruct, Error as TlsError, SignatureScheme};

use crate::App;
use crate::model::{Bot, Common, Key, Model, NetDate, Packet};

type Result<T> = std::result::Result<T, Box<dyn Error + Send + Sync>>;

/// SmartIrc4net's SendDelay
const SEND_DELAY: Duration = Duration::from_millis(200);
const RECONNECT_DELAY: Duration = Duration::from_secs(15);
const SHORT_CONNECTION: Duration = Duration::from_secs(10);
const PING_INTERVAL: Duration = Duration::from_secs(60);
const SILENCE: Duration = Duration::from_secs(300);
/// a server that never ends its line must not fill the memory
const MAX_LINE: u64 = 16 * 1024;

const NICK: &str = "xgproof";

pub async fn run(app: Arc<App>, s: usize) {
    let (name, port) = {
        let model = app.model.lock().unwrap();
        (model.servers[s].common.name.to_string(), model.servers[s].port)
    };
    let tls = port == 6697 || name.starts_with("ircs://");
    let Some(address) = loopback(name.trim_start_matches("ircs://")) else {
        eprintln!("irc: {name} is not this host: the proof does not connect to it");
        return;
    };
    loop {
        let began = tokio::time::Instant::now();
        let result = async {
            let stream = TcpStream::connect((address, port)).await?;
            if tls {
                let stream = connector()?
                    .connect(ServerName::IpAddress(address.into()), stream)
                    .await?;
                session(&app, s, stream).await
            } else {
                session(&app, s, stream).await
            }
        }
        .await;
        eprintln!(
            "irc: {name}:{port} disconnected: {}",
            result.err().map_or("closed".into(), |e| e.to_string())
        );
        offline(&mut app.model.lock().unwrap(), s);
        // as XG: at once after a connection that lasted, slowly while there is none
        if began.elapsed() < SHORT_CONNECTION {
            tokio::time::sleep(RECONNECT_DELAY).await;
        }
    }
}

fn loopback(host: &str) -> Option<IpAddr> {
    if host == "localhost" {
        return Some(Ipv4Addr::LOCALHOST.into());
    }
    host.parse::<IpAddr>().ok().filter(IpAddr::is_loopback)
}

fn offline(model: &mut Model, s: usize) {
    model.servers[s].common.connected = false;
    model.touch(Key::Server(s));
    for c in 0..model.servers[s].channels.len() {
        let channel = &mut model.servers[s].channels[c];
        if channel.common.connected {
            channel.common.connected = false;
            model.touch(Key::Channel(s, c));
        }
        for b in 0..model.servers[s].channels[c].bots.len() {
            let bot = &mut model.servers[s].channels[c].bots[b];
            if bot.common.connected {
                bot.common.connected = false;
                model.touch(Key::Bot(s, c, b));
            }
        }
    }
}

async fn session<S: AsyncRead + AsyncWrite + Unpin>(app: &App, s: usize, stream: S) -> Result<()> {
    let (reader, mut writer) = tokio::io::split(stream);
    let mut reader = BufReader::new(reader);
    let mut ping = tokio::time::interval(PING_INTERVAL);
    ping.tick().await;
    writer
        .write_all(format!("NICK {NICK}\r\nUSER {NICK} 0 * :{NICK}\r\n").as_bytes())
        .await?;
    let mut line = Vec::new();
    let mut heard = tokio::time::Instant::now();
    loop {
        // a tick in the middle of a line keeps its start in `line`
        let mut limited = (&mut reader).take(MAX_LINE - line.len() as u64);
        tokio::select! {
            read = limited.read_until(b'\n', &mut line) => {
                if read? == 0 {
                    return if line.is_empty() { Ok(()) } else { Err("the last line has no end".into()) };
                }
                if line.last() != Some(&b'\n') {
                    if line.len() as u64 >= MAX_LINE {
                        return Err("a line is too long".into());
                    }
                    continue;
                }
                heard = tokio::time::Instant::now();
                let answers = on_line(&mut app.model.lock().unwrap(), s, String::from_utf8_lossy(&line).trim_end());
                line.clear();
                for answer in answers {
                    writer.write_all(answer.as_bytes()).await?;
                    tokio::time::sleep(SEND_DELAY).await;
                }
            }
            _ = ping.tick() => {
                if heard.elapsed() > SILENCE {
                    return Err("the server is silent".into());
                }
                writer.write_all(b"PING :xg\r\n").await?;
            }
        }
    }
}

/// What a line of the server changes, and what to answer.
fn on_line(model: &mut Model, s: usize, line: &str) -> Vec<String> {
    let (source, rest) = match line.strip_prefix(':') {
        Some(line) => line.split_once(' ').unwrap_or((line, "")),
        None => ("", line),
    };
    let (head, text) = rest
        .split_once(" :")
        .map_or((rest, None), |(head, text)| (head, Some(text)));
    let mut words = head.split(' ').filter(|word| !word.is_empty());
    let command = words.next().unwrap_or("");
    let words: Vec<&str> = words.chain(text).collect();
    let nick = source.split('!').next().unwrap_or("");
    match (command, &words[..]) {
        ("PING", [token, ..]) => return vec![format!("PONG :{token}\r\n")],
        ("001", _) => {
            model.servers[s].common.connected = true;
            model.touch(Key::Server(s));
            let names: Vec<&str> = model.servers[s]
                .channels
                .iter()
                .filter(|c| c.common.enabled)
                .map(|c| &*c.common.name)
                .collect();
            if !names.is_empty() {
                return vec![format!("JOIN {}\r\n", names.join(","))];
            }
        }
        ("JOIN", [channel, ..]) if nick == NICK => {
            if let Some(c) = channel_index(model, s, channel) {
                let channel = &mut model.servers[s].channels[c];
                channel.common.connected = true;
                channel.user_count = 0;
                model.touch(Key::Channel(s, c));
            }
        }
        ("332", [_, channel, topic]) => {
            if let Some(c) = channel_index(model, s, channel) {
                model.servers[s].channels[c].topic = Some((*topic).into());
                model.touch(Key::Channel(s, c));
            }
        }
        ("353", [_, _, channel, names]) => {
            if let Some(c) = channel_index(model, s, channel) {
                for name in names.split_whitespace() {
                    model.servers[s].channels[c].user_count += 1;
                    let name = name.trim_start_matches(['+', '@']);
                    if let Some(b) = bot_index(model, s, c, name) {
                        model.servers[s].channels[c].bots[b].common.connected = true;
                        model.touch(Key::Bot(s, c, b));
                    }
                }
                model.touch(Key::Channel(s, c));
            }
        }
        ("PRIVMSG", [channel, text]) => {
            if let Some(c) = channel_index(model, s, channel)
                && let Some((id, size, name)) = announcement(text)
            {
                announced(model, s, c, nick, id, size, &name);
            }
        }
        _ => {}
    }
    Vec::new()
}

fn channel_index(model: &Model, s: usize, name: &str) -> Option<usize> {
    model.servers[s]
        .channels
        .iter()
        .position(|c| c.common.name.eq_ignore_ascii_case(name))
}

fn bot_index(model: &Model, s: usize, c: usize, name: &str) -> Option<usize> {
    model.servers[s].channels[c]
        .bots
        .iter()
        .position(|b| b.common.name.eq_ignore_ascii_case(name))
}

/// XG.Plugin.Irc's Parser.Types.Info.Packet, the expression as it is there
static ANNOUNCEMENT: LazyLock<Regex> = LazyLock::new(|| {
    RegexBuilder::new(
        r"#(?<pack_id>\d+)(\u0240|)\s+(\d*)x\s+\[\s*(?<pack_size>[<>\d.]+)(?<pack_add>[BbGgiKMs]+)\]\s+(?<pack_name>.*)",
    )
    .case_insensitive(true)
    .build()
    .unwrap()
});
static IRC_CODES: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"[\x02\x1F\x0F\x16]|\x03(\d\d?(,\d\d?)?)?").unwrap());
static NOT_IN_NAMES: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"[^\p{L}\p{M}\p{N},.;:_\(\)\[\]'&+!\s-]").unwrap());

fn announcement(text: &str) -> Option<(i32, i64, String)> {
    let text = IRC_CODES.replace_all(text, "");
    let found = ANNOUNCEMENT.captures(text.trim())?;
    let number: f64 = found["pack_size"].replace(['<', '>'], "").parse().unwrap_or(0.0);
    let factor = match found["pack_add"].to_lowercase().as_str() {
        "k" | "kb" => 1024.0,
        "m" | "mb" => 1024.0 * 1024.0,
        "g" | "gb" => 1024.0 * 1024.0 * 1024.0,
        _ => 0.0,
    };
    let name = found["pack_name"].trim().replace("  ", " ");
    Some((
        found["pack_id"].parse().ok()?,
        (number * factor) as i64,
        NOT_IN_NAMES.replace_all(&name, "").trim().into(),
    ))
}

fn announced(model: &mut Model, s: usize, c: usize, nick: &str, id: i32, size: i64, name: &str) {
    let now = NetDate::now();
    let b = bot_index(model, s, c, nick).unwrap_or_else(|| {
        let bots = &mut model.servers[s].channels[c].bots;
        bots.push(Bot {
            common: Common {
                connected: true,
                ..Common::new(nick)
            },
            last_message: Some("initial creation".into()),
            last_message_time: now,
            last_contact: now,
            info_speed_max: 0,
            info_speed_current: 0,
            info_slot_total: 0,
            info_slot_current: 0,
            info_queue_total: 0,
            info_queue_current: 0,
            passive_dcc_time: NetDate::NEVER,
            packets: Vec::new(),
        });
        let b = bots.len() - 1;
        model.added(Key::Bot(s, c, b));
        model.touch(Key::Channel(s, c));
        b
    });
    let bot = &mut model.servers[s].channels[c].bots[b];
    match bot.packets.iter().position(|p| p.id == id) {
        Some(p) => {
            let packet = &mut bot.packets[p];
            packet.last_mentioned = now;
            packet.size = size;
            if *packet.common.name != *name {
                packet.common.name = name.into();
                packet.last_updated = now;
            }
            model.touch(Key::Packet(s, c, b, p));
        }
        None => {
            bot.packets.push(Packet {
                common: Common::new(name),
                id,
                size,
                real_size: 0,
                real_name: Some("".into()),
                last_updated: now,
                last_mentioned: now,
            });
            let p = bot.packets.len() - 1;
            model.added(Key::Packet(s, c, b, p));
            // its packet count
            model.touch(Key::Bot(s, c, b));
        }
    }
}

/// Takes any certificate, as XG does for localhost and 127.0.0.1, the only hosts the proof connects
/// to; the signatures of the handshake are checked. The port needs XG's certificate rules here.
#[derive(Debug)]
struct Loopback(Arc<CryptoProvider>);

impl ServerCertVerifier for Loopback {
    fn verify_server_cert(
        &self,
        _: &CertificateDer,
        _: &[CertificateDer],
        name: &ServerName,
        _: &[u8],
        _: UnixTime,
    ) -> std::result::Result<ServerCertVerified, TlsError> {
        match name {
            ServerName::IpAddress(ip) if IpAddr::from(*ip).is_loopback() => Ok(ServerCertVerified::assertion()),
            _ => Err(TlsError::General("not a loopback address".into())),
        }
    }

    fn verify_tls12_signature(
        &self,
        message: &[u8],
        certificate: &CertificateDer,
        signature: &DigitallySignedStruct,
    ) -> std::result::Result<HandshakeSignatureValid, TlsError> {
        verify_tls12_signature(
            message,
            certificate,
            signature,
            &self.0.signature_verification_algorithms,
        )
    }

    fn verify_tls13_signature(
        &self,
        message: &[u8],
        certificate: &CertificateDer,
        signature: &DigitallySignedStruct,
    ) -> std::result::Result<HandshakeSignatureValid, TlsError> {
        verify_tls13_signature(
            message,
            certificate,
            signature,
            &self.0.signature_verification_algorithms,
        )
    }

    fn supported_verify_schemes(&self) -> Vec<SignatureScheme> {
        self.0.signature_verification_algorithms.supported_schemes()
    }
}

fn connector() -> Result<TlsConnector> {
    let provider = Arc::new(aws_lc_rs::default_provider());
    let config = ClientConfig::builder_with_provider(provider.clone())
        .with_safe_default_protocol_versions()?
        .dangerous()
        .with_custom_certificate_verifier(Arc::new(Loopback(provider)))
        .with_no_client_auth();
    Ok(TlsConnector::from(Arc::new(config)))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn announcements_parse_as_in_xg() {
        assert_eq!(
            announcement("\x02#8 \x02  0x [1.0M] Tom.&.Jerry's.Café.2019.720p.mkv"),
            Some((8, 1 << 20, "Tom.&.Jerry's.Café.2019.720p.mkv".into()))
        );
        assert_eq!(
            announcement("#12  3x [<1.5G] \x0304,01A|B \x0F"),
            Some((12, 3 << 29, "AB".into()))
        );
        assert_eq!(announcement("** 8 packs **  1 of 1 slot open"), None);
        assert_eq!(announcement("#99999999999  0x [1M] too.big"), None);
    }

    #[test]
    fn only_this_host() {
        assert!(loopback("127.0.0.2").is_some() && loopback("localhost").is_some());
        assert!(loopback("192.0.2.1").is_none() && loopback("irc.example.org").is_none());
    }
}
