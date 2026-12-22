<img src="ui/public/favicon.svg" alt="XDCCGetarr logo" width="112" align="right">

# XDCCGetarr

**XDCCGetarr** (still **XG** for short) downloads from XDCC bots on IRC and works as an indexer and download client for Prowlarr, Sonarr and Radarr. It is a hard fork, developed on its own since 2026-12-19, of:

- **XG (XDCC Grabscher)** 3.3.0.0, created by **Lars Formella** (2012–2014). Its source files keep his copyright notices and still say "XG - XDCC Grabscher";
- **xdcc-grabscher** 3.3.3.2 by CaptainEpix (2026), which revived XG for modern Mono and Docker. Its changes are listed below.

It reports itself as **XG 4.0.0.0**.

**License:** GNU General Public License, version 3 or later ([LICENSE](LICENSE)). XG's files are licensed "version 2 or any later version", which allows it. The bundled IRC library SmartIrc4net (`Meebey.SmartIrc4net/`, LGPL-2.1 or later, see [its README](Meebey.SmartIrc4net/README.md)) keeps its own license. The web interface (`ui/`) includes code from Sonarr, also GPL-3.0-or-later ([ui/README.md](ui/README.md)).

## What's changed

### XDCCGetarr (in progress)

- **4.0.0.0** runs on **.NET 10** instead of Mono: the image is `mcr.microsoft.com/dotnet/aspnet:10.0`, still as UID:GID 99:100 with `HOME=/config`, on the same data folder. The web server is **Kestrel** (ASP.NET Core) instead of Nancy 0.23 and Nowin on Microsoft.Owin 2.1, which had known vulnerabilities; the web interface, the web API v1 and the Newznab and SABnzbd APIs answer as before (the Lab pins the 72 answers Prowlarr, Sonarr and Radarr get, byte for byte). The hub `messages` moved to **ASP.NET Core SignalR** at `/signalr/messages`, with WebSockets ([Real time](#web-api-v1-for-the-new-ui)); a client of SignalR 2's protocol can no longer connect. `/health` and `/diskspace` give a folder that hangs (a network share that is gone) 2 seconds. With 100,000 packets XG runs in about 200 MB (Mono: 265–274 MB). Going back: the previous image, `ghcr.io/bateman/xdccgetarr:3.5.0.0-<commit>`, starts on what 4.0 wrote, with [the web password back in plain text first](#going-back-before-the-hash). Basic and `POST /api/v1/login` now need the username too (`xdccgetarr` unless you changed it): a login without a username is a 400
- **3.5.0.0** no longer has db4o: it starts on `xgobjects.sqlite` only. 3.3's `xgobjects.db4o` is imported by 3.4.0.0, the bridge release: a data folder with only `xgobjects.db4o` stops XG with a FATAL that says to start 3.4 first ([Upgrading from 3.3](#upgrading-from-33-db4o)). The `XG_DB_IMPORT` variable is gone with the import
- **3.4.0.0** keeps its objects (servers, channels, bots, packets, files, saved searches, API keys) in **SQLite**, `xgobjects.sqlite`, instead of db4o. Its first start imports `xgobjects.db4o` once and never writes it again, so the previous image still starts on it
- **Security and Host settings** as in Sonarr (Settings › General, [Security settings](#security-settings)): the login page (Forms; Basic and External from `xg.config` or the environment), with a username and a password kept as Sonarr's salted hash, never in plain text, Sonarr's Remember Me (7 days, renewed as it is used, over restarts), its lockout after 5 failed logins and its reset of a lost password with a token of the log ([Login, lockout and reset](#login-lockout-and-reset)); no login from local addresses or the host itself if wanted; Trusted Networks for the reverse proxies whose `X-Forwarded-For` is believed; Allowed Hosts, under which only XG answers (400); `XG__AUTH__*` and `XG__SERVER__*` in the environment over `xg.config`; the bind address, a URL base for a reverse proxy at a path, an instance name, and an Application URL that the Connect messages link to. The defaults change nothing
- **Certificate Validation** as in Sonarr (Settings › General › Security, [Security settings](#security-settings)): Enabled (default), Disabled for Local Addresses or Disabled, for every TLS connection of XG: xdcc.eu, IRC on TLS, the IP lookup of passive DCC and the webhooks of Settings › Connect
- **Settings › Downloads** ([Downloads settings](#downloads-settings)): the Download and Temporary Folders (moved from Settings › General), **Category Folders** in a table as Sonarr's Remote Path Mappings (Category → a folder below the Download Folder, which XG creates) with Folder for Every Category, and **Passive DCC** (Ports, Public Address with the one detected; Ports File and Address Service as advanced settings). Saved in `xg.config` and in effect at once; `XG_CATEGORY_FOLDERS` and `XG_PASSIVE_DCC_*` still work and win over it, their fields read-only. A wrong variable is ignored and logged instead of turning passive DCC off, and the SABnzbd API lists the configured categories before any job used them
- **Minimum Free Space** as Sonarr's (Settings › Downloads, [Minimum Free Space](#minimum-free-space)): 100 MB by default and at least that. As in Sonarr, an offer is taken only if it fits with the minimum left free; one that does not holds its packet, not asked for again, until there is space for it, while the others go on. While the Temporary Folder, or the Download Folder on another disk, has less free, XG pauses its downloads: it asks no bot for a packet and starts no download, a transfer already running finishes, and an offer that still fits is taken. It goes on by itself within about 5 seconds once there is space. A finished file whose Download Folder on another disk lacks space waits in the Temporary Folder instead of failing. A health warning (also to Connect), *Downloads paused* and *Downloads resumed* in System › Events, and the SABnzbd queue reports *Paused*, whose 15-minute silent-bot limit stops meanwhile
- **Lidarr** (music) as Sonarr and Radarr ([Lidarr](#6-lidarr-music)): XG's Newznab API has the Audio category (3000) and Lidarr's music search (`t=music` with the artist and the album), through Prowlarr or directly; the SABnzbd API the category `music`. Searches go by the kind of file: no videos for music, no songs for TV or movies (an archive may be either). A music download goes into a folder of its own, as SABnzbd's job folders, which Lidarr imports; XG does not unpack the archives of albums, [Unpackerr](https://github.com/Unpackerr/unpackerr) does. `XG_JOB_FOLDER_CATEGORIES` sets which categories get such folders
- **Showcases** ([Showcases](#showcases)): the releases a network's bot lists in its channel are in the RSS feed Sonarr and Radarr poll, and XG looks for the pack when one is grabbed. The feed has only episodes for Sonarr and only films for Radarr now, by the name of each release, packets included. A `t=get` of a release that is gone answers HTTP 404 instead of an error in a 200, which Prowlarr took for a broken indexer
- **Settings › Connect** as in Sonarr ([Connect](#connect)): Discord and webhooks, On Grab, On Download, On Failure, On Health Issue and On Health Restored
- **Settings › UI** as in Sonarr: the short and long date formats, the time format (24 hours by default), the time zone (System default, the browser's, or one of Sonarr's zones), relative dates, the theme (Auto, Light, Dark), the header colour and the color-impaired mode, saved in `xg.config` for every browser and applied at once to every date of the interface, the days and 3-hour marks of System › Stats too (on the zone's midnight, also on a day of a DST change). Unlike Sonarr, XG refuses a zone outside the list (400), and the dates are in the zone through the browser's `Intl.DateTimeFormat` instead of moment-timezone, which XG's interface does not use
- **Log files** as in Sonarr (System › Log Files, [Log files](#log-files)): `logs/xg.txt` beside `xg.config`, rolling at the Log Size Limit (1 MB), the level in Settings › General › Logging, to open, download or clear in the interface; the NickServ password and the API keys never reach them
- **Backups** as in Sonarr (System › Backup, [Backups](#backups)): a zip of the store, the settings and the SABnzbd jobs, now or every 7 days, kept 28 days; restored from the list or an upload after a check, at the next start
- **Tasks** as in Sonarr (System › Tasks, [Tasks](#tasks)): XG's recurring jobs with their interval, last and next execution, run now from the page, and the queue of their runs
- **Event details** as in Sonarr (System › Events): a click on an event opens its Details, with the message and, for a failure, the reason XG logged (a wrong port, an unknown public address, a size that does not match, a refused offer, the error of a move that failed, a kick…). Two differences: XG keeps no message for an event, so the message is composed from the event and the names in its row; and the second block is labelled **Reason**, where Sonarr shows the Exception, as it holds the line of the log, not a stack trace. Secrets are masked in it as in the log files, and bidi and zero-width characters removed; it is at most 2,000 characters and kept in memory with the newest 1,000 events. A file that could not be finished is now among the events (it was never kept)
- **Table Options** as in Sonarr (the Queue and History tables): the page size, and the columns shown, hidden and reordered by drag (or a column's move menu, from the keyboard), kept in the browser
- **Keyboard shortcuts** as in Sonarr: `?` (or the keyboard button in the header) lists them, `Esc` closes a modal, `Ctrl+S` (`Cmd+S` on a Mac) saves the settings page you are on
- A second XG on the same data folder stops at start, before it writes anything there (`xg.config` included), instead of writing over the first one's changes
- A statistics sample every 5 minutes, for the Stats page (System › Stats, the time XG was off as hatched bands): bytes received, bots online, packets known, and whether each enabled network is connected
- A **new web interface** at `/`, built on Sonarr's components and styles (React, Vite; source and its notice in [ui/](ui/README.md)). It replaces the old Angular interface; `/v2`, where it was first served next to the old one, redirects to the same page at `/`. Today: login, Search (known packets, or asking the networks as a Prowlarr search does), Queue, History, Networks and their channels, Settings (downloads, connect, general, UI, API keys), System status (health, disk space), tasks, events and stats (downloads, networks and catalogue over a day, week or month)
- A JSON API under `/api/v1`, with a SignalR hub `messages`, for the new interface ([Web API v1](#web-api-v1-for-the-new-ui)). SABnzbd jobs now remember which application added them (its User-Agent name)
- Removed the old web interface with its twelve SignalR hubs (all of `/signalr` but the hub `messages`), its `POST /login` and `POST /shutdown`, the REST API `/api/1.0` and the RRD statistics (`xgsnapshots.db`, written with SharpRobin for the old interface's graphs). The web API v1 and the statistics samples in `xgobjects.sqlite` replace them; an `xgsnapshots.db` left in the data folder can be deleted. The API keys stay for Newznab and SABnzbd
- A file handler runs its next command only when the one before exited with code 0. It went on after a command that failed without writing to its error output (so a failed extract could be followed by deleting the archive), and stopped after one that worked but printed warnings there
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

Every commit to `main` is published to the GitHub Container Registry, for amd64 and arm64:

```text
ghcr.io/bateman/xdccgetarr:latest
ghcr.io/bateman/xdccgetarr:4.0.0.0-<commit>
```

`latest` follows the newest commit; a versioned tag stays fixed. To roll back from 4.0 (.NET), start the previous tag, `3.5.0.0-<commit>` (Mono), on the same `/config`: the data folder is the same, once you have put [the web password back in plain text](#going-back-before-the-hash) in `xg.config`. Use either one instead of `xdccgetarr` in the examples below if you do not want to build the image yourself.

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

**Log in as `xdccgetarr` with the default password `xgisgreat`**: the interface then asks for a password of your own at once, and lets you choose another username (later: Settings → General → Security).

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
| `showcase.json` | what the [showcases](#showcases) listed; not in the backups, the bots list it again |
| `xg.config` | the settings |
| `Backups/` | the backups of System › Backup, in `manual/` and `scheduled/` ([Backups](#backups)) |

### Backups

As in Sonarr, System › Backup makes a zip of XG's data and restores one. Unlike Sonarr's `sonarr_backup_v{version}_{yyyy.MM.dd_HH.mm.ss}.zip`, a backup is named `xg_{yyyy.MM.dd_HHmm}.zip` (e.g. `xg_2026.12.21_1206.zip`), shorter to read in the list and in a download folder; the version is only in its `INFO`, and nothing reads it from the name. The backups of older XGs, `xg_backup_v{version}_{yyyy.MM.dd_HH.mm.ss}.zip`, are still listed, downloaded and restored, and in `scheduled/` aged out by the retention; no other file there is taken for a backup:

| In the zip | |
|---|---|
| `xgobjects.sqlite` | a copy of the store taken with SQLite's online backup while XG runs, with what was not written yet; never a copy of the open file |
| `xg.config` | the settings, as XG has them at the time |
| `arr-jobs.json` | the jobs of the SABnzbd API, if there are any |
| `INFO` | the version of XG and the time |

The search index is not in it: XG builds it in memory from the store at every start. Nor are the logs, the downloads or `log4net.xml`.

- **Backup Now** writes one to `Backups/manual/`; XG never deletes those. A second one in the same minute gets `_(1)`, `_(2)`, … before `.zip`, as a finished download does.
- **Scheduled**: every *Interval* days (Settings › General › Backups, 1 to 7, 7 by default; Folder, Interval and Retention are shown always, where Sonarr has them as advanced settings) XG writes one to `Backups/scheduled/`, an interval after the newest scheduled one, which a restart does not change; with none yet, or when the interval has passed while XG was off, at the first check, a minute after the start; then XG checks every hour. Before each, the scheduled backups older than *Retention* days (1 to 90, 28 by default) are deleted.
- *Folder* is `Backups` beside `xg.config` by default; a relative folder is below the data folder, an absolute one is taken as it is, but never XG's `ui` folder or one below it, whose files are served without the login (followed through symbolic links, and with no `..` part; the same holds for the Download and Temporary Folders, where a downloaded page or script would be served from XG's own address, and for a category folder below the Download Folder).
- **Restore**, from the list or from a zip uploaded on the page (at most 500 MB), asks for the web password every time, also of a logged in browser and where the login is skipped (Disabled for Local Addresses, External): a restore replaces `xg.config` and so its file handlers, which run command lines, as changing the [file handlers](#file-handlers) does. A missing or wrong password is a 401 with `passwordRequired`, after the delay of a wrong login, and nothing is staged. It then checks the zip: it must hold `xgobjects.sqlite` or `xg.config` and nothing but the files above, each no larger than it may be and 2 GB together (a store larger than that is backed up, with a WARN in the log, but XG can not restore it); the store must pass SQLite's quick check, read without running any code of its schema, and hold XG's tables and a schema this XG knows, and nothing XG does not make (no other table, index, trigger or view); `xg.config` must be XG's settings. A zip that fails is refused with the reason, and nothing changes. A zip that passes is left as `xgobjects.sqlite.restore`, `xg.config.restore` and `arr-jobs.json.restore`, in place of what an earlier restore left; XG then stops cleanly, and at its next start puts them in place before it reads any of them, all or none: if one can not be moved, every file goes back and XG starts on what it had (the restore is tried again at the next start); if one can not even be moved back, XG logs a FATAL and stops before it reads or writes `xg.config` or the store, rather than start on default settings or an empty store: restart it once the cause is gone (a full disk, permissions) and it sorts the `*.restoring` files out itself; don't rename them by hand. What a restore left set aside (`*.restoring`, after XG stopped in the middle) is put back at the next start, or kept as `*.pre-restore` beside the real file; the store's WAL files go back only with the store they belong to, never beside a restored one. The files they replace stay as `*.pre-restore` (the last ones only, the store's WAL files with it), to go back by hand.
- **XG restarts by stopping**: the container must start it again, so it needs `restart: unless-stopped` (or `always`), as in the compose file. The page waits for XG to answer again and reloads.

A backup holds the API keys (in the store) and `xg.config` as it is, with the username, the hash of the web password (never the password itself) and the IRC (NickServ) password in plain text, all of them readable by whoever has the zip (a backup made before the upgrade, and an `xg.config.pre-restore` a restore set aside, still hold the web password in plain text: delete them once you no longer need them; a restored old backup is hashed at the next start like any other): the key of the login cookies, `xg.sessionkey`, is in no backup (a restore logs nobody out by itself, the restored `xg.config` does when its password differs); a backup is served only with the web password, asked every time, also of a browser that is logged in and of a client the login is skipped for ([Security settings](#security-settings)), and should be kept as safe as `xg.config` itself.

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

**Rolling back** to the 3.4 image works: it starts on the `xgobjects.sqlite` this version wrote, with what changed since, and with [the web password back in plain text first](#going-back-before-the-hash). Going back to 3.3 means `xgobjects.db4o` as it was at the import, without anything changed since: an API key deleted after the upgrade is valid again there.

## Downloads settings

Settings › Downloads, before Connect: where the downloads go and how XG receives them, in `xg.config`. The **Folders** (the Download Folder, and the Temporary Folder as an advanced setting) moved there from Settings › General and work as before; with them is Sonarr's [Minimum Free Space](#minimum-free-space). **Category Folders** ([a folder per category](#5-optional-a-folder-per-category)) and **Passive DCC** ([Passive DCC](#passive-dcc)) are in effect as soon as they are saved: the next finished file goes into its category's folder, the next passive offer uses the new ports and address. A row of Category Folders is added, changed or deleted in its own window and saved at once, as Sonarr's Remote Path Mappings; the other fields with Save Changes. Neither asks for the web password: XG only listens on the ports and asks the address service, the ports file is never shown, and a folder is named below the Download Folder. `XG_CATEGORY_FOLDERS` and `XG_PASSIVE_DCC_*` keep their names and win over `xg.config` (read once at the start); the page shows their fields read-only, as Security does for `XG__AUTH__*`.

Where XG differs from Sonarr, and why:

- Sonarr has no such page: it sends its downloads to a download client and only maps that client's paths. XG is the download client, so its own downloads have a page where Sonarr has Download Clients.
- Category Folders borrow the table and the window of Sonarr's Remote Path Mappings, but are a list in `xg.config`, saved with `PUT /config`, not a REST resource with ids: there is nothing else to point at a row.
- A folder is relative to the Download Folder, never absolute and without `..`, and XG creates it. It may be a symbolic link you made (`dl/tv` to another disk): XG follows it, but never into its `ui` folder. Relative folders mean that the *Arr reaches XG's downloads through one mapping of the Download Folder, which then covers every category.
- No folder browser: a folder below the Download Folder is a name typed, and listing XG's file system to the browser would show more than that.

### Minimum Free Space

Sonarr's setting, with its label, help text, unit and limits: in MB, 100 by default and never less (a lower value is a 400, and an `xg.config` edited by hand below 100 counts as 100). In effect at the next check. XG looks every 5 seconds at the free space (what XG may still write, .NET's `DriveInfo.AvailableFreeSpace`) of the **Temporary Folder**, where the parts of the downloads are written, by default on `/config` with the database, and of the **Download Folder** when it is on another disk: another device of the deepest mount point above it in `/proc/self/mountinfo` on Linux, so `/config` and `/downloads` bind-mounted from one disk count as one; another drive elsewhere. A symbolic link on the way (`dl` pointing to another disk) is followed first.

**Every offer must fit**, as Sonarr refuses a release that would leave less than the minimum: what the offer still has to send, plus what the running downloads still need, plus the minimum, must be at most the free space of the Temporary Folder. On the Download Folder's own disk the whole files count: the offer's, the running downloads', and the finished files waiting to be moved there. An offer taken counts as running from then on, also before its transfer is connected, so two offers arriving together do not take the same space. One that does not fit is refused with `XDCC CANCEL` and one WARN naming the sizes, and its packet is **held**:

- The packet stays enabled and nothing is blocklisted, but XG does not ask for it again while it is held; the bot's other packets, and other bots, go on.
- Every 5 seconds XG compares the free space with what the packet needs; once it fits, the packet is let go and its bot asked again at once. One packet per check, the one held longest, so its offer is counted before the next is weighed. A packet disabled or removed, or whose bot left, is forgotten.
- Its SABnzbd slot is `Paused` (the queue is not), and its 15-minute silent-bot limit stops as while paused, starting again when it is let go.
- The held packets are kept in memory only: after a restart XG asks for them again, and an offer that still does not fit holds them again.

An offer that needs more than a checked folder's **whole disk**, with the minimum kept free, could never fit: XG does not hold it but cancels it and disables the packet, as for a broken offer, with a *Packet does not fit on the disk* event and an On Failure in Settings › Connect (once, also for its SABnzbd job), so its SABnzbd job fails (*The file does not fit on XG's disk: …*) and the *Arr moves on to another release.

While one of the folders has less than the minimum free, the downloads are **paused**:

- XG sends no XDCC request to a bot and starts no new download. A packet you or an *Arr enable waits, still enabled.
- A transfer already running is allowed to finish.
- An offer that arrives meanwhile (a bot whose queue reached XG) is taken if it fits, as always; one that does not is refused and held as above.
- XG goes on by itself, within about 5 seconds of there being space again: the bots that waited are asked at once.
- Health warns *Downloads paused: less than 100 MB free on /config/tmp/* (`FreeSpaceCheck`), which reaches Settings › Connect as an On Health Issue, and On Health Restored once it goes on. System › Events has *Downloads paused* and *Downloads resumed*, with the folder and its free space as the Reason.
- The SABnzbd queue answers `"paused": true` and the status `Paused`, SABnzbd's own pause, which Sonarr and Radarr show on every item; a waiting job's slot is `Paused`, a running one `Downloading`. The 15-minute limit for a silent bot stops: it starts again from the resume, as XG asked no bot meanwhile.
- When the free space can not be read (a network share that tells no size, or an error), XG does not pause for that folder and logs it once.

A finished file is moved from the Temporary Folder into the Download Folder (or its category's folder). On another disk the move copies, so when that disk lacks the file's size plus the minimum, the move **waits** instead of failing: the file stays in the Temporary Folder, its packets disabled and its SABnzbd job *Moving*, with one WARN; XG moves it at the first check with space. Its job stays *Moving* also over a restart, and completes when the file is moved; if the file is removed meanwhile, the job fails. A file found complete in the Temporary Folder at the start is finished at the first check, a few seconds later, once the SABnzbd API names its category's folder.

Where XG differs from Sonarr, and why:

- Sonarr refuses one release at a time (a grab, then an import that would go below the minimum); XG refuses one offer at a time too, and holds its packet until there is space instead of the *Arr searching for another release. Only an offer bigger than the whole disk fails, so the *Arr does search another. Sonarr never pauses; XG is the download client, so it also pauses all its downloads below the minimum and resumes them, which keeps the partial files of running downloads from filling the disk with the database.
- Sonarr has no health check and no events for it; XG warns while paused, and the events say when and why it paused and went on.
- Sonarr checks the series' root folder; XG checks the Temporary Folder, and the Download Folder only when it is on another disk: on the same disk the move is a rename and needs no space, and its free space is the Temporary Folder's.
- A move that lacks space waits and is done later; Sonarr's import would be rejected.

## Passive DCC

Most bots open a port and XG connects to them. Some bots only offer **passive** (reverse) DCC: XG has to open a port, tell the bot its public address, and the bot connects to XG. This needs a few ports that are reachable from the internet.

1. Pick a few ports, e.g. `50000-50004`. Each port carries one passive transfer at a time.
2. **Forward them on your router** (TCP) to the machine running XG.
3. **Publish them on the container** with the same numbers, e.g. `-p 50000-50004:50000-50004` (on unRAID add them as ports, or put that into *Extra Parameters*).
4. **Tell XG** in Settings › Downloads › Passive DCC (in effect at once), or with environment variables, which win over the settings (the page shows such a field read-only). An empty variable counts as not set; a wrong one is ignored, with an ERROR in the log, and the setting of `xg.config` is used instead:

| Setting (`xg.config`) | Variable | Example | Meaning |
| --- | --- | --- | --- |
| Ports (`PassiveDccPorts`) | `XG_PASSIVE_DCC_PORTS` | `50000-50004` | Ports XG listens on. A `listen:public` pair like `50000:61234` advertises a different outside port, for routers or VPNs that forward another port to the container. Lists are separated by commas. |
| Public Address (`PassiveDccAddress`) | `XG_PASSIVE_DCC_IP` | `203.0.113.7` | Your public IPv4 address, as four dotted numbers. Optional: XG looks it up at startup, after a change (and every 30 minutes) at `api.ipify.org`, `checkip.amazonaws.com` or `icanhazip.com`; the page shows the address it found. |
| Ports File (`PassiveDccPortsFile`, advanced) | `XG_PASSIVE_DCC_PORTS_FILE` | `/gluetun/forwarded_port` | Optional file with the port(s) to use, read before every transfer (its first 4 KB). A file that holds no ports is an ERROR naming the file, never what it holds. |
| Address Service (`PassiveDccAddressUrl`, advanced) | `XG_PASSIVE_DCC_IP_URL` | | Optional service returning the public address as plain text, instead of the defaults: an `http` or `https` URL without a user name or password. XG reads the first 64 characters of its answer, which must be four dotted numbers. |

```bash
docker run -d \
  --name xdccgetarr \
  -p 5556:5556 -p 50000-50004:50000-50004 \
  -e XG_PASSIVE_DCC_PORTS=50000-50004 \
  -v /path/to/config:/config \
  -v /path/to/downloads:/config/.config/XG/dl \
  xdccgetarr
```

**Behind a VPN** (e.g. XG sharing the network of a gluetun container): the ports have to be forwarded by the VPN provider, and not every provider offers that. Because XG looks up its address through its own connection, it finds the VPN's address by itself. If the provider forwards a fixed port, set it in Ports; if the forwarded port changes on every connection, share gluetun's port file with XG and point the Ports File at it.

Only the address a bot announced may connect to a passive port; the port is closed again after the transfer or after 90 seconds without a connection. Without ports (or a ports file), passive offers are rejected as before, and bots which sent one are left out of the Prowlarr/Sonarr/Radarr search results for 7 days.

## Network definitions and search

The bots of many networks never announce their packs and keep their lists to themselves: they only answer `xdcc search`. For such a network, put a definition in `/config/.config/XG/networks/<name>.json`. At start XG reads every `*.json` file there and

- adds the server and the channels it does not have yet (a server or channel you disabled stays disabled), and turns off asking every bot in those channels for its version; when a definition names another `server.host` than at the last start, XG removes the server of the old host first, or it would connect to the network twice with the same nick (the hosts are kept in `/config/.config/XG/networks.hosts`; a server no definition added stays);
- answers a Prowlarr/Sonarr/Radarr search with a title by looking the title up, in one of two ways, and waits up to a minute for the answer. The packets found are then returned like announced ones. The RSS feed never searches, and neither does a further page of results;
- reads what the network's [showcases](#showcases) list, for the RSS feed.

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
| `server.host`, `server.port` | port `6667` | Port 6697 means TLS, its certificate checked as Settings › General › Security › Certificate Validation says (valid, by default); a network with a self-signed certificate needs its plain port, or a weaker Certificate Validation |
| `channels` | | Joined at start |
| `season` | none | How release names write a season: `{season}x` for `3x01`, `s{season:2}e` for `S03E01`. A season or episode search adds it to the title |
| `showcases` | none | The bots that list new releases in a channel, see [Showcases](#showcases) |
| `xdccEu` | none | Search on xdcc.eu; excludes `search` |
| `xdccEu.url` | `https://www.xdcc.eu/search.php` | Only for the lab |
| `botGroups[].nick` | | Regular expression for the nicks of bots that carry the same files; one of them is asked |
| `botGroups[].categories` | | `tv`, `movies`, `music` or more of them: a TV search only asks `tv` groups, a music search `music` groups, a search without category asks all |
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

### Showcases

Many networks have a bot that lists the new releases in a channel, one a line, without packs: `[21/12] Some Show 1x04 ITA WEB DLRip x264 GRP mkv`. Declared in the network's definition, these releases are in the RSS feed of Sonarr, Radarr and Lidarr:

```json
"showcases": [
  { "channel": "#example", "nick": "^Example-List$", "skipSections": "magazines|software" },
  { "channel": "#example-film", "nick": "^Film-List$", "categories": [ "movies" ] }
]
```

| Field | Default | Meaning |
| --- | --- | --- |
| `channel` | | One of the definition's `channels` |
| `nick` | | Regular expression for the nick of the bot. Write it as `^…$`: `List` alone is any nick that contains it |
| `line` | `^\[(?<day>\d{1,2})/(?<month>\d{1,2})\]\s+(?<name>\S.*\S)$` | A line with a release: the group `name`, and `day` and `month` (and `year`) of its date if it has one |
| `categories` | none | What the channel carries: `tv`, `movies`, `music` or more of them |
| `exclude` | none | Regular expression of names to leave out |
| `skipSections` | none | Regular expression of section headers whose lines are left out, up to the next header |
| `section` | `^\[#?\S+\s+[^\]]+\]$` | The header line of a section, like `[#EXAMPLE New magazines]` |

XG reads only the lines of that nick in that channel, and only channel messages (`privmsg` in the log of `XG_CHANNEL_TEXT`), not notices. The nick is not checked further: a person who takes it while the bot is away can put names in the feed. What limits that: a grab of one still needs a real pack with that name from a bot that is online; a showcase adds at most 500 new releases an hour (a WARN in the log says when more are left out); of the 20,000 XG keeps, those of the showcase with the most go first; and grabs use at most a third of the searches of a day, so the rest is left for your own.

**What a release is** comes from its name:

- an episode (`1x04`, `S01E04`, `S01 E04`, up to `29x6520`) is TV, whatever the channel carries, also when the bot cut the name before its extension;
- a video or an archive of a season (`S01`, but not `Season 3` before a year), and a video with a date in digits (`2026.12.22`, `22.12.2026`), is TV. Sonarr refuses `dd.MM.yyyy` when both numbers are 12 or less, as it can not tell the day from the month;
- a video with a year is a film, but not in a channel with only `tv`;
- an `.iso` is a film only in a channel with `movies`;
- songs, and archives, are music in a channel with `music`;
- anything else (newspapers, books, programs, a film without a year, which Radarr can not read) is left out.

**How long.** A release is in the feed for 7 days from the newest date a bot gave it (`XG_SHOWCASE_DAYS`, 1 to 90), or from when XG first heard of it if it has none, and until the bot has not listed it for 3 days. The dates are in the time zone of the machine (`TZ` in Docker). The same release in several channels or networks is one item, also with its episode written another way (`5x03`, `S05E03`). While none of its networks is connected it is not in the feed.

**A grab** takes a packet XG knows with that name, from a bot that is online; else it looks for the pack as a search does (`xdccEu` or `search`, with their limits), only on the networks that listed the release, for at most 45 seconds. It asks for the name up to the episode or the year, as the bot of that network writes it, waits behind your own searches, and uses at most a third of the day's limit (`search.maxPerDay`, and 100 of the 300 of xdcc.eu). Only then does a longer name count, when it is the only one: the same words with the group at the end, or for a name the bot cut, the same words up to the cut. At most 20 grabs look for their pack at the same time, one more is not found at once. When no bot has the pack, the answer is HTTP 404: the *Arr rejects that release and takes another. The release is then hidden for 24 hours, or, when a network did not answer, after the third time for 6 hours. On a network with neither `xdccEu` nor `search` only packets its bots announce are found.

Each grab is one line of the log, `Showcase: resolved <network> <title>` (INFO) or `Showcase: not found <network> <title>` (WARN), so that `grep -c` tells how many find a pack.

## Prowlarr / Sonarr / Radarr / Lidarr integration

XG can act as an **indexer** for Prowlarr (and Lidarr) and as a **download client** for Sonarr, Radarr, Lidarr and Prowlarr. Nothing has to be patched or installed next to XG:

```text
Sonarr/Radarr/Lidarr → Prowlarr → XG Newznab API → NZB file → XG SABnzbd API → XDCC download → Sonarr/Radarr/Lidarr import
```

To do that, XG offers two small compatibility APIs on its normal web port:

| Endpoint | Emulates | Used by |
| --- | --- | --- |
| `http://XG-HOST:5556/newznab/api` | a Newznab indexer | Prowlarr (Generic Newznab), Lidarr (Newznab) |
| `http://XG-HOST:5556/sabnzbd/api` | a SABnzbd download client | Sonarr, Radarr, Lidarr, Prowlarr |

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
| Categories | Movies (2000), TV (5000), Audio (3000) for Lidarr |
| Sync Profile | *Standard*, with RSS on: the feed has the newest packets and what the [showcases](#showcases) list. A profile without RSS leaves only the searches |

Prowlarr answers a grab from a Usenet indexer with a redirect to XG, so **Sonarr, Radarr and Lidarr must reach XG at the address in *URL***, not only Prowlarr: no `localhost` of another container.

The Prowlarr test asks XG for its newest packets, so **at least one bot must be online** with packets when you press *Test*.

Prowlarr then syncs XG to Sonarr (TV), Radarr (Movies) and Lidarr (Audio) like any other indexer.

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

By default every download lands directly in XG's download folder. In **Settings › Downloads › Category Folders** ([Downloads settings](#downloads-settings)), downloads grabbed by an *Arr go into a folder of their own below the download folder, by the category it sent (`tv` from Sonarr, `movies` from Radarr, as set in their download client): a row per category (`tv` → `tv`, `movies` → `Movies/XDCC`), and **Folder for Every Category** for a folder named after each category without a row (`dl/prowlarr/`). The environment variable `XG_CATEGORY_FOLDERS` still works and wins over the page, which then shows it read-only:

| Value | Effect |
| --- | --- |
| *(not set, or empty)* | the rows and the checkbox of Settings › Downloads |
| `0`, `false` | everything in the download folder |
| `all`, `1`, `true` | a folder for every category, e.g. `dl/tv/`, `dl/movies/`, `dl/prowlarr/` |
| `tv,movies` | folders only for the listed categories, named as the client sends them; others stay in the download folder |

Packets you start yourself in the XG web interface have no category and stay in the download folder, so other tools (like FileBot) can tell them apart from *Arr downloads. Category names are plain names (letters, digits, space, `.`, `_`, `-`); a wrong one in `XG_CATEGORY_FOLDERS` is left out, with an ERROR in the log. An existing Remote Path Mapping for the download folder also covers the subfolders.

### 6. Lidarr (music)

Lidarr searches XG as Sonarr does, through Prowlarr or with XG as its own indexer, and downloads with XG as its SABnzbd client.

- **Through Prowlarr**: an XG indexer added before XG had the Audio category is not synced to Lidarr, because Prowlarr only syncs an indexer that has one of the app's Sync Categories (3000 to 3060 for Lidarr). Prowlarr reads an indexer's capabilities when it is saved, and keeps them for up to 7 days until it restarts: **restart Prowlarr, then open the XG indexer and save it again**, and add Lidarr in **Settings → Apps**.
- **Directly**: in Lidarr **Settings → Indexers → + → Newznab**, URL `http://XG-HOST:5556/newznab`, API Path `/api`, your XG API key, Categories *Audio* (3000). Its test asks for the newest music, so at least one bot with a packet that is no video must be online. Lidarr keeps an indexer's capabilities for up to 7 days: if XG was added before, restart Lidarr.
- **Download client**: **Settings → Download Clients → + → SABnzbd** as in [step 3](#3-sonarr-and-radarr-add-xg-as-download-client), with the Category `music` (Lidarr's default, which always exists in XG), and the Remote Path Mapping of [step 4](#4-remote-path-mapping) if the paths differ.

Lidarr names the artist and the album (`t=music`), and every word of both must be in the packet's name; a self-titled album is asked once, and the year, label, genre or track Lidarr may add are left out, as release names write them in many ways. Without them its RSS sync gets the newest packets. Videos are never returned to Lidarr, nor songs to Sonarr or Radarr; an archive (`.zip`, `.rar`, `.7z`, `.tar`) may hold either, so it is returned to all of them. XG does not know which bot carries music: a [network definition](#network-definitions-and-search) whose bot group has the category `music` is asked by Lidarr's searches.

**A folder for each download.** Lidarr imports a folder, as SABnzbd's job folders give it. A finished file of the category `music` goes into a folder of its own, named after the release without its extension, in the category's folder or else in the download folder (`dl/Some.Band-Some.Album-2021-WEB-FLAC/Some.Band-Some.Album-2021-WEB-FLAC.zip`); a release grabbed again gets another one (`_(1)`). That folder is the job's storage that Lidarr reads, and a removal of the item with its data deletes the whole folder, never the download folder or a category's folder. `XG_JOB_FOLDER_CATEGORIES` sets which categories get these folders, read at the start:

| Value | Effect |
| --- | --- |
| *(not set)* | `music` |
| *(empty)*, `0`, `false` | none: every file in its category's folder, as for Sonarr and Radarr |
| `all`, `1`, `true` | every category, `tv` and `movies` too |
| `music,audiobooks` | the listed categories, separated by commas, semicolons or spaces (plain names, as in `XG_CATEGORY_FOLDERS`; a wrong one is left out, with an ERROR in the log) |

**Archives.** Albums on XDCC usually come as one `.zip` or `.rar`, and Lidarr imports only audio files: it does not unpack, and XG does not either. Use [Unpackerr](https://github.com/Unpackerr/unpackerr) with a `lidarr` section: its `url` and `api_key`, `protocols = "torrent,TorrentDownloadProtocol,usenet,UsenetDownloadProtocol"` (XG is a Usenet client to Lidarr, and Unpackerr only handles torrents by default; the torrent names stay, so Lidarr's torrent downloads are still unpacked), and `paths` covering the folder XG's music downloads go to, as Unpackerr's container sees it. Unpackerr unpacks in the job's folder and Lidarr imports the songs. Without it Lidarr rejects an archive.

**Quality.** Lidarr takes the quality from the release name: one without a codec (`FLAC`, `MP3`, `AAC`…), a bitrate (`320`, `V0`) or `WEB`, and not ending in an audio extension, is *Unknown*, which of Lidarr's default quality profiles only *Any* allows. Many XDCC album names are like that; use *Any*, or a profile of your own with *Unknown* in it.

### How it behaves

**Searching**

- Text queries are matched against packet file names the same way the XG search does. Dots, dashes and underscores count as word separators, and `-word` excludes a word.
- Sonarr episode searches become `S02E05`, `2x05` or `02x05`, whichever a packet uses. Season searches match every packet whose name contains a token starting with `S02`, `2x` or `02x`. Daily shows are matched by their date.
- XG does not know whether a packet is a movie or an episode. The category comes from the request: movie searches are returned as Movies, TV searches as TV, music searches as Audio, other searches in the requested categories or as Other (8000). The feed without a search term (RSS) has no such request, so there each release is what its name says ([Showcases](#showcases) has the rules): an episode for Sonarr, a film for Radarr, songs and archives for Lidarr, and all of them, the rest as Other, for a request without a category. It ends after 10,000 items. A video is never returned as Audio, nor a song as Movies or TV ([Lidarr](#6-lidarr-music)).
- The publish date is when the packet started to offer its file (when XG first saw it, or when the bot put a different file under that pack number). Bots announce their packets over and over, so the announcement time would make old packets look new. The feed without a search term (RSS) is sorted the same way.
- An item of a [showcase](#showcases) has the size 0 (unknown: the *Arrs skip their size checks) unless XG knows a packet of it, then it has that packet's name and size. Its date is when XG first heard of it, when it came back after it was hidden, or when its packet came, whichever is newest, not the date in the line: the *Arrs read the feed only up to the first date before their last sync. Its grab can take up to 45 seconds. Text searches never return one.
- Bots reuse pack numbers. If a packet offers a different file by the time it is grabbed, the grab is refused, so the wrong file is never downloaded. The answer is HTTP 404, as for a packet that is gone.
- On a network with a [network definition](#network-definitions-and-search), a search with a title first looks it up on xdcc.eu or asks one of its bots, so packs nobody announced are found too.

**Downloading**

- A grab enables the packet in XG, exactly like clicking it in the web interface.
- The *Arr queue shows the job as *queued* while XG waits for the bot, and as *downloading* with progress and speed during the transfer.
- When XG has moved the finished file into its download folder, the job moves to history as *completed*, including the file path (for Lidarr the [folder of the job](#6-lidarr-music)), and the *Arr imports it.
- Some bots only accept the file transfer on part of the ports they offer. If the transfer connection fails, XG cancels the bot's offer and asks again, up to 3 times, before giving up.
- If XG stops the download (transfer connection failed 3 times, bot offline, request denied, pack no longer valid, or disabled by you in XG), the job is marked *failed* with the reason and the last bot message. The *Arr can then search for another release or retry.
- While the downloads are paused for [Minimum Free Space](#minimum-free-space), the queue reports *paused* and the jobs wait; a job whose offer does not fit the free space is *paused* until it does.
- A bot that does not answer at all fails the job after 15 minutes, so the *Arr can try another release. Bots that answer, for example with a queue position, are waited for as long as it takes. `XG_COMPAT_SILENT_BOT_SECONDS` changes the limit.
- Removing a completed item from the *Arr history only forgets the job. The downloaded file is only deleted when the *Arr explicitly asks to remove the data, and only if it is still that job's file inside XG's download folder; a job's own folder with what is in it.
- Jobs are stored in `/config/.config/XG/arr-jobs.json` and survive restarts.

### Troubleshooting

| What you see | Cause and fix |
| --- | --- |
| Prowlarr/*Arr test: *Incorrect user credentials* or *API Key Incorrect* | The XG API key is still disabled. Enable it in XG (**Settings → API Keys**, click the key's card). |
| Prowlarr test fails or finds nothing | No bot with packets is online in XG right now. Connect to a server and channel first, or add `&offline=1` to *Additional Parameters*. |
| Sonarr or Radarr: *release not available*, and `Showcase: not found` in XG's log | No bot online has the pack of a release a [showcase](#showcases) listed. The *Arr takes another release; XG hides this one for a while. |
| Sonarr's or Radarr's own test of the indexer: no results in the configured categories | The feed has only episodes for Sonarr and only films for Radarr, and there is none right now. Test again once a bot with one is online or a [showcase](#showcases) listed one. |
| An XG result was sent to SABnzbd (or the other way round) | Set the indexer's *Download Client*, see [step 3](#3-sonarr-and-radarr-add-xg-as-download-client). |
| Download completes in XG but the *Arr never imports it, or reports that a path does not exist | The *Arr sees the download folder under a different path. Add a [Remote Path Mapping](#4-remote-path-mapping). On unRAID, check that the share is mounted into the *Arr container at all; shares under `/mnt/remotes` (Unassigned Devices) need access mode *RW/Slave* in every container that uses them. |
| Job failed: *The bot ... did not answer XG's requests for 15 minutes* | The bot is offline, overloaded or ignores XG. The *Arr can grab another release; change the limit with `XG_COMPAT_SILENT_BOT_SECONDS`. |
| Job failed: *The bot only offers passive DCC transfers* | Set up [Passive DCC](#passive-dcc). |
| Job failed: *The bot did not connect to XG's passive DCC port* | The ports are not reachable from the internet. Check the router forwarding and that the container publishes the same ports. An online port checker should report them as open while XG waits for a bot. |
| Job failed: *its public address is unknown* | XG could not look up its public address. Set the Public Address in Settings › Downloads (or `XG_PASSIVE_DCC_IP`). |
| Job failed: *XG could not open the file transfer from the bot* | The bot's DCC port refused the connection or sent nothing, even after XG asked again 3 times. Usually a problem on the bot's side; try another bot. |
| Job stays *queued* for a long time | The bot answered with a queue position. XG waits as long as the bot keeps it queued; the XG web interface shows the bot's last message. |
| A network takes minutes to connect | XG tries the addresses of the server's name in turn, giving each but the last 10 seconds: a name with an address that never answers costs 10 seconds, not the system's TCP timeout of about 2 minutes. While a connect is still pending, XG logs a WARN `Connect() still connecting to … after 60 s` once a minute, with what it waits for (the address it tries, or the TLS handshake); once connected after a minute or more, an INFO with the address it reached. |
| A downloaded file ends in `_(1)` | A file with that name already existed in the target folder. XG never overwrites finished files. |

The XG log (`docker logs xdccgetarr`, or System › Log Files) shows what happened to each grab: the request to the bot, its offer, and why a transfer failed.

### Known limitations

- Text search only; no IMDb/TVDB/TMDB id lookups and no anime absolute episode numbers.
- Packets a bot named in its answer to a search have no size until the transfer starts.
- A release of a [showcase](#showcases) has no size either, may have no pack at all, and its file can be named a little differently than the feed says.
- Removing a *downloading* item from the *Arr queue stops the XDCC transfer, and XG always deletes the partial file, even if the *Arr was asked to keep data.
- XG has no pause of its own or priorities: only [Minimum Free Space](#minimum-free-space) pauses the downloads, and the SABnzbd `pause` and `resume` modes are not supported. SABnzbd priorities are accepted but ignored.
- Bots that only offer passive (reverse) DCC need forwarded ports, see [Passive DCC](#passive-dcc).
- Categories only get separate folders when Settings › Downloads (or `XG_CATEGORY_FOLDERS`) gives them one (see above), and a download its own folder only in a category of `XG_JOB_FOLDER_CATEGORIES` (`music`, see [Lidarr](#6-lidarr-music)).
- Grabbing a packet that is already being downloaded for an *Arr returns the existing job instead of a second one.
- The reported SABnzbd version is a fixed compatibility value.
- API keys are passed in the URL, as Newznab and SABnzbd clients expect. Keep XG on your LAN (see below) and do not share these URLs.

## Web API v1 (for the new UI)

A JSON API below `/api/v1` for the web interface, next to the Newznab and SABnzbd APIs. Names are camelCase, dates ISO 8601 in UTC (`null` for a date that never happened, like the last contact of a bot never seen), enums camelCase strings (`waiting`, `packetCompleted`). An error is the HTTP status (400 for a wrong value, 401 not logged in, 403 without the CSRF header, 404 for an unknown guid) with `{"message": "..."}`. No answer ever holds a password.

**Login.** `POST /api/v1/login` with `{"username": "...", "password": "...", "rememberMe": true|false}` and the header `X-Requested-With` answers 204 and sets the cookie `xg.password`, `HttpOnly; SameSite=Strict` (`Secure` when the request came with `X-Forwarded-Proto: https`): a signed ticket, `2.<id>.<issued>.<expires>.<0|1>.<mac>`, the id random for each login, valid 7 days from its issue, with `Max-Age=604800` for Remember Me and else a cookie of the browser's session; the mac is an HMAC-SHA256, with the key of `xg.sessionkey`, of the username, the password's hash, the id and the times, so it is not in `xg.config` and ends with a change of either. A request with a ticket past half of its 7 days gets a new one, of the same id, kept as the old one was. The username is taken in any case, as in Sonarr. A wrong username or password answers 401 `{"message": "Incorrect Username or Password"}` after a second, without saying which, and is logged (`Auth-Failure ip ...`) without either; the 5th failure, and every login while the address is locked out, answers 401 `{"message": "Too many failed sign in attempts. Please try again in m:ss.", "lockoutUntil": <Unix ms>}` ([Login, lockout and reset](#login-lockout-and-reset)); without both fields, 400, not counted. The hub `messages` accepts the cookie too, and closes a connection whose ticket ended. `POST /api/v1/logout` clears it (204), also an outdated one, and ends its login: no copy of the cookie logs in any more, older or renewed; `GET /api/v1/auth` says `{"loggedIn": true|false, "authenticationMethod": "forms"|"basic"|"external", "loginRequired": true|false, "passwordIsDefault": true|false}`, `loginRequired` false when the [security settings](#security-settings) let the browser in without the login page (Basic, External, a local address); `passwordIsDefault`, only for a browser that is in, true while the web password is still the default (the interface then asks for one of your own first). Every route but `GET /auth` needs the header `X-Requested-With` with any value: the login, the logout and the reset too, without it 403 and not counted, so a form of another site can not post wrong passwords and lock the browser's address out. Every other route needs the cookie as well (or no login, by the security settings), reads too (the release search asks IRC bots and xdcc.eu, and `SameSite=Strict` counts other apps below the same domain as the same site): a page of another site can not send it, XG allows no CORS. A search term with a control character (a line break) answers 400. API keys do not log in here, they stay for Newznab and SABnzbd. A login lasts over a restart of XG; deleting `xg.sessionkey` ends every one. No page of XG may be framed: every response, of the interface and of every API, has `X-Frame-Options: DENY` and `Content-Security-Policy: frame-ancestors 'none'`, so a page on another host of the same site can not frame XG and trick a click.

| Route | Answer |
| --- | --- |
| `GET /system/status` | `{version, startTime, uptimeSeconds, runtime, appData, isNetCore, runtimeVersion, runtimeName, isDocker, isContainerized, databaseType, databaseVersion, migrationVersion, startupPath}`, as Sonarr's: `appData` is the folder of `xg.config`, `startupPath` that of XG's binaries; `isDocker` and `isContainerized` by Sonarr's rules (`isContainerized` also for Podman and `DOTNET_RUNNING_IN_CONTAINER`); `databaseType` `sqLite`, `databaseVersion` the SQLite's (`3.54.0`), `migrationVersion` the schema version of the store |
| `GET /health` | the problems XG knows of, as Sonarr's health checks: `[{source, type, message}]`, `type` `notice`, `warning` or `error` (as Sonarr's: a notice is information, and no connection of Settings › Connect is told of it), `source` the check: `PasswordResetTokenCheck` (`XG__AUTH__RESETTOKEN` set: a notice; shorter than 20 characters: a warning), `ServerCheck` (no server enabled, an enabled server not connected; an error when none is), `ChannelCheck` (an enabled channel that refused the join, with the reason), `ApiKeyCheck` (no API key enabled), `FolderCheck` (the temporary or download folder missing, or not answering within 2 seconds), `FreeSpaceCheck` (a warning while the downloads are paused, [Minimum Free Space](#minimum-free-space)). `[]` when all is well |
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
| `GET /networks` | the loaded [network definitions](#network-definitions-and-search): `{id, file, name, host, port, tls, channels, xdccEu, search, showcases, hasNickServPassword}`; `showcases` has the channel and the nick pattern of each; `hasNickServPassword` says whether the settings have one, the same for every network |
| `GET /notifications?page=&pageSize=&sortDirection=descending&level=all`, `DELETE /notifications` | a page, by time (newest first by default), of `{guid, type, level, time, objectName1, parentName1, objectName2, parentName2, reason}`, from the newest 1,000 events XG keeps; `reason` is why a failure happened, as logged (secrets masked as in the log files, without format characters, at most 2,000 characters), or null; `level` is `info`, `warning`, `error` or `debug` (a channel parted, listed only with `level=all`), and the `level` parameter `all`, `info`, `warning` or `error`. `DELETE` removes every event (204) |
| `GET /notification`, `GET /notification/schema` | the connections of Settings › Connect, and a template per provider: `[{id, name, implementation, implementationName, onGrab, onDownload, onFailure, onHealthIssue, onHealthRestored, includeHealthWarnings, fields: [{name, label, helpText, type, privacy, required, value, selectOptions}]}]`; a password comes as `********`, a Discord webhook URL as its host and `/********`, a URL's query as `?********` |
| `POST /notification`, `PUT /notification/{id}`, `DELETE /notification/{id}` | add, change, delete one ([Connect](#connect)), with `password`, the web password, always asked ([Security settings](#security-settings)): without it, or wrong, 401 `{message, passwordRequired: true}` after a second, and nothing changes (`DELETE` takes `{password}` as its body); a masked value sent back keeps the saved one, only while every URL keeps its scheme and host; `name` unique, at most 50. Logged, with the address it came from |
| `POST /notification/test` | sends a test message with the connection as sent: 200, or 400 `{message}` with why it failed. With `id` it takes the saved values of masked fields, and then needs `password` as a change does; without `id` no password |
| `GET /log/file` | the log files, newest first: `[{filename, lastWriteTime, size}]` ([Log files](#log-files)) |
| `GET /log/file/{filename}` | a log file as `text/plain`; 404 for a name that is not one of them |
| `DELETE /log/file` | deletes every log file; the open ones start again empty |
| `GET /system/task` | the scheduled tasks of System › Tasks ([Tasks](#tasks)), by name, as Sonarr's: `[{id, name, taskName, interval, lastExecution, lastStartTime, lastDuration, nextExecution, canRunNow, isRunning}]`; `interval` in minutes (`0.0833` for 5 seconds), `lastDuration` in seconds, `lastExecution` (its end), `lastStartTime` and `lastDuration` `null` before the first run since XG started; `canRunNow` false for a task that does not run on demand |
| `GET /system/task/{id}` | one of them; 404 for an unknown id |
| `GET /command` | the queue: the runs of the tasks, the latest 50, those going first, then newest first, as Sonarr's commands: `[{id, name, commandName, message, body, status, trigger, queued, started, ended, duration}]`; `name` the task's `taskName`, `commandName` its name, `status` `queued`, `started`, `completed` or `failed` (`message` `Completed` or the error), `trigger` `manual` or `scheduled`, `duration` in seconds. `GET /command/{id}` one of them |
| `POST /command` `{name}` | runs the task whose `taskName` is `name` now, in the background: answers its run at once (201). While the task runs it is not started again: the answer is the run going (200). 400 for a task that does not run on demand, 404 for an unknown one, 503 before its scheduler started |
| `GET /system/backup` | the backups, newest first: `[{id, name, path, type, size, time}]`; `type` `manual` or `scheduled`, `path` the zip below `/api/v1` ([Backups](#backups)) |
| `POST /system/backup` | Backup Now: answers the new backup when its zip is written (201) |
| `GET /system/backup/{id}/file` | the zip of a backup (`application/zip`), with the web password, percent-encoded, in the header `X-XG-Password` (never in the query, which proxies log): without it, or wrong, 401 `{message, passwordRequired: true}` after a second, and nothing is served |
| `DELETE /system/backup/{id}` | deletes a backup |
| `POST /system/backup/restore/{id}` | restores a backup of the list, the body `{password}` with the web password (401 with `passwordRequired` without it or with a wrong one): `{restartRequired: true}`, then XG stops for the container to start it again; 400 with the reason for a zip that is no XG backup |
| `POST /system/backup/restore/upload` | the same for a zip sent as the body (`Content-Type: application/zip`), at most 500 MB (413 above); the web password, percent-encoded, in the header `X-XG-Password` (never in the query, which proxies log), checked before the body is read |
| `GET /stats?from=&to=` | the samples of the Stats page, taken every 5 minutes while XG runs: `{from, to, intervalSeconds, firstSample, samples: [{time, bytesReceived, botsOnline, packets, networks: [{guid, name, connected}]}]}`, oldest first; `bytesReceived` is what came in since the sample before, `networks` the networks enabled at the time (a disabled one is missing). A gap longer than `intervalSeconds` is time XG was off; `firstSample` is the time of the oldest sample kept, in any range (`null` before the first): XG was not off before it, it did not sample yet. `from` and `to` are unix seconds or ISO 8601 (UTC unless it says otherwise); `to` defaults to now, `from` to a day before `to`; a range longer than 35 days, or `from` after `to`, answers 400 |
| `GET /config`, `PUT /config` | the settings without secrets: `{autoRegisterNickserv, fileHandlers, ircNick, ircPasswordSet, ircRegisterEmail, maxDownloadSpeedInKB, readyPath, tempPath, useWebserver, webserverPort, maxDownloads, bindAddress, urlBase, instanceName, applicationUrl, backupFolder, backupInterval, backupRetention, authenticationMethod, authenticationRequired, username, trustedNetworks, allowedHosts, certificateValidation, logLevel, logSizeLimit, shortDateFormat, longDateFormat, timeFormat, timeZone, showRelativeDates, theme, headerColor, enableColorImpairedMode, categoryFolders, allCategoryFolders, minimumFreeSpace, passiveDccPorts, passiveDccPortsFile, passiveDccAddress, passiveDccAddressUrl, passiveDccDetectedAddress, fromEnvironment, clientAddress, proxyAddress}`. `readyPath`, `tempPath` and `backupFolder` may not be XG's `ui` folder or below it, also by a symbolic link, nor hold a `..` part (400). A `PUT` takes the same object: a field left out keeps its value, `ircPassword` sets the IRC password and keeps it when empty. `fileHandlers` and `username` are ignored in a `PUT /config`, and the web password is no field of it: each has its own route below |
| … Host: `bindAddress`, `webserverPort`, `urlBase`, `instanceName` | saved at once, used from the next start. `bindAddress` is `*` (every interface), `localhost` or an IP address (XG listens on 127.0.0.1 only, with an error in the log, if this host does not have it); `urlBase` is empty or a path like `/xg` (letters, digits, `- . _ ~`; a slash is added in front and dropped at the end); `instanceName` 1 to 64 characters, the title of the interface |
| … `applicationUrl` | in effect at once: empty, or XG's external URL, an absolute `http` or `https` URL with a host, without a user name or password, at most 1024 characters (Sonarr takes any text); anything else is a 400 that names it |
| … Security: `authenticationMethod`, `authenticationRequired`, `certificateValidation`, `trustedNetworks`, `allowedHosts`, `confirm` | in effect from the next request ([Security settings](#security-settings)), `certificateValidation` from the next TLS connection. `authenticationMethod` `forms`, `basic` or `external`; `authenticationRequired` `enabled`, `disabledForLocalAddresses` or `disabledForLocalhost`; `certificateValidation` `enabled`, `disabledForLocalAddresses` or `disabled`; `trustedNetworks` a list of CIDR networks or addresses (`["172.18.0.0/16", "fd00::/8", "10.1.2.3"]`), saved with the host bits cleared, never every address (`0.0.0.0/0`, `::/0`); `allowedHosts` a list of at most 50 names, addresses, `*.example.com` or `*` (`["xg", "localhost", "::1"]`); a wrong entry is a 400 that names it. `fromEnvironment` (read only) lists the fields set by a variable ([From the environment](#from-the-environment)): a `PUT` that changes one is a 400 naming the variable, the same value sent back is no change. A change that would refuse the caller (its Host not in the new `allowedHosts`), switches to Basic or External, stops requiring the login for local addresses or the host itself (or trusts more proxies while it is off, or allows any host while it is: DNS rebinding) or makes the caller need a password it did not need, and a `certificateValidation` less strict than before, is a 400 `{message, confirmationRequired: true, changes: [...]}` that saves nothing, until it is sent again with `"confirm": true`. Logged, with the address it came from. `clientAddress` (read only) is the caller as XG decides for it, `proxyAddress` the proxy that named it in `X-Forwarded-For`, `null` without one |
| … Downloads: `readyPath`, `tempPath`, `minimumFreeSpace`, `categoryFolders`, `allCategoryFolders`, `passiveDccPorts`, `passiveDccPortsFile`, `passiveDccAddress`, `passiveDccAddressUrl` | Settings › Downloads ([Downloads settings](#downloads-settings)); the folders as before, the rest in effect at once. `minimumFreeSpace` in MB, a whole number of at least 100 (Sonarr's lowest), 100 by default ([Minimum Free Space](#minimum-free-space)). `categoryFolders` is the whole list, `[{category, folder}]`, at most 100: `category` a plain name (letters, digits, space, `.`, `_`, `-`, not starting with `.`), each once, `folder` relative to `readyPath` (of the same `PUT` when it has one), never absolute or with a `..`, a control or a format character, nor in XG's `ui` folder, also through a symbolic link: a 400 naming the folder. A symbolic link below `readyPath` that the owner made to elsewhere is followed. The `dir` of a category in SABnzbd's `get_config` is the folder its files go to. XG creates the folders. `allCategoryFolders` gives every other category a folder named after it. `passiveDccPorts` as `50000-50004` or `50000:61234` pairs, `passiveDccAddress` an IPv4 address of four dotted numbers (not `1234`, `192.168.1` or `0x7f.0.0.1`), `passiveDccAddressUrl` an `http` or `https` URL without a user name or password; empty is not set; a wrong one is a 400 naming the field. The ports file is not read here. `passiveDccDetectedAddress` (read only) is the address the last lookup found, `null` before one did. A field set by `XG_CATEGORY_FOLDERS` (`categoryFolders`, `allCategoryFolders`) or `XG_PASSIVE_DCC_*` is in `fromEnvironment`, and a change of it is a 400 naming the variable |
| … Logging: `logLevel`, `logSizeLimit` | in effect at once ([Log files](#log-files)). `logLevel` is `info`, `debug` or `trace`; `logSizeLimit` 1 to 10 (MB). With `XG__LOG__LEVEL` set, `fromEnvironment` has `logLevel` and a PUT of another level answers 400 |
| … UI: `shortDateFormat`, `longDateFormat`, `timeFormat`, `timeZone`, `showRelativeDates`, `theme`, `headerColor`, `enableColorImpairedMode` | Settings › UI, the same in every browser, in effect at once. Sonarr's choices, as written: `shortDateFormat` `MMM D YYYY` (default), `DD MMM YYYY`, `MM/D/YYYY`, `MM/DD/YYYY`, `DD/MM/YYYY` or `YYYY-MM-DD`; `longDateFormat` `dddd, MMMM D YYYY` (default) or `dddd, D MMMM YYYY`; `timeFormat` `HH:mm` (default) or `h(:mm)a`; `timeZone` `""` (default, the browser's) or one of Sonarr's IANA zones (`ui/src/Utilities/Date/timeZones.json`, e.g. `Europe/Rome`), where a zone outside them is a 400 naming it (Sonarr takes any string); `theme` `auto` (default, the system's), `light` or `dark`; `headerColor` `fullColor` (default) or `gradient`; `showRelativeDates` (true) and `enableColorImpairedMode` (false) are true or false. Anything else is a 400; a value of `xg.config` that is none of them is read as the default |
| `PUT /config/filehandlers` `{fileHandlers, password}` | replaces every file handler, answers the settings as `GET /config`. `password` is the web password, always asked ([Security settings](#security-settings)): without it, or wrong, 401 `{message, passwordRequired: true}` after a second, and nothing changes. A handler is `{regex, process}`, `process` `{command, arguments, next}` with the next command in `next` (`null` after the last), as `GET /config` sends them: on every finished file whose full path matches `regex` (case-insensitive, at most 2 seconds per match) XG runs `command` with `arguments`, where `%PATH%` is the file's full path, `%FOLDER%` its folder, `%FILE%` its name, `%FILENAME%` the name without extension and `%EXTENSION%` the extension, then the next command if this one exited with code 0 (its error output is only logged). XG splits the arguments at spaces and quotes: put each placeholder in double quotes, as in `x "%PATH%" "%FOLDER%/"` (a folder you chose may have spaces). Each handler needs a regex that compiles and at least one command, each command a `command` and `arguments`; at most 50 handlers of 20 commands, no control characters. The command runs as XG's user without a shell, and the file name comes from the bot: never hand `%FILE%` to `sh -c`. Logged, with the address it came from |
| `POST /reset-password/request` | without the login, with `X-Requested-With`: writes a reset token to the log (`Auth-ResetRequested ip ... token: ... valid for 15 minutes`) and answers `{tokenUnavailable: false}`, never the token; `{tokenUnavailable: true}` when the address asked less than a minute ago, a token is still active, or the login is not Forms |
| `POST /reset-password` `{token, username, password, passwordConfirmation}` | without the login, with `X-Requested-With`: with the token of the log or `XG__AUTH__RESETTOKEN`, sets the username and the password as `PUT /password` does, uses the token up and ends every login, this browser's too: 204, no cookie. 400 `{message, resetInvalid: true}` for an empty field, passwords that differ, a username or password XG refuses, or, with a valid token, another username than `XG__AUTH__USERNAME`'s (not counted, the token stays); 401 `{message, resetFailed: true}` after a second for a wrong or expired token, whatever the username, counted for the lockout (`lockoutUntil` too once locked) |
| `PUT /password` `{currentPassword, newPassword, username}` | changes the web password, the username or both at once, with the current password always (never to the default password, `xgisgreat`: 400), and answers 204 with the cookie of the new ones, so this browser stays logged in; every other browser and Basic client has to log in again. A `/signalr/messages` connection opened before the change, this browser's included, gets no more messages until it reconnects. A wrong `currentPassword` is a 400 after a second (not a 401: the browser is still logged in), is logged and counts for the lockout (while locked, 400 with `lockoutUntil`, nothing checked); `newPassword` must not be empty, and is needed without `username`; `username` (kept in lower case) must not be empty, nor hold a `:` or a control character, and is a 400 while `XG__AUTH__USERNAME` sets it, unless it is that one |
| `GET /release?term=&season=&ep=` | `[{guid, title, size, botName, channelName, serverName, packetId, age}]`, `age` in seconds, `null` if XG does not know |
| `POST /release` `{guid}` | downloads the packet, like `PUT /packets/{guid}` `{"enabled": true}` |

A page is `{page, pageSize, sortKey, sortDirection, totalRecords, records}`, `pageSize` at most 500.

`GET /release` is the Prowlarr search: it asks the bots of the networks with a live search, or xdcc.eu, with all their limits and caches, and waits up to a minute for them. Each search with a new title costs the same messages to the bots and requests to xdcc.eu as one from Prowlarr.

**Real time.** The ASP.NET Core SignalR hub at `/signalr/messages` (every request below `/signalr` needs the cookie, or no login by the security settings, else 401: negotiate, the WebSocket, every poll; a connection gets nothing once the security settings no longer let it in) calls `receiveMessage(message)` on every client, with `message = {name, body: {action, resource}}`: `name` is `server`, `channel`, `bot`, `file`, `search`, `apikey`, `notification` or `packet`, `action` `added`, `updated` or `deleted`, `resource` the object as the routes above answer it (only `{guid}` when deleted). An object is updated at most once a second, the last state always comes. Packets are only sent while they are downloaded, or when their download is asked for or cancelled; a new or removed packet updates its bot's `packetCount`.

## Connect

Settings › Connect, as in Sonarr: where XG tells what happened. A connection is a **Discord** channel (its webhook URL; Username, Avatar and Author as in Sonarr, except that the Avatar's help says it takes a link to an image) or a **Webhook** of your own (URL, POST or PUT, an optional user name and password sent as Basic), and the events it is sent for:

| Event | When |
| --- | --- |
| On Grab | XG asks a bot for a packet: from Sonarr, Radarr or the interface |
| On Download | a file is finished and in the download folder |
| On Failure | a download failed for good: the bot refused XG three times or sent wrong data, the file could not be moved, or a SABnzbd job failed. XG's own: Sonarr has none. A failure of the same packet within 10 minutes is sent once |
| On Health Issue | a problem of System › Status appears or changes (errors only, warnings too with Include Health Warnings) |
| On Health Restored | that problem is gone |

Test sends a test message with what the form holds, saved or not. Save, Delete and the Test of a saved connection ask for the web password every time ([Security settings](#security-settings)). A message is sent once, never retried, from its own thread (neither IRC nor a download waits), with a 10-second timeout and no redirects; a failure is a WARN in the log with the connection's name. Only `http` and `https` URLs are taken. The connections are kept in `xg.config` (`Connections`); a password, a Discord webhook's token (its path) and a URL's query are never answered whole by the API, and never written to the log files.

A Discord message is Sonarr's embed: the file in the title, the size, bot, network, channel and folder as fields, Sonarr's colours. With an Application URL (Settings › General › Host) its title links to XG, which Sonarr's Discord does not do: a Grab to Activity › Queue, a Download or Failure to Activity › History, a Health issue or its end to System › Status, a Test to the start page. A webhook gets Sonarr's JSON, with `eventType` (`Test`, `Grab`, `Download`, `Failure`, `Health`, `HealthRestored`), `instanceName` and, but on Health and HealthRestored, `applicationUrl` (empty without one; a Failure has it too):

```json
{
  "eventType": "Download",
  "instanceName": "XDCCGetarr",
  "applicationUrl": "https://xg.example.com/xg",
  "release": { "name": "Some.Show.S01E01.720p.mkv", "size": 734003200, "bot": "[XDCC]Bot", "channel": "#channel", "network": "irc.example.net" },
  "file": { "name": "Some.Show.S01E01.720p.mkv", "path": "/downloads/tv/Some.Show.S01E01.720p.mkv", "size": 734003200 }
}
```

A Grab or Failure has `release` (a Failure also `message`, why); Health and HealthRestored have `level` (`warning` or `error`), `message` and `type` (the check, e.g. `FolderCheck`).

## Log files

As in Sonarr, XG writes its log to files in `logs/` beside `xg.config` (`/config/.config/XG/logs/` in the image), besides the console or whatever a `log4net.xml` in the config folder sets up:

| File | Written |
|---|---|
| `xg.txt` | always, from Info on |
| `xg.debug.txt` | at the log level Debug or Trace |
| `xg.trace.txt` | at the log level Trace |

Each rolls at the Log Size Limit, 1 MB unless changed (1 to 10) into at most 50 numbered archives (`LogRotate`): `xg.1.txt` is the newest. System › Log Files lists them, newest first; a name opens the file in a new tab, Download saves it, Clear deletes them all. Only files named like `xg.txt` in that folder are served, and only after the login.

The log level is Settings › General › Logging › Log Level (Info, Debug or Trace; `LogLevel` in `xg.config`), in effect at once, as is Log Size Limit (advanced). The environment variable `XG__LOG__LEVEL` takes precedence: the field is read-only then, and a wrong value of it is logged as an ERROR and the setting stays. Without either, the level of `log4net.xml` stays, or Info without one. Debug and Trace never make the console or the other appenders of `log4net.xml` show more than before, and never below Info, as in Sonarr. XG has no Trace messages of its own yet: Trace writes what Debug does.

The log files never hold the NickServ password or an API key: they are replaced by `[redacted]` wherever they appear, as are the values of `apikey=`, `password=` and `token=` parameters. The console gets the same IRC lines with the credentials left out.

## Tasks

As in Sonarr, System › Tasks lists XG's recurring jobs with their interval, last execution, last duration and next execution, and a button that runs one now; the Queue below it lists the runs, the latest 50, newest first (those going first), with how each started (by hand or on schedule), its status and its times. The times are those of this run of XG: a task that has not run since XG started shows `-`.

| Task | Interval | Run now |
|---|---|---|
| Backup | the Backup Interval (7 days); XG checks a minute after the start, then every hour, whether the next scheduled backup is due, and only a check that makes one counts as a run | yes: a manual backup, as Sonarr's (the scheduled ones stay on their schedule) |
| Check Silent Bots | a quarter of the silent-bot timeout of the SABnzbd API, between 5 seconds and a minute (a minute by default) | yes |
| Process IRC Queues | 5 seconds: the joins, bot requests, XDCC lists and searches waiting to be sent | no: it keeps to its own timers |
| Remove Offline Bots | 20 minutes: the bots offline longer than allowed, and the packets a bot offers in several channels | yes |
| Stats Sample | 5 minutes: a sample of the Stats page | no: each sample stands for 5 minutes |
| Update Search Index | a minute: the search index written, and the result counts of the saved searches | yes |

A run now answers at once and runs in the background; the button spins until it ends, and its next execution is an interval later. A task never runs twice at once: run again while it runs, it is not started a second time, and a scheduled run that comes while it runs is skipped. The scheduled runs of a task that runs more often than every 5 minutes are not in the Queue, which would otherwise hold little else (its runs now always are; a scheduled run going when one is asked for is shown there from then on); a scheduled backup check that finds nothing due is no run and takes no place in it. The connection watchdogs of each IRC connection and the reconnects after a disconnect are no tasks.

## Security settings

Settings › General › Security and Host, as in Sonarr; in `xg.config` the settings of the same names. Security changes take effect at once (Trusted Networks too, which Sonarr reads at start), Host changes at the next start.

**A new XG asks for a password of your own first, as Sonarr.** While the web password is still `xgisgreat`, the one every XG starts with, the interface shows Sonarr's Authentication Required window over every page, also where the login is skipped for local addresses: Authentication Required, Username (`xdccgetarr`, to keep or change), Password and Password Confirmation, and Allowed Hosts. It can not be closed; once saved (the new password can not be the default) it never shows again. An XG whose password was changed never sees it.

**One deliberate difference from Sonarr: the file handlers ask for the web password every time.** A file handler runs a command line with arguments after every download, so adding, changing or deleting one needs XG's web password in the request, also from a browser that is logged in and from a client the login is skipped for (a local address, External). A missing or wrong password answers 401 with `passwordRequired` after a second's delay, and one WARN in the log, without the password. Sonarr's Custom Script takes only a path, without arguments; Disabled for Local Addresses would otherwise let any local client (another container on the same network) make XG run commands.

**A second one: so do the connections of Settings › Connect.** Adding, changing or deleting a connection, and testing a saved one (with its saved webhook URL and password), needs the web password the same way, with the same 401, delay and WARN. A connection sends XG's events, file names and paths with them, to any URL: without the password a local client the login is skipped for could send them to a server of its own, or test a saved one against it. Sonarr asks nothing more than the login. Testing a new connection, with only what you typed, needs no password.

**A third one: so does downloading a backup.** A backup holds the API keys and `xg.config` with the IRC password in plain text and the hash of the web password ([Backups](#backups)), so its zip is served only with the web password in the header `X-XG-Password`, the same way, with the same 401, delay and WARN; System › Backup asks for it when you click a backup's name. Without it a local client the login is skipped for could take the API keys and try to guess the web password from its hash, offline, and with it reach the file handlers, Connect and restore. Sonarr serves a backup to whoever is let in.

**A fourth one: changing the username or the password asks for the current password.** Settings › General › Security shows the Username, as Sonarr, with a button that changes it, and Change Password for the password, each in a window of its own that asks for the current password and saves at once, not with the page's Save Changes: a browser left logged in, or a local client the login is skipped for, can not take XG over. Sonarr saves both with the page, without the current password.

**And the login, lockout and reset differ from Sonarr's only in this** ([Login, lockout and reset](#login-lockout-and-reset)): the page talks to XG's JSON API (`POST /api/v1/login`, `/reset-password/request`, `/reset-password`, with `X-Requested-With`) instead of posting forms and following redirects, with Sonarr's URL flags for its panels; a reset writes the username and the hash to `xg.config`, as Change Password does, and every change or reset logs out every other login (XG keeps no sessions); the cookie keeps XG's name `xg.password` and `SameSite=Strict`, signed with `xg.sessionkey` instead of ASP.NET's data protection keys; the lockout counts every check of the web password, not the login only, and an address has one check at a time; every failure, a lockout too, answers after XG's second; the login needs `X-Requested-With`, and a second check of an address while one of it runs (a double submit) is refused at once without counting; a logout ends its login for every copy of the cookie too, renewed or not; the log lines name no username for a failure or a lockout; a reset with another username than `XG__AUTH__USERNAME`'s is refused and keeps the token; a login without a username or password is a 400, not a failure; Basic stays, without Remember Me or the reset.

**The username and the password are kept as in Sonarr.** The username in Unicode NFC and lower case, taken in any case, without a space at either end or an invisible format character; the password as PBKDF2 with HMAC-SHA512, 220,000 iterations, a random 16-byte salt and a 32-byte hash, salt and hash in base64, in `xg.config` (`Username`, `Password`, `PasswordSalt`, `PasswordIterations`; Sonarr keeps them in its database). XG never writes the password itself again: a `Password` in plain text (an XG before this, an old backup restored) is hashed at the next start and `xg.config` rewritten without it, also with the web server off. Each check of a password compares the hash in a time that does not depend on where it differs, and a wrong username costs as long as a wrong password. At most two passwords are hashed at once, for the login, Basic and every route that asks the password again: a check that waits more than 5 seconds for its turn fails as a wrong password (401 after the delay), so a flood of guesses can not take every core. One address has one check at a time: a second one at once is refused as a wrong password. Such a flood can still hold up the logins and password checks of others while it lasts, though not the rest of XG (downloads, the APIs of the *Arr applications, a browser already logged in); the lockout below limits it to 5 guesses an address every 5 minutes. Sonarr has no such limit. A username can not hold a `:`, which ends it in Basic. An install from before the username keeps its password and gets the username `xdccgetarr`.

**A lost password**: reset it on the login page (Forgot your password?, below), or stop XG, empty `Password` in `xg.config` (`<value />`) and start it again. XG then writes the hash of the default password `xgisgreat` there (the username stays; `Password` is never left empty), and asks for one of your own at once, as a new XG does. A password in plain text there, with `PasswordSalt` emptied, works too: XG hashes it at the start. A `Password` that is no hash of XG, with a `PasswordSalt`, or `PasswordIterations` outside 10,000 to 10,000,000, lets nobody in, and XG logs an ERROR at start saying to empty it. A hash of other iterations than 220,000 is hashed again at the next login, as in Sonarr.

### Login, lockout and reset

As Sonarr's, on the login page (Forms):

- **Remember Me**, checked by default: the browser keeps the login 7 days; without it, until it closes. Either way a login's ticket expires 7 days after it was issued; a use after half of its life renews it, for 7 days from then, so a browser used at least every 3½ days stays in. It lasts over a restart of XG: the cookies are signed with the key of `xg.sessionkey` beside `xg.config` (32 random bytes, readable by XG's user only, made at the first start, in no backup). Deleting it logs everybody out. A change of the username or the password, or a reset, ends every login but the one that made the change (a reset ends that one too): XG has no table of sessions to keep. A logout ends its own login: a copy of the cookie, an older one or one renewed by whoever holds it, logs in no more. XG remembers the ids of the logouts in memory for 7 days, at most 10,000, so after a restart of XG a copy works again until its 7 days are over. A connection of the messages hub whose ticket ended is closed within a minute, and the page connects again or asks for the login.
- **Lockout**: 5 failures of an address, each within 5 minutes of the one before, lock it out for 5 minutes, also for the right password, and XG then checks nothing; a success clears the address. The page counts the time down ("Too many failed sign in attempts. Please try again in 4:59.") and enables Login again at its end. The address is the client the trusted proxies name, as for the login itself; in memory, so a restart ends every lockout. Behind a reverse proxy that is not in the Trusted Networks every client has the proxy's address, so all of them share one lockout and a stranger's guesses lock you out too: add the proxy there. XG counts every check of the web password: the login, Basic (401 with its window again), the routes that ask the password again (`X-XG-Password`: restore, backup download; the file handlers; Connect), the current password of `PUT /password`, and a reset token. The log says `Auth-Failure ip ...` and `Auth-Lockout ip ...`, without the username (Sonarr's has it: it is often a password typed in the wrong field), `Auth-Success` at debug level and `Auth-Logout`.
- **Reset of a lost password**: Forgot your password? asks XG to write a single-use token to its log (System › Log Files, or the container's output): the `Auth-ResetRequested` line, valid 15 minutes, one at a time, one request a minute per address; never shown on the page. The token, a username (with `XG__AUTH__USERNAME` set, that one) and a new password twice set both, as Change Password does; a wrong token counts for the lockout. XG then logs everybody out, you sign in with the new password. Without access to the log, set `XG__AUTH__RESETTOKEN` to a token of your own (at least 20 characters, never logged) and restart: it works once until the next start, and System › Status shows a notice while it is set; one that is too short is ignored, with a warning. The page is also at `/login?resetPassword=true` when no login is needed. Only for Forms: with Basic the browser's window asks, with External the proxy does.

<a id="going-back-before-the-hash"></a>**Going back to an XG before the hash** (3.5 and older): stop XG, put your web password back into `Password` in plain text and empty `PasswordSalt`, then start the older image. It would take the hash for the password itself, and an empty `Password` for an empty password, which logs anyone in. This XG hashes it again when you come back.

| Setting | Default | What it does |
| --- | --- | --- |
| Authentication (`AuthenticationMethod`) | Forms | **Forms**: the login page and its cookie; the only choice the page offers, as in Sonarr. Set in `xg.config` or the environment only, and then shown: **Basic**, the browser asks for the username and the web password in its own window (XG answers 401 with `WWW-Authenticate: Basic realm="XDCCGetarr"` until it gets them; a wrong one is logged and answered after a second), without a logout. Sonarr no longer offers Basic; XG keeps it. A browser sends the header with every request, too often for 220,000 iterations each: XG remembers a header it verified (by an HMAC with a random key of that start, never the password) until the username or the password changes; **External**, XG asks for no password at all, for a reverse proxy in front of it that does the login (Authelia, Authentik, basic auth of the proxy): only with XG reachable through that proxy only |
| Username (`Username`) | `xdccgetarr` | the username of the login page and of Basic, in any case; changed with the current password (above), or set by `XG__AUTH__USERNAME` |
| Authentication Required (`AuthenticationRequired`) | Enabled | **Disabled for Local Addresses**: a browser of a local address needs no login and no cookie: `127.0.0.0/8`, `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `169.254.0.0/16`, IPv6 loopback, link-local, unique-local (`fc00::/7`) and site-local; `100.64.0.0/10` too with Trust CGNAT IP Addresses. **Disabled for Localhost**: the host itself only. As in Sonarr, only for a client XG knows for sure (below) |
| Trust CGNAT IP Addresses (`TrustCgnatIpAddresses`) | False | counts `100.64.0.0/10` (Tailscale, carrier-grade NAT) as local addresses. In `xg.config` or the environment only, as in Sonarr |
| Certificate Validation (`CertificateValidation`) | Enabled | how strict the certificates of every TLS connection of XG are checked: xdcc.eu, IRC on TLS (port 6697, `ircs://`), the IP lookup of passive DCC and the webhooks of Settings › Connect. **Enabled**: each must be valid. **Disabled for Local Addresses**: not checked for a server on local addresses only (those of Authentication Required, not `100.64.0.0/10`): IRC checks the address it connected to, the others the address in the URL or every address its name resolves to; a name that does not resolve counts as not local. **Disabled**: none is checked. As in Sonarr, `localhost` and `127.0.0.1` (those two names, not other loopback addresses) are never checked. For new connections: an IRC server already connected keeps its handshake until it reconnects, a webhook connection is renewed within a minute. Only the weaker modes let XG reach an IRC server with a self-signed certificate. A refused certificate is logged as an ERROR, once an hour for each host and error, a certificate taken because of the setting at INFO, once a run; a setting other than Enabled is logged as a WARN at start, and a wrong value of `xg.config` as an ERROR, read as Enabled. Not from the environment, as in Sonarr |
| Trusted Networks (`TrustedNetworks`) | empty | the networks of your reverse proxies, whose `X-Forwarded-For` XG believes (below); not a list of who skips the login |
| Bind Address (`BindAddress`) | `*` | the interface XG listens on: `*`, `localhost` or an address of the host |
| Port Number (`WebserverPort`) | 5556 | the port of the interface and of every API |
| URL Base (`UrlBase`) | empty | serve everything below a path, like `/xg`, for a reverse proxy at `https://home.example/xg/` (forward the path unchanged); `/` then redirects to it. Prowlarr, Sonarr and Radarr need the URL base in their settings of XG |
| Instance Name (`InstanceName`) | XDCCGetarr | the title of the browser tab and the header |
| Application URL (`ApplicationUrl`) | empty | an advanced setting, as in Sonarr: XG's external URL with `http(s)://`, the port and the URL base, like `https://xg.example.com/xg`; Connect sends it as `applicationUrl` and a Discord message links to it. In effect at once |
| Allowed Hosts (`AllowedHosts`) | empty: any host | the names and addresses XG answers under, as in Sonarr (ASP.NET's host filtering); a request whose Host header (without the port, any case, a trailing dot ignored) is not one of them gets 400 on every route. Names with or without dots (`xg`, `localhost`, `xg.example.com`), IP addresses (`192.168.1.10`, `::1` or `[::1]`), `*.example.com` for every name below `example.com` (not itself) and `*` for any, at most 50; no port or scheme. A request without a Host header (HTTP/1.0) is answered. In effect at once, as the security settings. A refused host is logged once a minute for each caller |

Networks are CIDR (`172.18.0.0/16`, `fd00::/8`) or single addresses, IPv4 and IPv6; an IPv4 client on a dual-stack socket (`::ffff:192.168.1.5`) counts as its IPv4 address.

**Who is the client**, as ASP.NET's forwarded headers find it in Sonarr. XG starts from the address of the TCP connection; while that address is a known proxy (the host itself, `127.0.0.0/8` and `::1`, or one of the Trusted Networks), it takes the right-most entry left of `X-Forwarded-For` (all of its headers, in order) as the address before it. The client is known when every entry was taken, or there was no header. A request that still carries entries nobody vouched for (a direct client that sends the header itself, a proxy that is not in the Trusted Networks, an entry that is no address) always needs the login, local address or not.

**Behind a reverse proxy**, add its network to Trusted Networks, or every request it passes on needs the login (it carries `X-Forwarded-For`). Let it pass the browser's own Host header on (nginx: `proxy_set_header Host $host;`) for Allowed Hosts. A proxy that hides the client (no `X-Forwarded-For`, Docker's userland proxy with clients from the bridge gateway `172.17.0.1`) makes every client look local: look at the address the Security page shows for a browser of another machine before you disable the login.

**Set Allowed Hosts** when the login is disabled for local addresses, as Sonarr's health check asks (XG's `/health` warns too): without them a web page can point a name of its own at XG (DNS rebinding), and your browser on the LAN would let it in without a password. They must list every caller's Host, not only the browser's: Sonarr or Prowlarr calling `http://xg:5556` from another container send `xg`, a healthcheck calling `http://localhost:5556` sends `localhost`, a browser at `http://xg.example.com:5556` sends `xg.example.com`. Not a wildcard DNS service (`nip.io`, `sslip.io`): anyone can make a name there point anywhere.

**Always.** The Newznab and SABnzbd APIs need their API key from every network and in every mode: no login and no local address replaces it, and Basic does not ask them for a password. The web API keeps its `X-Requested-With` header in every mode, also without a login, so a page of another site can not make a browser change XG. Every answer, a 400 or 401 too, has the frame headers.

**Lock-out.** The page shows the address XG sees the browser as, and a change that would refuse it (Allowed Hosts without the Host of the page), switches to Basic or External, or lets more in without a password is saved only after a confirmation that lists what will change. If you lock yourself out anyway (Allowed Hosts without your name, a lost password, above, a proxy gone with External), stop XG, edit `/config/.config/XG/xg.config` and start it again, e.g. empty the allowed hosts and go back to the login page:

```xml
<setting name="AllowedHosts" serializeAs="String">
    <value />
</setting>
<setting name="AuthenticationMethod" serializeAs="String">
    <value>Forms</value>
</setting>
```

A value XG does not know is logged at start and never opens more: an unknown authentication is Forms, an unknown requirement Enabled, a network or host that is none is left out, and allowed hosts that are all wrong let in this host only (`localhost`, `127.0.0.1`, `::1`). A wrong bind address listens on 127.0.0.1 only, a wrong URL base serves at `/`.

**From XG 4.0.** Its settings become Sonarr's once, at the first start, and are saved: Disabled for Trusted Networks becomes Disabled for Local Addresses when `xg.config` has Allowed Hosts (not empty, not `*`), and Enabled without them, with a WARN: the old bypass also asked for an address or a local name as the Host, which stopped DNS rebinding, and without Allowed Hosts nothing would. Set Allowed Hosts, then choose Disabled for Local Addresses. Allowed Networks and Trusted Host Names go, as Sonarr has neither; the old Trusted Networks go too, as they meant who skips the login, not the reverse proxies. Each value dropped is logged at INFO. Behind a reverse proxy, add its network to Trusted Networks afterwards.

### From the environment

As Sonarr's `SONARR__AUTH__*` and `SONARR__SERVER__*`, these variables set a setting instead of `xg.config` (the Docker Compose `environment:`):

| Variable | Setting | Values |
| --- | --- | --- |
| `XG__AUTH__METHOD` | Authentication | `Forms`, `Basic` or `External`, any case |
| `XG__AUTH__REQUIRED` | Authentication Required | `Enabled`, `DisabledForLocalAddresses` or `DisabledForLocalhost`, any case |
| `XG__AUTH__TRUSTCGNATIPADDRESSES` | Trust CGNAT IP Addresses | `true` or `false` |
| `XG__AUTH__RESETTOKEN` | — | a token of your own for a [reset of the web password](#login-lockout-and-reset), at least 20 characters (shorter: ignored, with a warning in System › Status); works once until the next start, never logged; remove it once used |
| `XG__AUTH__USERNAME` | Username | not empty, without `:`; kept in lower case. Sonarr has no such variable (its username is in its database) |
| `XG__SERVER__TRUSTEDNETWORKS` | Trusted Networks | networks separated by commas; empty: none |
| `XG__SERVER__ALLOWEDHOSTS` | Allowed Hosts | hosts separated by commas; `*`: any host (an empty value is refused) |
| `XG__LOG__LEVEL` | Log Level | `info`, `debug` or `trace` ([Log files](#log-files)) |

They are read at start and take precedence over `xg.config`, which keeps its own values: they are never written to it, so removing a variable brings the file's value back. A variable that is not set changes nothing. An empty Trusted Networks value means none; Allowed Hosts need `*` to allow any host, and an empty value there, or for the method, the requirement, Trust CGNAT IP Addresses and the username, is wrong (a variable such as `${HOSTS}` left undefined in a compose file never opens the server). A name with the wrong case, such as `xg__auth__required`, is not read: XG logs a WARN naming it. The values are checked as the page checks them; a wrong one is logged as an ERROR naming the variable and what is wrong, and the whole variable is ignored, a list too when only one entry is wrong: the setting keeps `xg.config`'s value, a typo never opens more. XG logs one INFO line at start with the settings it took from the environment. The page shows them read-only ("Set by XG__AUTH__REQUIRED in the environment"), and a PUT of `/api/v1/config` that changes one is refused with 400 (GET lists them in `fromEnvironment`), as is a `PUT /api/v1/password` with another username. No variable sets the web password, as in Sonarr.

```yaml
    environment:
      XG__AUTH__REQUIRED: DisabledForLocalAddresses
      XG__AUTH__TRUSTCGNATIPADDRESSES: "true"
      XG__SERVER__ALLOWEDHOSTS: xg,xg.example.com,localhost
      XG__SERVER__TRUSTEDNETWORKS: 172.18.0.0/16
```

## Security warning

XG is an old application. Since 4.0 its web stack is ASP.NET Core (Kestrel, SignalR) on .NET 10, but its login is a single username and password and the Newznab and SABnzbd APIs only an API key.

**Do not expose the XG web interface directly to the public Internet.**

For normal use, keep it accessible only on a trusted LAN. If remote access is required, place it behind an appropriately secured reverse proxy with authentication and TLS.

## Release naming

Application version:

```text
4.0.0.0
```

Image tags are `<version>-<commit>`, for example `4.0.0.0-45e1fe3`; `latest` follows `main` (named `mono-2026` until 2026-12-22). The last upstream release, `v3.3.3.2-mono2026`, is where this fork started.

## File handlers

XG can run commands on every finished file (Settings › General › File Handlers). A handler has a regex, matched against the file's full path (ignoring case), and a chain of commands, each with its arguments. The next command runs only if the one before exited with code 0; what a command writes to its error output is logged, but does not stop the chain. So a handler that extracts an archive and then deletes it never deletes an archive it could not extract.

The arguments can use these placeholders:

* __%PATH%__ = full path of the file, like __/the/full/path/to/file_complete.rar__
* __%FOLDER%__ = full path of the folder of the file, like __/the/full/path/to__
* __%FILE%__ = the complete file name, like __file_complete.rar__
* __%FILENAME%__ = just the file name, like __file_complete__
* __%EXTENSION%__ = just the file extension, like __rar__

XG splits the arguments at spaces and quotes, so put each placeholder in double quotes, like __x "%PATH%" "%FOLDER%/"__: a folder you chose may have spaces. The handlers are stored in `xg.config`.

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
