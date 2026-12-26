//! A few answers of /api/v1, the messages hub and the files of ui/dist, on 127.0.0.1 only and
//! without a login: the port must have XG's login, Allowed Hosts and lockout in front of all this.

use std::cmp::Ordering;
use std::sync::Arc;
use std::time::Duration;

use axum::Router;
use axum::extract::ws::{Message, WebSocket, WebSocketUpgrade};
use axum::extract::{Query, Request, State};
use axum::http::{HeaderMap, StatusCode, header};
use axum::middleware::{Next, from_fn};
use axum::response::{IntoResponse, Response};
use axum::routing::{get, post};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};
use tokio::sync::broadcast;
use tokio::time::{Instant, interval, sleep_until, timeout};
use tower_http::services::{ServeDir, ServeFile};

use crate::App;
use crate::model::{Bot, Channel, Key, Model, Packet, Server};

pub fn router(app: Arc<App>, ui: &str) -> Router {
    let v1 = Router::new()
        .route("/servers", get(servers))
        .route("/channels", get(channels))
        .route("/bots", get(bots))
        .route("/packets", get(packets))
        .fallback(|| async { StatusCode::NOT_FOUND })
        .layer(from_fn(csrf_header));
    let files = ServeDir::new(ui).fallback(ServeFile::new(format!("{ui}/index.html")));
    Router::new()
        .route("/api/v1/auth", get(auth))
        .nest("/api/v1", v1)
        .route("/signalr/messages/negotiate", post(negotiate))
        .route("/signalr/messages", get(hub))
        .fallback_service(files)
        .layer(from_fn(this_host))
        .with_state(app)
}

fn answer(status: StatusCode, body: &impl Serialize) -> Response {
    match serde_json::to_vec(body) {
        Ok(body) => (
            status,
            [(header::CONTENT_TYPE, "application/json; charset=utf-8")],
            body,
        )
            .into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

fn error(status: StatusCode, message: &str) -> Response {
    answer(status, &json!({ "message": message }))
}

/// Allowed Hosts, fixed: a page whose name was made to point at 127.0.0.1 must not read what has no login.
async fn this_host(request: Request, next: Next) -> Response {
    if !names_this_host(request.headers()) {
        return StatusCode::BAD_REQUEST.into_response();
    }
    next.run(request).await
}

fn names_this_host(headers: &HeaderMap) -> bool {
    let host = headers
        .get(header::HOST)
        .and_then(|host| host.to_str().ok())
        .unwrap_or("");
    let name = host.rsplit_once(':').map_or(host, |(name, _)| name);
    name == "127.0.0.1" || name.eq_ignore_ascii_case("localhost")
}

/// XG wants it on every request but GET /auth.
async fn csrf_header(request: Request, next: Next) -> Response {
    if request
        .headers()
        .get("x-requested-with")
        .is_none_or(|value| value.is_empty())
    {
        return error(StatusCode::FORBIDDEN, "Writes need the X-Requested-With header");
    }
    next.run(request).await
}

async fn auth() -> Response {
    answer(
        StatusCode::OK,
        &json!({ "loggedIn": true, "authenticationMethod": "forms", "loginRequired": false, "passwordIsDefault": false }),
    )
}

// XG.Plugin.Webserver/V1/Resources.cs: the fields in its order

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct ServerResource<'a> {
    guid: String,
    name: &'a str,
    port: u16,
    enabled: bool,
    connected: bool,
    error_code: Option<&'a str>,
    channel_count: usize,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct ChannelResource<'a> {
    guid: String,
    server_guid: String,
    name: &'a str,
    enabled: bool,
    connected: bool,
    user_count: i32,
    topic: Option<&'a str>,
    error_code: Option<i32>,
    bot_count: usize,
    ask_for_version: bool,
    message_after_connect: Option<&'a str>,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct BotResource<'a> {
    guid: String,
    channel_guid: String,
    name: &'a str,
    enabled: bool,
    connected: bool,
    state: &'a str,
    queue_position: i32,
    queue_time: i32,
    speed: i64,
    packet_count: usize,
    last_message: Option<&'a str>,
    last_message_time: Option<String>,
    last_contact: Option<String>,
    info_speed_max: i64,
    info_speed_current: i64,
    info_slot_total: i32,
    info_slot_current: i32,
    info_queue_total: i32,
    info_queue_current: i32,
    has_network_problems: bool,
    offers_passive_dcc_only: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct PacketResource<'a> {
    guid: String,
    bot_guid: String,
    bot_name: &'a str,
    channel_name: &'a str,
    server_name: &'a str,
    id: i32,
    name: &'a str,
    size: i64,
    enabled: bool,
    connected: bool,
    last_updated: Option<String>,
    last_mentioned: Option<String>,
    downloading: bool,
    progress: f64,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct Page<'a> {
    page: usize,
    page_size: usize,
    sort_key: &'a str,
    sort_direction: &'a str,
    total_records: usize,
    records: Vec<PacketResource<'a>>,
}

fn server_resource(server: &Server) -> ServerResource<'_> {
    ServerResource {
        guid: server.common.guid.to_string(),
        name: &server.common.name,
        port: server.port,
        enabled: server.common.enabled,
        connected: server.common.connected,
        error_code: None,
        channel_count: server.channels.len(),
    }
}

fn channel_resource<'a>(server: &Server, channel: &'a Channel) -> ChannelResource<'a> {
    ChannelResource {
        guid: channel.common.guid.to_string(),
        server_guid: server.common.guid.to_string(),
        name: &channel.common.name,
        enabled: channel.common.enabled,
        connected: channel.common.connected,
        user_count: channel.user_count,
        topic: channel.topic.as_deref(),
        error_code: None,
        bot_count: channel.bots.len(),
        ask_for_version: channel.ask_for_version,
        message_after_connect: channel
            .message_after_connect
            .as_deref()
            .filter(|m| !m.trim().is_empty()),
    }
}

