# Upgrading

Pull the new image and start it again:

```bash
docker compose pull
docker compose up -d
```

Make a [backup](backups.md) first. `latest` is the newest version. To stay on one, use its tag, for example `4.0.0.0-b4da868`.

## The compose file of the repository

It now mounts `./downloads` at `/downloads`. If you use it and update it, set the Download Folder to `/downloads` in Settings › Downloads, or keep your old volume line.

## From 3.4 or 3.5

Nothing to do. Your username is `xdccgetarr`, with the password you had.

Backups from those versions hold your web password in plain text, and so does an `xg.config.pre-restore` of that time. Delete them when you no longer need them.

## From an early 4.0

If you had *Disabled for Trusted Networks*, look at Settings › General › Security: it is now *Disabled for Local Addresses*, and stays on only if Allowed Hosts is set. Trusted Networks is now the list of your reverse proxies.

## From 3.3

XG no longer reads the old `xgobjects.db4o`. Go through 3.4 once:

1. Start `ghcr.io/bateman/xdccgetarr` with a `3.4.0.0-…` tag on your data folder. Choose the newest one in the [list of images](https://github.com/bateman/xdccgetarr/pkgs/container/xdccgetarr).
2. Wait for `imported into xgobjects.sqlite` in the log, then stop it.
3. Start the current version.

From 3.2, start with XG 3.3.3.2. From 2.x or older, start with an empty folder.

## Back to 3.5 or 3.4

Those versions don't know the hashed password. Stop XG, and in `xg.config` put your password into `Password` in plain text and empty `PasswordSalt`. Never leave `Password` empty: the old version would then let anyone in. Now start the old image.
