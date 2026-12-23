# Sonarr and Radarr

The [README](../README.md#connect-the-arr-apps) has the settings to connect them. This page has the rest. For music, see [Lidarr](lidarr.md).

```text
Sonarr or Radarr → Prowlarr → XG (Newznab) → XG (SABnzbd) → bot → downloads folder → import
```

XG is no Usenet client. The NZB files it gives out only name a packet, and are of no use to a real one.

## Grab from Prowlarr itself

Add XG in Prowlarr too, under Settings › Download Clients, with the same SABnzbd settings.

## You also have a Usenet client

Both look like Usenet to Sonarr and Radarr, so a result can go to the wrong one. Tie them together, in each app:

1. Settings › Indexers › XG › *Show Advanced*: set **Download Client** to XG.
2. Do the same for your Usenet indexers and their client.

## The app sees the folder under another path

XG reports the path it sees itself, for example `/downloads/Some.Show.S02E05.mkv`. If the folder has another path in Sonarr's container, add a **Remote Path Mapping** in Settings › Download Clients:

| Field | Example |
| --- | --- |
| Host | the host of XG, as in the download client |
| Remote Path | `/downloads/` |
| Local Path | `/data/xdcc/` |

One mapping also covers the [category folders](downloads.md#a-folder-for-each-category).

## Searches

- XG searches file names only. It knows no TVDB, IMDb or TMDB ids, and no absolute anime episode numbers.
- An episode is found as `S02E05`, `2x05` or `02x05`, a daily show by its date.
- Only packets of bots that are online are returned. For the others too, set *Additional Parameters* to `&offline=1` in Prowlarr.
- On a network with a [network file](networks.md), a search also asks xdcc.eu or the bots, and can take up to a minute.
- Packets named by a bot in its answer have no size until the download starts.

## The RSS feed

- It has the newest packets, and the releases of the [showcases](showcases.md).
- Each release is labelled by its name: Sonarr gets only episodes, Radarr only films.
- Reading it never asks a bot or xdcc.eu.
- To leave it out, give the indexer a Sync Profile without RSS in Prowlarr.

## Downloads

- A grab is the same as a click on the packet in XG.
- While XG waits for the bot, the job is *queued*. XG waits as long as the bot keeps it in its queue.
- A bot that says nothing for 15 minutes fails the job, and the app looks for another release.
- If the transfer can't connect, XG asks the bot again, up to 3 times.
- If an app grabs a file that XG is already getting from another bot, the grab joins the running download. The second bot is asked only if the first one fails.
- If the bot is busy with another of your downloads, or doesn't send the file within 5 minutes, XG asks a free bot that has the same file. The job stays the same in the app. A download you start by hand stays on its bot.
- If the bot offers a different file than the one you grabbed, XG refuses it.
- XG never overwrites a finished file: the second one gets `_(1)` in its name.
- Removing a job that is downloading also deletes the part already received. A finished file is deleted only when the app asks for it, as when it removes an imported download.
- XG ignores SABnzbd's priorities, pause and resume.

## Problems

| What you see | What to do |
| --- | --- |
| *Release not available*, and `Showcase: not found` in XG's log | No bot online has that release. The app tries another one. |
| The indexer test in Sonarr or Radarr: *no results in the configured categories* | The feed has no episode, or no film, right now. Test again later. |
| *The bot … did not answer XG's requests for 15 minutes* | The bot is overloaded or ignores you. To wait longer, set [`XG_COMPAT_SILENT_BOT_SECONDS`](environment.md). |
| *The bot did not connect to XG's passive DCC port* | Your ports can't be reached from outside. See [Passive DCC](passive-dcc.md). |
| *Its public address is unknown* | Set the Public Address in Settings › Downloads. |
| *XG could not open the file transfer from the bot* | The bot's port is closed. Try another bot. |
| Jobs are *paused* | The disk is almost full. See [free space](downloads.md#minimum-free-space). |
| *Path does not exist* on Unraid | Check that the share is mounted in the app's container. Shares under `/mnt/remotes` need the mode *RW/Slave*. |
| A network takes minutes to connect | Its name has several addresses and some don't answer. XG tries each for 10 seconds; the log says which. |