fn bot_resource<'a>(channel: &Channel, bot: &'a Bot) -> BotResource<'a> {
    BotResource {
        guid: bot.common.guid.to_string(),
        channel_guid: channel.common.guid.to_string(),
        name: &bot.common.name,
        enabled: bot.common.enabled,
        connected: bot.common.connected,
        state: "idle",
        queue_position: 0,
        queue_time: 0,
        speed: 0,
        packet_count: bot.packets.len(),
        last_message: bot.last_message.as_deref(),
        last_message_time: bot.last_message_time.iso(),
        last_contact: bot.last_contact.iso(),
        info_speed_max: bot.info_speed_max,
        info_speed_current: bot.info_speed_current,
        info_slot_total: bot.info_slot_total,
        info_slot_current: bot.info_slot_current,
        info_queue_total: bot.info_queue_total,
        info_queue_current: bot.info_queue_current,
        has_network_problems: false,
        offers_passive_dcc_only: false,
    }
}

async fn servers(State(app): State<Arc<App>>) -> Response {
    let model = app.model.lock().unwrap();
    let mut list: Vec<_> = model.servers.iter().map(server_resource).collect();
    // by bytes: XG sorts names as its culture does (ICU), which the port has to match
    list.sort_by_key(|server| server.name);
    answer(StatusCode::OK, &list)
}

async fn channels(State(app): State<Arc<App>>) -> Response {
    let model = app.model.lock().unwrap();
    let mut servers: Vec<_> = model.servers.iter().collect();
    servers.sort_by_key(|server| &server.common.name);
    let mut list = Vec::new();
    for server in servers {
        let mut channels: Vec<_> = server
            .channels
            .iter()
            .map(|channel| channel_resource(server, channel))
            .collect();
        channels.sort_by_key(|channel| channel.name);
        list.append(&mut channels);
    }
    answer(StatusCode::OK, &list)
}

