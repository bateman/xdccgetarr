# Notifications, logs and tasks

## Notifications

In **Settings › Connect**, XG can write to a **Discord** channel or call a **webhook**.

| Event | When |
| --- | --- |
| On Grab | XG asks a bot for a packet |
| On Download | a file is finished |
| On Failure | a download failed for good |
| On Health Issue | System › Status has a new error. Tick *Include Health Warnings* for warnings too, such as a full disk |
| On Health Restored | the problem is gone |

- XG sends each message once, and doesn't try again.
- With **Application URL** set (Settings › General › Host, an advanced setting), a Discord message links to XG.
- XG asks for your password when you change a connection.

A webhook gets JSON like this. `eventType` is `Test`, `Grab`, `Download`, `Failure`, `Health` or `HealthRestored`:

```json
{
  "eventType": "Download",
  "instanceName": "XDCCGetarr",
  "applicationUrl": "https://xg.example.com",
  "release": { "name": "Some.Show.S01E01.mkv", "size": 734003200, "bot": "Bot", "channel": "#example", "network": "irc.example.net" },
  "file": { "name": "Some.Show.S01E01.mkv", "path": "/downloads/tv/Some.Show.S01E01.mkv", "size": 734003200 }
}
```

`Grab` and `Failure` have no `file`; `Failure` has a `message`. The two health events have `level`, `message` and `type` instead.

## Log files

System › Log Files shows them. They are in `/config/.config/XG/logs/`, and `docker logs xdccgetarr` has the lines of `xg.txt`.

| File | Has |
| --- | --- |
| `xg.txt` | the normal log |
| `xg.debug.txt`, `xg.trace.txt` | more detail, with the Log Level *Debug* or *Trace*; for now both have the same |

Change the level in Settings › General › Logging. It works at once. A file starts anew at 1 MB, and XG keeps the last 50. Passwords and API keys show as `[redacted]`.

## Tasks

System › Tasks lists what XG does by itself, and runs one now, except the two that XG times itself: Process IRC Queues and Stats Sample.

| Task | Every |
| --- | --- |
| Backup | 7 days |
| Check Silent Bots | minute: moves the jobs of busy or slow bots to a free one, and fails those of bots that say nothing |
| Process IRC Queues | 5 seconds: sends the waiting messages |
| Remove Offline Bots | 20 minutes |
| Stats Sample | 5 minutes: the numbers of System › Stats |
| Update Search Index | minute |
