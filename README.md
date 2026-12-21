<img src="ui/public/favicon.svg" alt="XDCCGetarr logo" width="112" align="right">

# XDCCGetarr

**XDCCGetarr** (still **XG** for short) downloads from XDCC bots on IRC and works as an indexer and download client for Prowlarr, Sonarr and Radarr. It is a hard fork, developed on its own since 2026-12-19, of:

- **XG (XDCC Grabscher)** 3.3.0.0, created by **Lars Formella** (2012–2014). Its source files keep his copyright notices and still say "XG - XDCC Grabscher";
- **xdcc-grabscher** 3.3.3.2 by CaptainEpix (2026), which revived XG for modern Mono and Docker. Its changes are listed below.

It reports itself as **XG 4.0.0.0**.

**License:** GNU General Public License, version 3 or later ([LICENSE](LICENSE)). XG's files are licensed "version 2 or any later version", which allows it. The bundled IRC library SmartIrc4net (`Meebey.SmartIrc4net/`, LGPL-2.1 or later, see [its README](Meebey.SmartIrc4net/README.md)) keeps its own license. The web interface (`ui/`) includes code from Sonarr, also GPL-3.0-or-later ([ui/README.md](ui/README.md)).

## What's changed

### XDCCGetarr (in progress)

- **4.0.0.0** runs on **.NET 10** instead of Mono: the image is `mcr.microsoft.com/dotnet/aspnet:10.0`, still as UID:GID 99:100 with `HOME=/config`, on the same data folder. The web server is **Kestrel** (ASP.NET Core) instead of Nancy 0.23 and Nowin on Microsoft.Owin 2.1, which had known vulnerabilities; the web interface, the web API v1 and the Newznab and SABnzbd APIs answer as before (the Lab pins the 72 answers Prowlarr, Sonarr and Radarr get, byte for byte). The hub `messages` moved to **ASP.NET Core SignalR** at `/signalr/messages`, with WebSockets ([Real time](#web-api-v1-for-the-new-ui)); a client of SignalR 2's protocol can no longer connect. `/health` and `/diskspace` give a folder that hangs (a network share that is gone) 2 seconds. With 100,000 packets XG runs in about 200 MB (Mono: 265–274 MB). Going back: the previous image, `ghcr.io/bateman/xdccgetarr:3.5.0.0-<commit>`, starts on what 4.0 wrote
- **3.5.0.0** no longer has db4o: it starts on `xgobjects.sqlite` only. 3.3's `xgobjects.db4o` is imported by 3.4.0.0, the bridge release: a data folder with only `xgobjects.db4o` stops XG with a FATAL that says to start 3.4 first ([Upgrading from 3.3](#upgrading-from-33-db4o)). The `XG_DB_IMPORT` variable is gone with the import
- **3.4.0.0** keeps its objects (servers, channels, bots, packets, files, saved searches, API keys) in **SQLite**, `xgobjects.sqlite`, instead of db4o. Its first start imports `xgobjects.db4o` once and never writes it again, so the previous image still starts on it
- **Security and Host settings** as in Sonarr (Settings › General, [Security settings](#security-settings)): the login as a page (Forms), the browser's password prompt (Basic) or none behind a proxy that logs in (External); no login from trusted networks if wanted; allowed networks, outside which XG answers nothing (403); allowed hosts, under which only it answers (400); `XG__AUTH__*` and `XG__SERVER__ALLOWEDHOSTS` in the environment over `xg.config`; the bind address, a URL base for a reverse proxy at a path, and an instance name. The defaults change nothing
- A second XG on the same data folder stops at start, before it writes anything there (`xg.config` included), instead of writing over the first one's changes
- A statistics sample every 5 minutes, for the coming Stats page: bytes received, bots online, packets known, and whether each enabled network is connected
- A **new web interface** at `/`, built on Sonarr's components and styles (React, Vite; source and its notice in [ui/](ui/README.md)). It replaces the old Angular interface; `/v2`, where it was first served next to the old one, redirects to the same page at `/`. Today: login, Search (known packets, or asking the networks as a Prowlarr search does), Queue, History, Networks and their channels, Settings (general, API keys), System status (health, disk space), events and stats (downloads, networks and catalogue over a day, week or month)
- A JSON API under `/api/v1`, with a SignalR hub `messages`, for the new interface ([Web API v1](#web-api-v1-for-the-new-ui)). SABnzbd jobs now remember which application added them (its User-Agent name)
- Removed the old web interface with its twelve SignalR hubs (all of `/signalr` but the hub `messages`), its `POST /login` and `POST /shutdown`, the REST API `/api/1.0` and the RRD statistics (`xgsnapshots.db`, written with SharpRobin for the old interface's graphs). The web API v1 and the statistics samples in `xgobjects.sqlite` replace them; an `xgsnapshots.db` left in the data folder can be deleted. The API keys stay for Newznab and SABnzbd
- Packets sorted by name are sorted by the whole name: the old interface sorted them by one of the words in it
- Newtonsoft.Json 13 and log4net 3 (were 6 and 2): both had known vulnerabilities. A `log4net.xml` in the config folder works as before
- Built with the dotnet SDK (SDK-style projects, NuGet PackageReference); since 4.0 for .NET 10, before for .NET Framework 4.8, run by Mono 6.12
- The IRC library SmartIrc4net is built from its source ([Meebey.SmartIrc4net/](Meebey.SmartIrc4net/README.md)) instead of shipped as a binary, without the proxy support XG never used. It stops a connection's threads without `Thread.Abort()`, which .NET 10 does not have
- Removed the Elasticsearch, Jabber and Import plugins, the Windows installer and the XG 3.2 (SQLite) database conversion, and the libraries only they used. Their old settings in `xg.config` are ignored

### 3.3.3.2

- A bot sitting in several of your channels, also on different networks, has its packets stored once instead of once per channel; duplicates already stored are removed at startup and every 20 minutes, keeping the copy of an online bot and never touching a packet that is queued or downloading
- The database is saved at most every 2 seconds instead of after every change, which made each new packet of a bot with a large pack list (100,000+) cost a quarter of a second or more

### 3.3.3.1

- Much less memory and CPU with large pack lists: a bot announcement no longer copies the bot's whole pack list or rebuilds the IRC parser's patterns, so XG's memory stays flat instead of climbing by gigabytes between garbage collections

### 3.3.3.0

- **Prowlarr, Sonarr and Radarr integration**: XG works as a Newznab indexer and a SABnzbd-compatible download client (see below)
- **Passive (reverse) DCC** support with forwarded ports, ready for VPN setups (see [Passive DCC](#passive-dcc))
- Optional **download folder per category** (`dl/tv`, `dl/movies`)
- More reliable downloads:
  - refused or silent DCC connections are retried instead of giving up on the first try
  - stale offers are cancelled, and offers are matched to packets by file name
  - a broken transfer is never finished as complete, and parts are resumed, also from another bot
  - finished files never replace existing ones (saved as `name_(1).ext`)
  - the next packet from a bot, or a bot waiting for a free slot, is requested within seconds instead of up to 4 minutes
  - bots that never answer or send unusable offers end the request, so the *Arr can try another release
- Stability and security:
  - a malformed DCC line from anyone in a channel no longer crashes XG
  - IRC messages are never handled twice, and queues shared between threads are locked
  - pack lists are only downloaded when XG asked for them
- Packet names keep non-ASCII letters (umlauts, accents), and search ignores accents and apostrophes; an Italian title the *Arr apps write without the apostrophe of an elided article ("lesorcista" for L'esorcista) also finds the release names that keep the words apart (L.Esorcista)
- Fixed the crash on the very first start while creating `xgsnapshots.db`
- Fixed `/api/1.0` requests hanging and wrong responses
- Download folders changed in the web interface work without a restart
- A lab with a fake IRC network and scripted bots for testing XG without real IRC (`tools/lab`)

### 3.3.2.0 and earlier

- Builds and runs with **Mono 6.12**
- Added a reproducible multi-stage **Docker** build
- Fixed Mono build detection for current Mono/Roslyn toolchains
- Removed the obsolete Jabber plugin dependency
- Uses the Debian/Mono-compatible db4o assembly at runtime
- Forces SignalR to use long polling instead of unsupported WebSockets
- Automatically reconnects the web UI after SignalR disconnects
- Fixed packet searches hanging when the first search was entered manually
- Removed the obsolete remote-settings loader
- Removed the defunct XG cloud-search configuration and donation/server-status message
- Added native **IRC TLS** support, with automatic TLS on port 6697 and explicit `ircs://` support for custom TLS ports
- Validates IRC server certificates when using TLS
- Fixed **NickServ** authentication and reconnect handling, including protected-channel retries after identification
- Prevented NickServ credentials from being sent as an IRC server password and redacted authentication credentials from logs
- Fixed the IRC password field in the web interface

## Docker

### Prebuilt image

Every commit to `mono-2026` is published to the GitHub Container Registry, for amd64 and arm64:

```text
ghcr.io/bateman/xdccgetarr:latest
ghcr.io/bateman/xdccgetarr:4.0.0.0-<commit>
```

`latest` follows the newest commit; a versioned tag stays fixed. To roll back from 4.0 (.NET), start the previous tag, `3.5.0.0-<commit>` (Mono), on the same `/config`: the data folder is the same. Use either one instead of `xdccgetarr` in the examples below if you do not want to build the image yourself.

The unRAID template in Community Applications (*XDCC-Grabscher*) installs CaptainEpix's image, not this one.

### Build

From the repository root:

```bash
docker build -t xdccgetarr .
```

### Run

```bash
docker run -d \
  --name xdccgetarr \
  --restart unless-stopped \
  -p 5556:5556 \
  -v /path/to/config:/config \
  -v /path/to/downloads:/config/.config/XG/dl \
  xdccgetarr
```

Then open:

```text
http://YOUR-SERVER:5556
```

**Change the default XG web password (`xgisgreat`) after your first login** (new interface: Settings → General → Change Password).

XG deliberately refuses to run as root. The Docker image therefore runs XG as UID/GID **99:100**.

XG is sized for a memory limit of **384 MB** (`--memory 384m`, or `mem_limit: 384m` in Compose): .NET sizes its heap by the container's limit, and with 100,000 packets XG runs in about 200 MB, with a peak of about 345 MB while it builds its search index at start.

The image has `curl`, for a health check such as `curl -fsS http://localhost:5556/sabnzbd/api?mode=version`.

Make sure the directories mounted at `/config` and `/config/.config/XG/dl` are writable by that user. For example:

```bash
mkdir -p config downloads
chown -R 99:100 config downloads
```

The exact host paths are up to you; the paths above are only examples.

## Docker Compose

The repository includes a `docker-compose.yml` using local `config` and `downloads` directories.

Before starting it for the first time:

```bash
mkdir -p config downloads
chown -R 99:100 config downloads
docker compose up -d --build
```

## Persistent data

XG stores its configuration and application data underneath:

```text
/config
```

Downloads are written by default to:

```text
/config/.config/XG/dl
```

Both should normally be backed by persistent Docker bind mounts or volumes.

In the data folder, `/config/.config/XG/`:

| File | What it holds |
|---|---|
| `xgobjects.sqlite` | servers, channels, bots, packets, files, saved searches and API keys, and the statistics samples (since 3.4) |
| `xgobjects.db4o` | the same objects as XG 3.3 kept them; 3.4 imports it once and leaves it as it is, 3.5 and later no longer read it: once imported, it can be deleted |
| `xg.lock` | an empty file, locked while XG runs: a second XG started on the same folder stops before it writes anything there. The lock needs a file system that honours locks (a local disk or a Docker volume does; NFS without locking or CIFS with `nobrl` may not) |
| `arr-jobs.json` | the jobs of the SABnzbd API |
| `xg.config` | the settings |

### Upgrading from 3.3 (db4o)

Since 3.5, XG no longer reads `xgobjects.db4o`. From 3.3, go through **3.4.0.0**, which imports it into `xgobjects.sqlite`:

1. Start the 3.4 image once on the data folder (any `ghcr.io/bateman/xdccgetarr:3.4.0.0-*` tag; the last one is the newest), and wait for its log to say that the import is done (about 8 s for 100,000 packets on a GitHub arm64 runner; a small NAS is slower):

   ```text
   INFO  Storage: Open() xgobjects.db4o (24005840 bytes, written 2026-12-20T15:01:58.4375036Z) imported into xgobjects.sqlite: 1 server, 10 channel, 100 bot, 100000 packet, 0 file, 0 search, 0 api_key in 7.9 s (...); integrity, foreign keys, row counts and the roots' GUIDs ok
   ```

   Every GUID stays what it was: API keys, the packets of `arr-jobs.json` and of Prowlarr's cached results, and the packets' publish dates. The import needs free space of about twice `xgobjects.db4o`; if it fails, 3.4 logs a FATAL with the reason and leaves `xgobjects.db4o` as it was. [3.4's README](https://github.com/bateman/xdccgetarr/blob/63343bb480922cf70fef3b025a1e0521443ece93/README.md#upgrading-from-33-db4o) describes the import and its `XG_DB_IMPORT` variable.
2. Stop it and start this version on the same folder.

Started on a folder with `xgobjects.db4o` and no `xgobjects.sqlite`, this version writes no `xgobjects.sqlite` and leaves `xgobjects.db4o` as it is, logs

```text
FATAL Storage: Open() xgobjects.db4o is the data of XG 3.3, which this version no longer reads: start XG 3.4.0.0 (image any ghcr.io/bateman/xdccgetarr:3.4.0.0-* tag) once on /config/.config/XG/ to import it into xgobjects.sqlite, then this version again
```

waits 5 minutes (so Docker does not restart it in a loop; a stop ends the wait) and exits with an error. Next to `xgobjects.sqlite`, `xgobjects.db4o` is not used: XG says at start that it can be deleted when 3.4 imported it, warns when it was never imported (move `xgobjects.sqlite` away and start 3.4 to import it), and leaves it either way. Keep a copy if you may want to go back to 3.3.

If 3.3 ran again after the import (a rollback to 3.3), XG warns at start that `xgobjects.db4o` changed after the import: what 3.3 changed is not in `xgobjects.sqlite`. Starting 3.4 with `XG_DB_IMPORT=force` imports it again (3.4 keeps the replaced `xgobjects.sqlite` next to it); deleting `xgobjects.db4o` keeps `xgobjects.sqlite` and ends the warning.

**Rolling back** to the 3.4 image works: it starts on the `xgobjects.sqlite` this version wrote, with what changed since. Going back to 3.3 means `xgobjects.db4o` as it was at the import, without anything changed since: an API key deleted after the upgrade is valid again there.

## Passive DCC

Most bots open a port and XG connects to them. Some bots only offer **passive** (reverse) DCC: XG has to open a port, tell the bot its public address, and the bot connects to XG. This needs a few ports that are reachable from the internet.

1. Pick a few ports, e.g. `50000-50004`. Each port carries one passive transfer at a time.
2. **Forward them on your router** (TCP) to the machine running XG.
3. **Publish them on the container** with the same numbers, e.g. `-p 50000-50004:50000-50004` (on unRAID add them as ports, or put that into *Extra Parameters*).
4. **Tell XG** with environment variables:

| Variable | Example | Meaning |
| --- | --- | --- |
| `XG_PASSIVE_DCC_PORTS` | `50000-50004` | Ports XG listens on. A `listen:public` pair like `50000:61234` advertises a different outside port, for routers or VPNs that forward another port to the container. Lists are separated by commas. |
| `XG_PASSIVE_DCC_IP` | `203.0.113.7` | Your public IPv4 address. Optional: XG looks it up at startup (and every 30 minutes) at `api.ipify.org`, `checkip.amazonaws.com` or `icanhazip.com`. |
| `XG_PASSIVE_DCC_PORTS_FILE` | `/gluetun/forwarded_port` | Optional file with the port(s) to use, read before every transfer. |
| `XG_PASSIVE_DCC_IP_URL` | | Optional service returning the public address as plain text, instead of the defaults. |

```bash
docker run -d \
  --name xdccgetarr \
  -p 5556:5556 -p 50000-50004:50000-50004 \
  -e XG_PASSIVE_DCC_PORTS=50000-50004 \
  -v /path/to/config:/config \
  -v /path/to/downloads:/config/.config/XG/dl \
  xdccgetarr
```

**Behind a VPN** (e.g. XG sharing the network of a gluetun container): the ports have to be forwarded by the VPN provider, and not every provider offers that. Because XG looks up its address through its own connection, it finds the VPN's address by itself. If the provider forwards a fixed port, set it in `XG_PASSIVE_DCC_PORTS`; if the forwarded port changes on every connection, share gluetun's port file with XG and point `XG_PASSIVE_DCC_PORTS_FILE` at it.

Only the address a bot announced may connect to a passive port; the port is closed again after the transfer or after 90 seconds without a connection. Without `XG_PASSIVE_DCC_PORTS`, passive offers are rejected as before, and bots which sent one are left out of the Prowlarr/Sonarr/Radarr search results for 7 days.

## Network definitions and search

The bots of many networks never announce their packs and keep their lists to themselves: they only answer `xdcc search`. For such a network, put a definition in `/config/.config/XG/networks/<name>.json`. At start XG reads every `*.json` file there and

- adds the server and the channels it does not have yet (a server or channel you disabled stays disabled), and turns off asking every bot in those channels for its version; when a definition names another `server.host` than at the last start, XG removes the server of the old host first, or it would connect to the network twice with the same nick (the hosts are kept in `/config/.config/XG/networks.hosts`; a server no definition added stays);
- answers a Prowlarr/Sonarr/Radarr search with a title by looking the title up, in one of two ways, and waits up to a minute for the answer. The packets found are then returned like announced ones. The RSS feed never searches, and neither does a further page of results.

**On xdcc.eu** (`"xdccEu": {}`), for the networks [xdcc.eu](https://www.xdcc.eu/networks.php) indexes. One web request finds the packs of every such network, with their sizes, and no bot gets a message. XG keeps the rows of the definition's server (`server.host` as xdcc.eu writes it, e.g. `irc.arabaphenix.it`) and channels whose bot is in the channel right now; xdcc.eu keeps bots that left for days. Each query is sent once in 6 hours, at least 5 seconds apart, at most 300 in 24 hours. When the words as written add no pack and one of them may join an elided article (`lesorcista`), XG asks once more with the words apart (`esorcista`). xdcc.eu shows at most 1000 rows: for a long series set `season`, so a season or episode search asks for that season only.

```json
{
  "id": "arabaphenix",
  "name": "ArabaPhenix",
  "server": { "host": "irc.arabaphenix.it", "port": 6667 },
  "channels": [ "#arabafenice" ],
  "season": "{season}x",
  "xdccEu": {}
}
```

**By asking the bots** (`"search": {...}` with `botGroups`), for the networks xdcc.eu does not index: XG asks one random bot of each bot group of the search's category. So that XG does not look like a flood of requests, the limits are low by default: one message at a time per network, at least 60 seconds apart plus up to 30 random seconds, at most 100 in 24 hours, at most 5 searches waiting (a search beyond that gets the packets XG already knows), each query asked once in 6 hours (all episode searches of a season, or of a series without `season`, share one answer), and no search in the first 2 minutes after joining. A bot that says nothing for 30 seconds is replaced by another bot of its group. Bots answer slowly, 2 to 4 seconds a line, so the answer for a whole series may not fit in `maxSeconds`: set `season`.

```json
{
  "id": "example",
  "server": { "host": "irc.example.net", "port": 6667 },
  "channels": [ "#example" ],
  "season": "{season}x",
  "search": { "noResult": "non ho trovato nulla" },
  "botGroups": [
    { "name": "serie", "nick": "^Example\\|Serie\\|\\d+$", "categories": [ "tv" ] }
  ]
}
```

| Field | Default | Meaning |
| --- | --- | --- |
| `id` | | Lower case letters, digits, `-` and `_` |
| `name` | | For you |
| `enabled` | `true` | `false` leaves the file out |
| `server.host`, `server.port` | port `6667` | Port 6697 means TLS with a valid certificate, as everywhere in XG; a network with a self-signed certificate needs its plain port |
| `channels` | | Joined at start |
| `season` | none | How release names write a season: `{season}x` for `3x01`, `s{season:2}e` for `S03E01`. A season or episode search adds it to the title |
| `xdccEu` | none | Search on xdcc.eu; excludes `search` |
| `xdccEu.url` | `https://www.xdcc.eu/search.php` | Only for the lab |
| `botGroups[].nick` | | Regular expression for the nicks of bots that carry the same files; one of them is asked |
| `botGroups[].categories` | | `tv`, `movies` or both: a TV search only asks `tv` groups, a search without category asks all |
| `search.command` | `xdcc search {query}` | The private message to the bot |
| `search.separator` | space | Joins the words of the title, which goes in lower case; apostrophes are dropped, other signs separate words |
| `search.result` | iroffer-dinoex | Regular expression of a result line, with the groups `id` and `name` |
| `search.noResult` | none | Regular expression of the "nothing found" line, which ends the answer early |
| `search.warmupSeconds` | `120` | No search before the channels were joined this long ago |
| `search.minIntervalSeconds`, `search.jitterSeconds` | `60`, `30` | Between two messages to the bots of the network |
| `search.maxPerDay` | `100` | Messages in 24 hours |
| `search.queueLimit` | `5` | Searches waiting for their turn |
| `search.cacheHours` | `6` | A query is not asked again for this long |
| `search.replySeconds` | `30` | A bot silent this long is replaced by another one of its group |
| `search.quietSeconds`, `search.maxSeconds` | `15`, `120` | The answer is complete when the bot is silent this long after its last line, at the latest after `maxSeconds` |

A definition holds no credentials: XG uses the nick and NickServ password of its settings, the same on every network. A misspelled field or an invalid value keeps the file from being used, the log says why. The packets a bot names in its answer have no size (the indexer reports 0) until the bot's file offer brings it; xdcc.eu gives the sizes. Subtitles, `.nfo` files and pictures are never returned to an *Arr, they come next to the videos of a release.

To see what a network's showcase posts before writing its definition, set the environment variable `XG_CHANNEL_TEXT=1` for a day: XG logs (INFO, logger `ChannelText`) the channel lines that look like a bot's, from a nick with `|` or with a release name in them (`1x05`, `S01E05`, `ITA`, `a.b.c.d`), each once a day. Leave it off otherwise.

## Prowlarr / Sonarr / Radarr integration

XG can act as an **indexer** for Prowlarr and as a **download client** for Sonarr, Radarr and Prowlarr. Nothing has to be patched or installed next to XG:

```text
Sonarr/Radarr → Prowlarr → XG Newznab API → NZB file → XG SABnzbd API → XDCC download → Sonarr/Radarr import
```

To do that, XG offers two small compatibility APIs on its normal web port:

| Endpoint | Emulates | Used by |
| --- | --- | --- |
| `http://XG-HOST:5556/newznab/api` | a Newznab indexer | Prowlarr (Generic Newznab) |
| `http://XG-HOST:5556/sabnzbd/api` | a SABnzbd download client | Sonarr, Radarr, Prowlarr |

Please note:

- **XG is not a Usenet client.** No Usenet server is ever contacted.
- The NZB files XG hands out are only an **internal envelope** that carries the XG packet through Prowlarr/Sonarr/Radarr and back to XG. They are useless to a real Usenet downloader.
- The SABnzbd API exists **only** so the existing *Arr SABnzbd client can submit and monitor XDCC downloads.
- Search is **text only**. IMDb/TVDB/TMDB id searches are not supported, because XDCC packets only have a file name.

### 1. Create an API key in XG

In the XG web interface, open **Settings → API Keys** and add a key with a name (for example `arr`). **New keys start disabled:** tick **Enable** when you add it, or click the key's card later and tick it there. The long value in the **API Key** field of that card is what Prowlarr, Sonarr and Radarr need.

If Prowlarr or the *Arr test reports *Incorrect user credentials* or *API Key Incorrect*, the key is usually still disabled.

You can use one key for everything or one key per application.

### 2. Prowlarr: add XG as indexer

**Indexers → Add Indexer → Generic Newznab**

| Setting | Value |
| --- | --- |
| URL | `http://XG-HOST:5556/newznab` |
| API Path | `/api` (the default) |
| API Key | your XG API key |
| Categories | Movies (2000), TV (5000) |

The Prowlarr test asks XG for its newest packets, so **at least one bot must be online** with packets when you press *Test*.

Prowlarr then syncs XG to Sonarr (TV) and Radarr (Movies) like any other indexer.

By default only packets of bots that are currently online are returned, because offline bots can not deliver. To include offline bots anyway, set *Additional Parameters* to `&offline=1`.

### 3. Sonarr and Radarr: add XG as download client

**Settings → Download Clients → + → SABnzbd**

| Setting | Sonarr | Radarr |
| --- | --- | --- |
| Host | XG host | XG host |
| Port | `5556` | `5556` |
| Use SSL | off | off |
| URL Base | `/sabnzbd` | `/sabnzbd` |
| API Key | your XG API key | your XG API key |
| Username / Password | empty | empty |
| Category | `tv` | `movies` |

Prowlarr only provides the indexer; each *Arr application still needs XG configured as its download client.

If you want to grab directly from a Prowlarr search, add the same SABnzbd download client in Prowlarr too (its default category `prowlarr` exists in XG).

**If you also use a real SABnzbd** (or any other Usenet client), Sonarr and Radarr may send XG results to it, because both look like Usenet to them. Tie the XG indexer to the XG download client: in Sonarr/Radarr open **Settings → Indexers → XG**, click *Show Advanced*, and set **Download Client** to the XG client. Do the same for your Usenet indexers and their client. If a Prowlarr sync ever resets it, set it again.

### 4. Remote Path Mapping

XG reports finished downloads with the path **XG itself sees**, by default inside its download folder:

```text
/config/.config/XG/dl/Some.Show.S02E05.720p.mkv
```

XG can not know how that folder is mounted into your Sonarr or Radarr container. If the paths differ, add a **Remote Path Mapping** in Sonarr/Radarr (**Settings → Download Clients → Remote Path Mappings**).

Example on unRAID, where the same share is mounted differently into both containers:

| Container | Host path | Container path |
| --- | --- | --- |
| XG | `/mnt/user/downloads/xdcc` | `/config/.config/XG/dl` |
| Sonarr | `/mnt/user/downloads` | `/downloads` |

Remote Path Mapping in Sonarr:

| Host | Remote Path | Local Path |
| --- | --- | --- |
| XG host, exactly as in the download client | `/config/.config/XG/dl/` | `/downloads/xdcc/` |

If you changed the download folder in the XG settings, XG reports that folder instead.

### 5. Optional: a folder per category

By default every download lands directly in XG's download folder. With the environment variable `XG_CATEGORY_FOLDERS`, downloads grabbed by an *Arr go into a subfolder named after the category it sent (`tv` from Sonarr, `movies` from Radarr, as set in their download client):

| Value | Effect |
| --- | --- |
| *(not set)*, `0`, `false` | everything in the download folder (default) |
| `all`, `1`, `true` | a folder for every category, e.g. `dl/tv/`, `dl/movies/`, `dl/prowlarr/` |
| `tv,movies` | folders only for the listed categories; others stay in the download folder |

Packets you start yourself in the XG web interface have no category and stay in the download folder, so other tools (like FileBot) can tell them apart from *Arr downloads. Category names only become folders if they are plain names (letters, digits, space, `.`, `_`, `-`). An existing Remote Path Mapping for the download folder also covers the subfolders.

### How it behaves

**Searching**

- Text queries are matched against packet file names the same way the XG search does. Dots, dashes and underscores count as word separators, and `-word` excludes a word.
- Sonarr episode searches become `S02E05`, `2x05` or `02x05`, whichever a packet uses. Season searches match every packet whose name contains a token starting with `S02`, `2x` or `02x`. Daily shows are matched by their date.
- XG does not know whether a packet is a movie or an episode. The category comes from the request: movie searches are returned as Movies, TV searches as TV, other searches in the requested category or as Other (8000).
- The publish date is when the packet started to offer its file (when XG first saw it, or when the bot put a different file under that pack number). Bots announce their packets over and over, so the announcement time would make old packets look new. The feed without a search term (RSS) is sorted the same way.
- Bots reuse pack numbers. If a packet offers a different file by the time it is grabbed, the grab is refused, so the wrong file is never downloaded.
- On a network with a [network definition](#network-definitions-and-search), a search with a title first looks it up on xdcc.eu or asks one of its bots, so packs nobody announced are found too.

**Downloading**

- A grab enables the packet in XG, exactly like clicking it in the web interface.
- The *Arr queue shows the job as *queued* while XG waits for the bot, and as *downloading* with progress and speed during the transfer.
- When XG has moved the finished file into its download folder, the job moves to history as *completed*, including the file path, and the *Arr imports it.
- Some bots only accept the file transfer on part of the ports they offer. If the transfer connection fails, XG cancels the bot's offer and asks again, up to 3 times, before giving up.
- If XG stops the download (transfer connection failed 3 times, bot offline, request denied, pack no longer valid, or disabled by you in XG), the job is marked *failed* with the reason and the last bot message. The *Arr can then search for another release or retry.
- A bot that does not answer at all fails the job after 15 minutes, so the *Arr can try another release. Bots that answer, for example with a queue position, are waited for as long as it takes. `XG_COMPAT_SILENT_BOT_SECONDS` changes the limit.
- Removing a completed item from the *Arr history only forgets the job. The downloaded file is only deleted when the *Arr explicitly asks to remove the data, and only if it is still that job's file inside XG's download folder.
- Jobs are stored in `/config/.config/XG/arr-jobs.json` and survive restarts.

### Troubleshooting

| What you see | Cause and fix |
| --- | --- |
| Prowlarr/*Arr test: *Incorrect user credentials* or *API Key Incorrect* | The XG API key is still disabled. Enable it in XG (**Settings → API Keys**, click the key's card). |
| Prowlarr test fails or finds nothing | No bot with packets is online in XG right now. Connect to a server and channel first, or add `&offline=1` to *Additional Parameters*. |
| An XG result was sent to SABnzbd (or the other way round) | Set the indexer's *Download Client*, see [step 3](#3-sonarr-and-radarr-add-xg-as-download-client). |
| Download completes in XG but the *Arr never imports it, or reports that a path does not exist | The *Arr sees the download folder under a different path. Add a [Remote Path Mapping](#4-remote-path-mapping). On unRAID, check that the share is mounted into the *Arr container at all; shares under `/mnt/remotes` (Unassigned Devices) need access mode *RW/Slave* in every container that uses them. |
| Job failed: *The bot ... did not answer XG's requests for 15 minutes* | The bot is offline, overloaded or ignores XG. The *Arr can grab another release; change the limit with `XG_COMPAT_SILENT_BOT_SECONDS`. |
| Job failed: *The bot only offers passive DCC transfers* | Set up [Passive DCC](#passive-dcc). |
| Job failed: *The bot did not connect to XG's passive DCC port* | The ports are not reachable from the internet. Check the router forwarding and that the container publishes the same ports. An online port checker should report them as open while XG waits for a bot. |
| Job failed: *its public address is unknown* | XG could not look up its public address. Set `XG_PASSIVE_DCC_IP`. |
| Job failed: *XG could not open the file transfer from the bot* | The bot's DCC port refused the connection or sent nothing, even after XG asked again 3 times. Usually a problem on the bot's side; try another bot. |
| Job stays *queued* for a long time | The bot answered with a queue position. XG waits as long as the bot keeps it queued; the XG web interface shows the bot's last message. |
| A downloaded file ends in `_(1)` | A file with that name already existed in the target folder. XG never overwrites finished files. |

The XG log (`docker logs xdccgetarr`) shows what happened to each grab: the request to the bot, its offer, and why a transfer failed.

### Known limitations

- Text search only; no IMDb/TVDB/TMDB id lookups and no anime absolute episode numbers.
- Packets a bot named in its answer to a search have no size until the transfer starts.
- Removing a *downloading* item from the *Arr queue stops the XDCC transfer, and XG always deletes the partial file, even if the *Arr was asked to keep data.
- XG has no pause or priorities. SABnzbd priorities are accepted but ignored.
- Bots that only offer passive (reverse) DCC need forwarded ports, see [Passive DCC](#passive-dcc).
- Categories only get separate folders when `XG_CATEGORY_FOLDERS` is set (see above).
- Grabbing a packet that is already being downloaded for an *Arr returns the existing job instead of a second one.
- The reported SABnzbd version is a fixed compatibility value.
- API keys are passed in the URL, as Newznab and SABnzbd clients expect. Keep XG on your LAN (see below) and do not share these URLs.

## Web API v1 (for the new UI)

A JSON API below `/api/v1` for the web interface, next to the Newznab and SABnzbd APIs. Names are camelCase, dates ISO 8601 in UTC (`null` for a date that never happened, like the last contact of a bot never seen), enums camelCase strings (`waiting`, `packetCompleted`). An error is the HTTP status (400 for a wrong value, 401 not logged in, 403 without the CSRF header, 404 for an unknown guid) with `{"message": "..."}`. No answer ever holds a password.

**Login.** `POST /api/v1/login` with `{"password": "..."}` answers 204 and sets the cookie `xg.password` with the salted password hash, `HttpOnly; SameSite=Strict` for 21 days (`Secure` when the request came with `X-Forwarded-Proto: https`); a wrong password answers 401 after a second, and is logged. The hub `messages` accepts the cookie too. `POST /api/v1/logout` clears it (204), also an outdated one; `GET /api/v1/auth` says `{"loggedIn": true|false, "authenticationMethod": "forms"|"basic"|"external", "loginRequired": true|false}`, `loginRequired` false when the [security settings](#security-settings) let the browser in without the login page (Basic, External, a trusted network). Every other route needs the cookie (or no login, by the security settings) and the header `X-Requested-With` with any value, reads too (the release search asks IRC bots and xdcc.eu, and `SameSite=Strict` counts other apps below the same domain as the same site): a page of another site can not send it, XG allows no CORS. A search term with a control character (a line break) answers 400. API keys do not log in here, they stay for Newznab and SABnzbd. The salt changes at every start of XG, and with it the cookie: log in again after a restart. No page of XG may be framed: every response, of the interface and of every API, has `X-Frame-Options: DENY` and `Content-Security-Policy: frame-ancestors 'none'`, so a page on another host of the same site can not frame XG and trick a click.

| Route | Answer |
| --- | --- |
| `GET /system/status` | `{version, startTime, uptimeSeconds, runtime}` |
| `GET /health` | the problems XG knows of, as Sonarr's health checks: `[{source, type, message}]`, `type` `warning` or `error`, `source` the check: `ServerCheck` (no server enabled, an enabled server not connected; an error when none is), `ChannelCheck` (an enabled channel that refused the join, with the reason), `ApiKeyCheck` (no API key enabled), `FolderCheck` (the temporary or download folder missing, or not answering within 2 seconds). `[]` when all is well |
| `GET /diskspace` | `[{path, label, freeSpace, totalSpace, error}]` for the temporary and the download folder of the settings: `label` `Temporary Folder` or `Download Folder`, sizes in bytes of the file system the folder is on (`freeSpace` what XG may still write); `error` says why they are `null` (the folder does not exist, does not answer within 2 seconds, not set, or the system did not tell), `null` otherwise |
| `GET /servers`, `POST /servers` `{name, port?}`, `PUT /servers/{guid}` `{enabled}`, `DELETE /servers/{guid}` | `{guid, name, port, enabled, connected, errorCode, channelCount}`; the port defaults to 6667, 6697 for `ircs://`; `errorCode` is the socket error of the last connection (`connectionRefused`), `null` while there is none |
| `GET /channels?server={guid}`, `POST /channels` `{serverGuid, name, messageAfterConnect?}`, `PUT /channels/{guid}` `{enabled?, askForVersion?, messageAfterConnect?}`, `DELETE /channels/{guid}` | `{guid, serverGuid, name, enabled, connected, userCount, topic, errorCode, botCount, askForVersion, messageAfterConnect}`; `errorCode` is the IRC numeric of the last refusal (474 banned), `null` while there is none; `messageAfterConnect` is what XG says in the channel a few seconds after every join, `null` for nothing: it goes to IRC as it is, so it must be one line of at most 400 bytes in UTF-8 without control characters (a line break, CTCP, colours), and an empty one clears it. A change is sent at the next join |
| `GET /bots?channel={guid}` | `{guid, channelGuid, name, enabled, connected, state, queuePosition, queueTime, speed, packetCount, lastMessage, lastMessageTime, lastContact, infoSpeedMax, infoSpeedCurrent, infoSlotTotal, infoSlotCurrent, infoQueueTotal, infoQueueCurrent, hasNetworkProblems, offersPassiveDccOnly}` |
| `GET /packets?term=&size=&bot={guid}&offline=false&page=1&pageSize=50&sortKey=name&sortDirection=ascending` | a page (below) of `{guid, botGuid, botName, channelName, serverName, id, name, size, enabled, connected, lastUpdated, lastMentioned, downloading, progress}`: XG's packet search (`**` wildcards, `-word`), or the packets of `bot`; `sortKey` is `name`, `id`, `size`, `lastUpdated` or `lastMentioned`, `progress` is percent |
| `PUT /packets/{guid}` `{enabled}` | starts (`true`) or cancels the download, answers the packet |
| `GET /files`, `DELETE /files/{guid}` | `{guid, name, size, currentSize, speed, timeMissing, packetGuid, botName, state, arrJob}`: `state` is `downloading` or `incomplete` (a part kept for a resume), `arrJob` is `{nzoId, category, client}` when a Sonarr/Radarr/Prowlarr job waits for the download, else `null`; `client` is the application's User-Agent name, `null` for jobs added before this version. `DELETE` cancels a running download, or removes a part |
| `GET /history?page=&pageSize=&sortKey=completed&sortDirection=descending&filter=all` | a page of the finished SABnzbd jobs: `{nzoId, name, category, client, status, size, added, completed, failMessage, storage}`, `status` `completed` or `failed`; `sortKey` is `completed` (newest first by default), `name` or `size`, `filter` `all`, `completed` or `failed` |
| `GET /searches`, `POST /searches` `{name, size?}`, `PUT /searches/{guid}` `{name?, size?}`, `DELETE /searches/{guid}` | the saved searches: `{guid, name, size}`, `name` the term (trimmed, at most 255 characters, no control characters), `size` the bytes a packet must be larger than (0 for any); a `POST` of a search that exists answers it with 200 instead of 201, a `PUT` into another search with the same term and size is a 400 |
| `GET /apikeys`, `POST /apikeys` `{name}`, `PUT /apikeys/{id}` `{enabled}`, `DELETE /apikeys/{id}` | `{id, name, key, enabled, successCount, errorCount}`; `key` is what Prowlarr, Sonarr and Radarr need; `id` names it in URLs without giving it away (a URL ends up in the access log of a proxy), and the hub announces a deleted key by `id`. A new key starts disabled |
| `GET /networks` | the loaded [network definitions](#network-definitions-and-search): `{id, file, name, host, port, tls, channels, xdccEu, search, hasNickServPassword}`; `hasNickServPassword` says whether the settings have one, the same for every network |
| `GET /notifications?page=&pageSize=&sortDirection=descending&level=all`, `DELETE /notifications` | a page, by time (newest first by default), of `{guid, type, level, time, objectName1, parentName1, objectName2, parentName2}`; `level` is `info`, `warning`, `error` or `debug` (a channel parted, listed only with `level=all`), and the `level` parameter `all`, `info`, `warning` or `error`. `DELETE` removes every event (204) |
| `GET /stats?from=&to=` | the samples of the Stats page, taken every 5 minutes while XG runs: `{from, to, intervalSeconds, samples: [{time, bytesReceived, botsOnline, packets, networks: [{guid, name, connected}]}]}`, oldest first; `bytesReceived` is what came in since the sample before, `networks` the networks enabled at the time (a disabled one is missing). A gap longer than `intervalSeconds` is time XG was off. `from` and `to` are unix seconds or ISO 8601 (UTC unless it says otherwise); `to` defaults to now, `from` to a day before `to`; a range longer than 35 days, or `from` after `to`, answers 400 |
| `GET /config`, `PUT /config` | the settings without secrets: `{autoRegisterNickserv, fileHandlers, ircNick, ircPasswordSet, ircRegisterEmail, maxDownloadSpeedInKB, readyPath, tempPath, useWebserver, webserverPort, maxDownloads, bindAddress, urlBase, instanceName, authenticationMethod, authenticationRequired, trustedNetworks, trustedHostNames, allowedNetworks, allowedHosts, fromEnvironment, clientAddress, proxyAddress}`. A `PUT` takes the same object: a field left out keeps its value, `ircPassword` sets the IRC password and keeps it when empty. `fileHandlers` is ignored in a `PUT /config`, and the web password is no field of it: each has its own route below |
| … Host: `bindAddress`, `webserverPort`, `urlBase`, `instanceName` | saved at once, used from the next start. `bindAddress` is `*` (every interface), `localhost` or an IP address (XG listens on 127.0.0.1 only, with an error in the log, if this host does not have it); `urlBase` is empty or a path like `/xg` (letters, digits, `- . _ ~`; a slash is added in front and dropped at the end); `instanceName` 1 to 64 characters, the title of the interface |
| … Security: `authenticationMethod`, `authenticationRequired`, `trustedNetworks`, `trustedHostNames`, `allowedNetworks`, `allowedHosts`, `confirm` | in effect from the next request ([Security settings](#security-settings)). `authenticationMethod` `forms`, `basic` or `external`; `authenticationRequired` `enabled` or `disabledForTrustedNetworks`; the networks are lists of CIDR networks or addresses (`["192.168.0.0/16", "fd00::/8", "10.1.2.3"]`), saved with the host bits cleared; `trustedHostNames` a list of at most 20 host names (`["xg.home.lan"]`), saved in lower case without a trailing dot, none an address, a port, a wildcard or a name without dots; `allowedHosts` a list of at most 50 names or addresses (`["xg", "localhost", "::1"]`); a wrong entry is a 400 that names it. `fromEnvironment` (read only) lists the fields set by a variable ([From the environment](#from-the-environment)): a `PUT` that changes one is a 400 naming the variable, the same value sent back is no change. A change that would refuse the caller (its address not in the new `allowedNetworks`, its Host not in the new `allowedHosts`), switches to Basic or External, stops requiring the login for trusted networks (or trusts more networks or host names while it is off) or makes the caller need a password it did not need is a 400 `{message, confirmationRequired: true, changes: [...]}` that saves nothing, until it is sent again with `"confirm": true`. Logged, with the address it came from. `clientAddress` (read only) is the caller as XG decides for it, `proxyAddress` the trusted proxy that named it in `X-Forwarded-For`, `null` without one |
| `PUT /config/filehandlers` `{fileHandlers}` | replaces every file handler, answers the settings as `GET /config`. A handler is `{regex, process}`, `process` `{command, arguments, next}` with the next command in `next` (`null` after the last), as `GET /config` sends them: on every finished file whose full path matches `regex` (case-insensitive, at most 2 seconds per match) XG runs `command` with `arguments`, where `%PATH%` is the file's full path, `%FOLDER%` its folder, `%FILE%` its name, `%FILENAME%` the name without extension and `%EXTENSION%` the extension, then the next command if this one wrote nothing to its error output. XG splits the arguments at spaces and quotes: put each placeholder in double quotes, as in `x "%PATH%" "%FOLDER%/"` (a folder you chose may have spaces). Each handler needs a regex that compiles and at least one command, each command a `command` and `arguments`; at most 50 handlers of 20 commands, no control characters. The command runs as XG's user without a shell, and the file name comes from the bot: never hand `%FILE%` to `sh -c`. Logged, with the address it came from |
| `PUT /password` `{currentPassword, newPassword}` | changes the web password at once and answers 204 with the cookie of the new one, so this browser stays logged in; every other browser has to log in again. A `/signalr/messages` connection opened before the change, this browser's included, gets no more messages until it reconnects. A wrong `currentPassword` is a 400 after a second (not a 401: the browser is still logged in), and is logged; `newPassword` must not be empty |
| `GET /release?term=&season=&ep=` | `[{guid, title, size, botName, channelName, serverName, packetId, age}]`, `age` in seconds, `null` if XG does not know |
| `POST /release` `{guid}` | downloads the packet, like `PUT /packets/{guid}` `{"enabled": true}` |

A page is `{page, pageSize, sortKey, sortDirection, totalRecords, records}`, `pageSize` at most 500.

`GET /release` is the Prowlarr search: it asks the bots of the networks with a live search, or xdcc.eu, with all their limits and caches, and waits up to a minute for them. Each search with a new title costs the same messages to the bots and requests to xdcc.eu as one from Prowlarr.

**Real time.** The ASP.NET Core SignalR hub at `/signalr/messages` (every request below `/signalr` needs the cookie, or no login by the security settings, else 401: negotiate, the WebSocket, every poll; a connection gets nothing once the security settings no longer let it in) calls `receiveMessage(message)` on every client, with `message = {name, body: {action, resource}}`: `name` is `server`, `channel`, `bot`, `file`, `search`, `apikey`, `notification` or `packet`, `action` `added`, `updated` or `deleted`, `resource` the object as the routes above answer it (only `{guid}` when deleted). An object is updated at most once a second, the last state always comes. Packets are only sent while they are downloaded, or when their download is asked for or cancelled; a new or removed packet updates its bot's `packetCount`.

## Security settings

Settings › General › Security and Host, as in Sonarr; in `xg.config` the settings of the same names. Security changes take effect at once, Host changes at the next start.

| Setting | Default | What it does |
| --- | --- | --- |
| Authentication (`AuthenticationMethod`) | Forms | **Forms**: the login page and its cookie. **Basic**: the browser asks for the web password in its own window (any user name; XG answers 401 with `WWW-Authenticate: Basic realm="XDCCGetarr"` until it gets it; a wrong one is logged and answered after a second); there is no logout. **External**: XG asks for no password at all, for a reverse proxy in front of it that does the login (Authelia, Authentik, basic auth of the proxy): only with XG reachable through that proxy only |
| Authentication Required (`AuthenticationRequired`) | Enabled | **Disabled for Trusted Networks**: a browser in the trusted networks needs no login and no cookie, when it opens XG by an IP address, `localhost` or a name without dots (`http://192.168.1.10:5556`, `http://nas:5556`). Under any other name (`xg.home.lan`, a proxy's) the login is still asked, unless it is one of the Trusted Host Names: a web page can point a name of its own at XG (DNS rebinding) and would otherwise get in from your browser |
| Trusted Networks (`TrustedNetworks`) | `10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, 127.0.0.0/8, ::1/128, fc00::/7, fe80::/10` | who may skip the login (above), and which proxies' `X-Forwarded-For` is read (below) |
| Trusted Host Names (`TrustedHostNames`) | empty | names you open XG under (`xg.home.lan, nas.local`) for which Disabled for Trusted Networks skips the login too, as for an address; shown only with that setting. Exact names, any case, without the port and a trailing dot: no wildcards, `*.home.lan` is refused, and so is a subdomain of a listed name. At most 20, each a DNS name (letters, digits, hyphens and dots, parts of 1–63 characters, at most 253); no address, port or scheme. List only names whose DNS you control (your LAN's DNS or `/etc/hosts`): a page under such a name gets in without a password from a trusted network. Not a wildcard DNS service (`nip.io`, `sslip.io`): anyone can make a name there point anywhere |
| Allowed Networks (`AllowedNetworks`) | empty: every network | outside them XG answers everything with 403: the interface, its files, the web API, the hub and the Newznab and SABnzbd APIs |
| Bind Address (`BindAddress`) | `*` | the interface XG listens on: `*`, `localhost` or an address of the host |
| Port Number (`WebserverPort`) | 5556 | the port of the interface and of every API |
| URL Base (`UrlBase`) | empty | serve everything below a path, like `/xg`, for a reverse proxy at `https://home.example/xg/` (forward the path unchanged); `/` then redirects to it. Prowlarr, Sonarr and Radarr need the URL base in their settings of XG |
| Instance Name (`InstanceName`) | XDCCGetarr | the title of the browser tab and the header |
| Allowed Hosts (`AllowedHosts`) | empty: any host | the names and addresses XG answers under, as in the *arr apps; a request whose Host header (without the port, any case, a trailing dot ignored) is not one of them gets 400 on every route, before Allowed Networks are looked at. Names with or without dots (`xg`, `localhost`, `xg.home.lan`) and IP addresses (`192.168.1.10`, `::1` or `[::1]`), at most 50; no port, scheme or wildcard. In effect at once, as the security settings. A refused host is logged once a minute |

Networks are CIDR (`192.168.0.0/16`, `fd00::/8`) or single addresses, IPv4 and IPv6; an IPv4 client on a dual-stack socket (`::ffff:192.168.1.5`) counts as its IPv4 address.

**Who is the client.** XG decides by the address of the TCP connection. Only when that peer is itself in the trusted networks (a reverse proxy) does it read `X-Forwarded-For`, all of its headers in order: the client is then the right-most address in it that is not trusted (what is left of it the client may have written itself), the left-most when all of them are; an entry that is no address makes a client that is neither trusted nor allowed. The header of a peer that is not trusted is ignored. Behind a proxy, Allowed Networks must take the proxy and the client alike: a trusted host that is not allowed can not get in by naming an allowed client.

**Behind a reverse proxy**, let it pass the browser's own Host header on (nginx: `proxy_set_header Host $host;`). A proxy that sends XG its own address as the Host (nginx's default `proxy_pass http://127.0.0.1:…`) makes every request look like one to a local name, so the trusted bypass would apply under any name the browser used.

**Behind NAT.** If every client reaches XG through one trusted address without `X-Forwarded-For` (a reverse proxy on the same host that does not send it, or Docker's userland proxy, where clients come from the bridge gateway `172.17.0.1`), every client counts as trusted. Look at the address the Security page shows for a browser of another machine before you disable the login.

**Always.** The Newznab and SABnzbd APIs need their API key from every network and in every mode: no login and no trusted network replaces it, and Basic does not ask them for a password. The web API keeps its `X-Requested-With` header in every mode, also without a login, so a page of another site can not make a trusted browser change XG. Every answer, a 401 or 403 too, has the frame headers.

**Lock-out.** The page shows the address XG sees the browser as, and a change that would refuse it (or switches to Basic or External, or lets networks or host names in without a password) is saved only after a confirmation that lists what will change. If you lock yourself out anyway (an Allowed Network without your address, a lost password with Basic, a proxy gone with External), stop XG, edit `/config/.config/XG/xg.config` and start it again, e.g. empty the allowed networks and go back to the login page:

```xml
<setting name="AllowedNetworks" serializeAs="String">
    <value />
</setting>
<setting name="AuthenticationMethod" serializeAs="String">
    <value>Forms</value>
</setting>
```

A value XG does not know is logged at start and never opens more: an unknown authentication is Forms, an unknown requirement Enabled, a network or host name that is none is left out, and allowed networks that are all wrong let in this host only (`127.0.0.0/8`, `::1`); so do allowed hosts that are all wrong (`localhost`, `127.0.0.1`, `::1`). A wrong bind address listens on 127.0.0.1 only, a wrong URL base serves at `/`.

**Allowed Hosts must list every caller's Host**, not only the browser's: Sonarr or Prowlarr calling `http://gluetun:5556` send `gluetun`, a healthcheck calling `http://localhost:5556` sends `localhost`, a browser at `http://xg.home.local:5556` sends `xg.home.local`. Saving a list without the Host of the page that saves it asks for a confirmation first.

### From the environment

As Sonarr's `SONARR__AUTH__*`, these variables set a setting instead of `xg.config` (the Docker Compose `environment:`):

| Variable | Setting | Values |
| --- | --- | --- |
| `XG__AUTH__METHOD` | Authentication | `Forms`, `Basic` or `External`, any case |
| `XG__AUTH__REQUIRED` | Authentication Required | `Enabled` or `DisabledForTrustedNetworks`, any case |
| `XG__AUTH__TRUSTEDNETWORKS` | Trusted Networks | networks separated by commas; empty: none trusted |
| `XG__AUTH__TRUSTEDHOSTNAMES` | Trusted Host Names | names separated by commas; empty: none |
| `XG__AUTH__ALLOWEDNETWORKS` | Allowed Networks | networks separated by commas; `*`: every network (an empty value is refused) |
| `XG__SERVER__ALLOWEDHOSTS` | Allowed Hosts | hosts separated by commas; `*`: any host (an empty value is refused) |

They are read at start and take precedence over `xg.config`, which keeps its own values: they are never written to it, so removing a variable brings the file's value back. A variable that is not set changes nothing. An empty Trusted Networks or Trusted Host Names value means none; Allowed Networks and Allowed Hosts need `*` to allow everything, and an empty value there, or for the method and the requirement, is wrong (a variable such as `${ALLOWED}` left undefined in a compose file never opens the server). A name with the wrong case, such as `xg__auth__required`, is not read: XG logs a WARN naming it. The values are checked as the page checks them; a wrong one is logged as an ERROR naming the variable and what is wrong, and the whole variable is ignored, a list too when only one entry is wrong: the setting keeps `xg.config`'s value, a typo never opens more or takes your network out of a list. XG logs one INFO line at start with the settings it took from the environment. The page shows them read-only ("Set by XG__AUTH__REQUIRED in the environment"), and a PUT of `/api/v1/config` that changes one is refused with 400 (GET lists them in `fromEnvironment`).

```yaml
    environment:
      XG__AUTH__REQUIRED: DisabledForTrustedNetworks
      XG__AUTH__TRUSTEDHOSTNAMES: xg.home.lan
      XG__SERVER__ALLOWEDHOSTS: xg,xg.home.local,localhost
```

## Security warning

XG is an old application. Since 4.0 its web stack is ASP.NET Core (Kestrel, SignalR) on .NET 10, but its login is a single password and the Newznab and SABnzbd APIs only an API key.

**Do not expose the XG web interface directly to the public Internet.**

For normal use, keep it accessible only on a trusted LAN. If remote access is required, place it behind an appropriately secured reverse proxy with authentication and TLS.

## Release naming

Application version:

```text
4.0.0.0
```

Image tags are `<version>-<commit>`, for example `4.0.0.0-45e1fe3`; `latest` follows `mono-2026`. The last upstream release, `v3.3.3.2-mono2026`, is where this fork started.

## Original project

Everything below this point is the original XG project documentation. Its pictures show the old web interface, which XDCCGetarr replaced; its parts about the statistics graphs and `/api/1.0`, which went with it, are left out (see [What's changed](#whats-changed)).

---

[![XG](http://xg.bitpir.at/images/xg_bw.png?v=3)](http://www.larsformella.de/lang/en/portfolio/programme-software/xg)

XG, called __X__dcc __G__rabscher, is a XDCC download manager. Grabscher is the german word for grabber :-)


# What makes it special?
XG is just a command line app which connects to one or multiple IRC networks and handles the whole network communication. The IRC servers, channels, bots and packets are presented within a nice and stylish web frontend. There you can search and download packets.

You can run XG on every machine that runs .NET 10 (Linux, Windows, macOS; the image is for amd64 and arm64) - even root servers without x(org), or an old weak pc running linux without a monitor - and control your downloads with your browser from everywhere. You don't have to keep a big PC running, but just a small download box which handles all the IRC stuff.


# How do i use it?
Run the program and point your browser to __127.0.0.1:5556__. The default password is __xgisgreat__. If you already added some servers and channels, it will take some time untill the Webfrontend is up and running. This is due to the build in SQLite database which is not really performant and takes some time to load the saved objects.

![Password Dialog](http://xg.bitpir.at/images/help/login.png?v=3)

## At first: change the settings
You can do this directly in the web frontend. Just click on the __Config__ link in the options menu.

![Options](http://xg.bitpir.at/images/help/options.png?v=3)

This is a small explanation to help you set the correct options. If you don't want to use a special feature, just disable it.

![Settings part 1](http://xg.bitpir.at/images/help/settings_1.png?v=3)

The web server password is filled with __xgisgreat__ and the port ist __5556__. The IRC passport and email can be left blank and are just needed if you want use nickserv.

![Settings part 2](http://xg.bitpir.at/images/help/settings_2.png?v=3)

### Filehandlers
If a packet is downloaded you can run several commands. If the regex of a file handler matches the file's full path (ignoring case), the process is started. A process is defined by a command, arguments and the next process. The next process can be left empty and only is called if the current one is successfully executed.

![Settings part 3](http://xg.bitpir.at/images/help/settings_3.png?v=3)

The following handler matches all rar / zip archives. It will create a separate folder, extract the archive into it and removes the archive. Every process is executed only, if the previous one was successfully. Because of this, the handler won't delete the archive if he could not extract it.

![Settings part 4](http://xg.bitpir.at/images/help/settings_4.png?v=3)

You can add as many file handlers as you want. They are also stored in the settings file.

#### Arguments
You can use different placeholders in your arguments:

* __%PATH%__ = full path of the file, like __/the/full/path/to/file_complete.rar__
* __%FOLDER%__ = full path of the folder of the file, like __/the/full/path/to__
* __%FILE%__ = the complete file name, like __file_complete.rar__
* __%FILENAME%__ = just the file name, like __file_complete__
* __%EXTENSION%__ = just the file extension, like __rar__

XG splits the arguments at spaces and quotes, so put each placeholder in double quotes, like __x "%PATH%" "%FOLDER%/"__: a folder you chose may have spaces.

### Change settings manually
If you want to change the settings manually, you have to change the file named __xg.config__ located in your user folder:

* Windows 7: C:\Users\Username\AppData\Roaming\XG
* Linux: /home/Username/.config/XG
* Mac: /Users/Username/.config/XG

## Add servers and channels
Now you have to add IRC networks and channels. The bots and packets are generated and updated automatically. If you don't know which server and channels to add, try the integrated [xg.bitpir.at](http://xg.bitpir.at) search or add a XDCC link.

Normally the bots will announce their pakets directly in the channel. If they are silent, you can check the option __Check user versions__ and XG will ask the voiced users about their version. If XG detects an iroffer he will try to send __xdcc list__ commands to get packet lists. __\_DO NOT\___ check the option unless you know, that the bots in this channel wont announce their packets. Otherwhise you mostly will be banned!

![Server / Channel Dialog](http://xg.bitpir.at/images/help/servers.png?v=3)

## Search
You can search for packets by entering a custom search term and just hit enter. If your want to save your search, just click on the thumb button. Deleting a search works the same. The search items are working with the internal and external search and are also saved into the database. If you want to exclude words from your search you can use "-". To search for packages and exclude TS releases you could use **Spiderman -TS**. The size of packets can be controlled by the size box. Only packets which are bigger than the given value are displayed. If you don't want to use this feature, leave this field blank or zero.

![Search](http://xg.bitpir.at/images/help/search.png?v=3)

XG supportes wildcard searches to be able to search for tv shows. If you search for **under the dome s02e\*\*** you will get results for all season 2 episodes from 01 to 99. Even multiple wildcards are supported: **under the dome s\*\*e\*\*** will return results for all season from 01 to 10 and  episodes from 01 to 30. Because multiple wildcard searches are expensive, the results are limited to 10 seasons and 30 episodes.

The results are displayed in a table and the packets can be grouped by their bot or wildcard search. The grouping can be disabled, but you will lose some important informations. If you click on a packet icon, XG will try to download it and keeps you up to date with updated packet informations. The packet icon will match the file ending, so there are different versions.

![Packet Icons](http://xg.bitpir.at/images/help/search_results_bot.png?v=3)

![Packet Icons](http://xg.bitpir.at/images/help/search_results_wildcard.png?v=3)

## Notifications
If something happens inside XG you will get a notification. This can also be shown via your browser if you allow it.

![Notification Icon](http://xg.bitpir.at/images/help/notification.png?v=3)

## XDCC Links
You can add XDCC links in the following dialog. A XDCC link must have the following structure:

> xdcc:// __server__ / __server-name__ / __channel__ / __bot__ / __packet-id__ / __file-name__ /

The server, channel and bot is automatically added. If the server is connected and the channel joined, the packet will be requested.

![XDCC Links](http://xg.bitpir.at/images/help/xdcc-links.png?v=3)

The server and channel are not deleted after the packet is complete, so if you don't need them anymore, you have to delete them yourself.

## Shutdown XG gracefully
If you want to shutdown XG, just ctrl+c the process or close the command window.

# Upgrading XG
If you are upgrading from version 2 to 3, you should finish your downloads and write down your servers and channels, because XG 3 is not able to load the data generated by previous versions.

XG 3.2 kept its data in **xgobjects.db** (SQLite), XG 3.3 in **xgobjects.db4o**, XDCCGetarr since 3.4 in **xgobjects.sqlite**. XDCCGetarr no longer converts the 3.2 file, and since 3.5 no longer imports the 3.3 one: upgrade from 3.2 through XG 3.3.3.2, then from 3.3 through 3.4.0.0 ([Upgrading from 3.3](#upgrading-from-33-db4o)).
 
## Unnecessary Files
Because XG changed some internal routines you can safely delete the following files in the config folder:

### prior version 3.5
* XG/xgobjects.db4o (once 3.4 has imported it into xgobjects.sqlite)

### prior version 3.4
* XG/xgsnapshots.db

### prior version 2
* XG/xgsnapshots.bin
* XG/xgsnapshots.bin.bak
* XG/statistics.xml

### prior version 3
* XG/xg.bin
* XG/xg.bin.bak
* XG/xgfiles.bin
* XG/xgfiles.bin.bak
* XG/xgsearches.bin
* XG/xgsearches.bin.bak
* XG/settings.xml


# Running XG

The [Docker image](#docker) is the supported way. Without Docker, XG needs the **ASP.NET Core 10 runtime** (`aspnet-runtime-10.0` on Debian and Ubuntu, or from Microsoft):

```bash
dotnet publish XG.Application/XG.Application.csproj -c Release -o xg
dotnet xg/XG.Application.dll
```

XG refuses to run as root. Its data goes to `$XDG_CONFIG_HOME/XG/`, or `~/.config/XG/` when that is not set.