async fn bots(State(app): State<Arc<App>>) -> Response {
    let model = app.model.lock().unwrap();
    let mut list: Vec<_> = model
        .servers
        .iter()
        .flat_map(|server| &server.channels)
        .flat_map(|channel| channel.bots.iter().map(|bot| bot_resource(channel, bot)))
        .collect();
    list.sort_by_key(|bot| bot.name);
    answer(StatusCode::OK, &list)
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct PacketsQuery {
    bot: Option<uuid::Uuid>,
    term: Option<String>,
    offline: Option<bool>,
    page: Option<usize>,
    page_size: Option<usize>,
}

type Found<'a> = (&'a Server, &'a Channel, &'a Bot, &'a Packet);

/// The packets of a bot, or those with every word of `term` at the start of a word of their name, by
/// name. A scan, no index: it shows what that costs with 100,000 packets. XG's search has more rules.
async fn packets(State(app): State<Arc<App>>, Query(query): Query<PacketsQuery>) -> Response {
    let (page, page_size) = (query.page.unwrap_or(1), query.page_size.unwrap_or(50).min(500));
    if page < 1 {
        return error(StatusCode::BAD_REQUEST, "page must be a number from 1");
    }
    if page_size < 1 || page.checked_mul(page_size).is_none_or(|last| last > i32::MAX as usize) {
        return error(StatusCode::BAD_REQUEST, "page is out of range");
    }
    let model = app.model.lock().unwrap();
    let term = query.term.unwrap_or_default().to_lowercase();
    let words: Vec<&str> = split_words(&term).collect();
    let mut found: Vec<Found> = Vec::new();
    let mut known = query.bot.is_none();
    for server in &model.servers {
        for channel in &server.channels {
            for bot in &channel.bots {
                if query.bot.is_some_and(|guid| guid != bot.common.guid) {
                    continue;
                }
                known = true;
                // a search leaves out the bots that are not there, as XG's without offline=true
                if query.bot.is_none() && !bot.common.connected && query.offline != Some(true) {
                    continue;
                }
                let matching = bot.packets.iter().filter(|packet| has_words(packet.title(), &words));
                found.extend(matching.map(|packet| (server, channel, bot, packet)));
            }
        }
    }
    if !known {
        return error(StatusCode::NOT_FOUND, "Unknown guid");
    }
    found.sort_by(|a, b| ignoring_case(a.3.title(), b.3.title()));
    let records = found
        .iter()
        .skip((page - 1) * page_size)
        .take(page_size)
        .map(|(server, channel, bot, packet)| PacketResource {
            guid: packet.common.guid.to_string(),
            bot_guid: bot.common.guid.to_string(),
            bot_name: &bot.common.name,
            channel_name: &channel.common.name,
            server_name: &server.common.name,
            id: packet.id,
            name: packet.title(),
            size: packet.best_size(),
            enabled: packet.common.enabled,
            connected: packet.common.connected,
            last_updated: packet.last_updated.iso(),
            last_mentioned: packet.last_mentioned.iso(),
            downloading: false,
            progress: 0.0,
        });
    let page = Page {
        page,
        page_size,
        sort_key: "name",
        sort_direction: "ascending",
        total_records: found.len(),
        records: records.collect(),
    };
    answer(StatusCode::OK, &page)
}

fn split_words(text: &str) -> impl Iterator<Item = &str> {
    text.split(|c: char| !c.is_alphanumeric())
        .filter(|word| !word.is_empty())
}

fn has_words(name: &str, words: &[&str]) -> bool {
    if words.is_empty() {
        return true;
    }
    let name = name.to_lowercase();
    words
        .iter()
        .all(|word| split_words(&name).any(|part| part.starts_with(word)))
}

/// .NET's OrdinalIgnoreCase, but for the letters outside the BMP
fn ignoring_case(a: &str, b: &str) -> Ordering {
    a.chars()
        .flat_map(char::to_uppercase)
        .cmp(b.chars().flat_map(char::to_uppercase))
}

// The hub: ASP.NET Core SignalR's JSON protocol over a WebSocket, as in
// https://github.com/dotnet/aspnetcore/blob/main/src/SignalR/docs/specs/HubProtocol.md
// The proof leaves out Server-Sent Events, long polling and the check of the connection id.

const RECORD_SEPARATOR: char = '\u{1e}';
const KEEP_ALIVE: Duration = Duration::from_secs(15);
const CLIENT_TIMEOUT: Duration = Duration::from_secs(30);
const MAX_CLIENT_MESSAGE: usize = 32 * 1024;

/// The message a change sends to the hub; nothing for a packet, which is only followed while it
/// is downloaded.
pub fn hub_message(model: &Model, key: Key, added: bool) -> Option<String> {
    let (name, resource) = match key {
        Key::Server(s) => ("server", serde_json::to_value(server_resource(&model.servers[s]))),
        Key::Channel(s, c) => {
            let server = &model.servers[s];
            (
                "channel",
                serde_json::to_value(channel_resource(server, &server.channels[c])),
            )
        }
        Key::Bot(s, c, b) => {
            let channel = &model.servers[s].channels[c];
            ("bot", serde_json::to_value(bot_resource(channel, &channel.bots[b])))
        }
        Key::Packet(..) => return None,
    };
    let action = if added { "added" } else { "updated" };
    let message = json!({
        "type": 1,
        "target": "receiveMessage",
        "arguments": [{ "name": name, "body": { "action": action, "resource": resource.ok()? } }]
    });
    Some(format!("{message}{RECORD_SEPARATOR}"))
}

async fn negotiate(headers: HeaderMap) -> Response {
    if !same_origin(&headers) {
        return StatusCode::FORBIDDEN.into_response();
    }
    let answered = json!({
        "negotiateVersion": 1,
        "connectionId": uuid::Uuid::new_v4().simple().to_string(),
        "connectionToken": uuid::Uuid::new_v4().simple().to_string(),
        "availableTransports": [{ "transport": "WebSockets", "transferFormats": ["Text", "Binary"] }]
    });
    answer(StatusCode::OK, &answered)
}

async fn hub(State(app): State<Arc<App>>, headers: HeaderMap, upgrade: WebSocketUpgrade) -> Response {
    if !same_origin(&headers) {
        return StatusCode::FORBIDDEN.into_response();
    }
    let messages = app.hub.subscribe();
    upgrade.max_message_size(MAX_CLIENT_MESSAGE).on_upgrade(|socket| async {
        // it ends when the client goes away: nothing to do about it
        let _ = serve_hub(socket, messages).await;
    })
}

/// No Origin, or one whose host and port are the request's: a browser sends a WebSocket of any page.
fn same_origin(headers: &HeaderMap) -> bool {
    let Some(origin) = headers.get(header::ORIGIN) else {
        return true;
    };
    let origin = origin.to_str().ok().and_then(|origin| origin.split_once("://"));
    let host = headers.get(header::HOST).and_then(|host| host.to_str().ok());
    matches!((origin, host), (Some((_, origin)), Some(host)) if origin.eq_ignore_ascii_case(host))
}

async fn serve_hub(mut socket: WebSocket, mut messages: broadcast::Receiver<Arc<str>>) -> Result<(), axum::Error> {
    let Ok(Some(Ok(Message::Text(hello)))) = timeout(KEEP_ALIVE, socket.recv()).await else {
        return Ok(());
    };
    let hello: Value = serde_json::from_str(hello.trim_end_matches(RECORD_SEPARATOR)).unwrap_or_default();
    if hello["protocol"] != "json" || hello["version"] != 1 {
        let refused = json!({ "error": "Only the json protocol, version 1" });
        return socket
            .send(Message::Text(format!("{refused}{RECORD_SEPARATOR}").into()))
            .await;
    }
    socket
        .send(Message::Text(format!("{{}}{RECORD_SEPARATOR}").into()))
        .await?;

    let mut keep_alive = interval(KEEP_ALIVE);
    let mut silent = Instant::now() + CLIENT_TIMEOUT;
    loop {
        tokio::select! {
            message = messages.recv() => match message {
                Ok(message) => socket.send(Message::Text(message.as_ref().into())).await?,
                // too slow for the changes: it connects again and reads the state anew
                Err(_) => return Ok(()),
            },
            _ = keep_alive.tick() => {
                socket.send(Message::Text(format!("{{\"type\":6}}{RECORD_SEPARATOR}").into())).await?;
            }
            received = socket.recv() => match received {
                // the hub has no methods: whatever a client says only shows that it is there
                Some(Ok(_)) => silent = Instant::now() + CLIENT_TIMEOUT,
                _ => return Ok(()),
            },
            _ = sleep_until(silent) => return Ok(()),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn words_match_at_their_start() {
        assert!(has_words("Some.Show.S01E02.720p.mkv", &["show", "s01"]));
        assert!(!has_words("Some.Show.S01E02.720p.mkv", &["how"]));
        assert!(has_words("anything", &[]));
    }

    #[test]
    fn only_the_names_of_this_host() {
        let mut headers = HeaderMap::new();
        assert!(!names_this_host(&headers));
        for (host, allowed) in [
            ("127.0.0.1:5556", true),
            ("LocalHost", true),
            ("rebound.example.org:5556", false),
            ("127.0.0.1.example.org", false),
        ] {
            headers.insert(header::HOST, host.parse().unwrap());
            assert_eq!(names_this_host(&headers), allowed, "{host}");
        }
    }

    #[test]
    fn a_page_of_another_origin_gets_no_hub() {
        let mut headers = HeaderMap::new();
        headers.insert(header::HOST, "127.0.0.1:5556".parse().unwrap());
        assert!(same_origin(&headers));
        headers.insert(header::ORIGIN, "http://127.0.0.1:5556".parse().unwrap());
        assert!(same_origin(&headers));
        for other in ["http://127.0.0.1:5557", "https://example.org", "null"] {
            headers.insert(header::ORIGIN, other.parse().unwrap());
            assert!(!same_origin(&headers), "{other}");
        }
    }
}
