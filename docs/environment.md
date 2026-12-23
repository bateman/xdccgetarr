# Environment variables

XG reads them at the start. You need none of them: almost all have a setting in the web page.

A variable wins over the setting, and the page then shows the field as read-only. A wrong value is ignored, and the log says so. Write the names exactly as here, in capitals.

| Variable | Example | Meaning |
| --- | --- | --- |
| `TZ` | `America/New_York` | the time zone of the log and of dates in channels |
| **Downloads** | | |
| `XG_CATEGORY_FOLDERS` | `tv,movies` | categories with a folder of their own; `all` for each one, `false` for none |
| `XG_JOB_FOLDER_CATEGORIES` | `music` | categories where each download gets its own folder; `all`, or empty for none. Default `music` |
| `XG_COMPAT_SILENT_BOT_SECONDS` | `900` | a bot silent this long fails the job; after a third of it XG tries a free bot with the same file |
| `XG_SHOWCASE_DAYS` | `7` | how long a [showcase](showcases.md) release stays in the feed, 1 to 90 |
| **[Passive DCC](passive-dcc.md)** | | |
| `XG_PASSIVE_DCC_PORTS`, `XG_PASSIVE_DCC_IP`, `XG_PASSIVE_DCC_PORTS_FILE`, `XG_PASSIVE_DCC_IP_URL` | | see [Passive DCC](passive-dcc.md#set-it-up) |
| **[Security](security.md)** | | |
| `XG__AUTH__METHOD` | `Forms` | `Forms`, `Basic` or `External` |
| `XG__AUTH__REQUIRED` | `DisabledForLocalAddresses` | `Enabled`, `DisabledForLocalAddresses` or `DisabledForLocalhost` |
| `XG__AUTH__USERNAME` | `me` | the username; a password reset must use the same one |
| `XG__AUTH__TRUSTCGNATIPADDRESSES` | `true` | `100.64.0.0/10` (Tailscale) counts as local |
| `XG__AUTH__RESETTOKEN` | 20 characters or more | for a [lost password](security.md#you-lost-the-password); remove it afterwards |
| `XG__SERVER__ALLOWEDHOSTS` | `xg,localhost` | Allowed Hosts; `*` for any |
| `XG__SERVER__TRUSTEDNETWORKS` | `172.18.0.0/16` | Trusted Networks |
| **Log** | | |
| `XG__LOG__LEVEL` | `debug` | `info`, `debug` or `trace` |
| `XG_CHANNEL_TEXT` | `1` | log what the bots post in the channels, to write a [showcase](showcases.md) |

There is no variable for the password.

## Files in the data folder

`/config/.config/XG/` in the container:

| File | What it is |
| --- | --- |
| `xg.config` | the settings |
| `xgobjects.sqlite` | networks, channels, bots, packets, API keys, statistics, the history of downloads |
| `networks/` | your [network files](networks.md) |
| `arr-jobs.json` | the jobs of the *arr apps |
| `showcase.json` | the releases of the [showcases](showcases.md) |
| `xg.sessionkey` | signs the logins; delete it to log everybody out |
| `xg.lock` | stops a second XG on the same folder |
| `log4net.xml` | your own log setup, if you add one. It replaces the container's log, and doesn't hide passwords and keys. An empty one is ignored |
| `Backups/`, `logs/` | [backups](backups.md), [log files](system.md#log-files) |
| `dl/`, `tmp/` | downloads, if you didn't change the folders |

## Health check and memory

- For a health check: `curl -fsS "http://localhost:5556/sabnzbd/api?mode=version"`.
- 384 MB of memory is enough for 100,000 packets.
