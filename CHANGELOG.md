# Changelog

What changed for users. How to upgrade is in [docs/upgrading.md](docs/upgrading.md).

## 4.0.0.0 (in progress)

**New**
- A new web page, for computers and phones, with the look of Sonarr.
- Music with Lidarr.
- Showcases: a network's list of new releases in the RSS feed of the *arr apps.
- Search on xdcc.eu, or by asking the bots, for networks that announce nothing.
- Settings for downloads: category folders, minimum free space and passive DCC.
- Discord messages and webhooks.
- Backups, by hand and every week, with restore.
- A history of every finished and failed download, by hand or by an app, with its bot, duration and reason.
- Downloads of the *arr apps go to a free bot with the same file when theirs is busy or slow.
- Pages for tasks, events, log files and statistics.
- Settings for dates, time zone, theme and colours.
- Username, Remember Me, lockout after wrong passwords, and reset of a lost password.
- Settings for reverse proxies: trusted networks, allowed hosts, URL base.
- Certificate validation for IRC, xdcc.eu and webhooks.

**Changed**
- The password is stored as a hash only.
- Each release in the RSS feed is labelled by its name: only episodes for Sonarr, only films for Radarr.
- A file handler stops at the first command that fails.
- `docker-compose.yml` uses the ready-made image, and mounts the downloads at `/downloads`.
- The container's log (`docker logs`) shows what XG does, not only fatal errors. An empty or broken `log4net.xml` no longer silences it.
- Shorter README, with the details in `docs/`.

**Fixed**
- The instructions for a first start failed on an empty folder.
- A network with an address that doesn't answer connects within seconds instead of minutes.
- The columns of the queue and of a channel's bots no longer jump while the speed changes.
- A file grabbed from two bots no longer fails the second grab, which made the *arr app block the release. The second bot is asked only if the first one fails.
- Removing a running download, or stopping XG during one, no longer logs a FATAL error with a stack trace.

**Removed**
- The old web page and its API.
- The Elasticsearch, Jabber and Import plugins, and the Windows installer.

## 3.5.0.0

- No longer reads the data of XG 3.3: go through 3.4 first.

## 3.4.0.0

- Keeps its data in SQLite, and imports that of XG 3.3 once.

## 3.3.3.x (xdcc-grabscher, by CaptainEpix)

- Works with Prowlarr, Sonarr and Radarr.
- Passive DCC.
- A folder for each category.
- Downloads resume, also from another bot, and never overwrite a finished file.
- IRC with TLS, and a working NickServ login.
- Much less memory with large packet lists.
- A Docker image.

## 3.3.0.0 and earlier

XG (XDCC Grabscher), by Lars Formella.
