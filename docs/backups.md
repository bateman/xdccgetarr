# Backups

**System › Backup** lists them, makes one now, and restores one. XG also makes one by itself every 7 days and keeps those for 28 days. Change the folder, the interval and the retention in Settings › General › Backups.

| Folder | What's in it |
| --- | --- |
| `Backups/scheduled/` | the automatic ones; XG deletes the old ones |
| `Backups/manual/` | those you made; XG never deletes them |

They are below `/config/.config/XG/`, on the same disk as XG. Copy them to another one.

A backup is a zip such as `xg_2026.12.21_1206.zip`, with the settings, the networks and channels, the packets, the API keys, the history of downloads and the jobs of the *arr apps. The downloads and the logs are not in it, and neither are your network files: copy `/config/.config/XG/networks/` yourself.

**Keep backups private.** They hold the API keys and the NickServ password in plain text. That is why XG asks for your password when you download one.

## Restore

1. In System › Backup, choose a backup of the list, or upload a zip (500 MB at most).
2. Enter your password.
3. XG checks the zip, stops, and starts again with the restored data. The container needs `restart: unless-stopped`, as in the README.
4. Log in with the username and password of that backup.

A zip that isn't a good backup is refused, and nothing changes.

The files that were replaced stay beside the new ones, with `.pre-restore` at the end of the name. Delete them when all is well.

If XG stops with a FATAL about a restore, free some disk space or correct the permissions, and start it again. Don't rename the `.restoring` files: XG puts them back itself.
