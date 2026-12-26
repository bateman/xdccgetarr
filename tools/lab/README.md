# XG lab

Runs the real XG application against a local fake IRC network with scripted
XDCC bots, so downloads and the Prowlarr/Sonarr/Radarr APIs can be tested
without real IRC networks. Bots can be told to misbehave the way real bots do
(refused DCC ports, passive DCC, flaky port forwarding, late listeners,
dropped transfers, never answering); they support DCC RESUME like iroffer,
also for passive transfers, and the server can drop XG's IRC connection. Lab
builds run with passive DCC on ports 15600-15604 (`XG_PASSIVE_DCC_PORTS=` turns
it off).

The bots' DCC ports in `scenarios/` stay below 32768: from there to 60999
Linux hands ports to outgoing connections, and a bot whose port one of them
has taken fails with "address already in use".

Requirements: the dotnet SDK 10, Python 3 and access to `api.nuget.org`; Mono
(`mono-devel`) only for refs of .NET Framework 4.8 (3.4 and 3.5, which
check-upgrade.sh starts as the release before). No Docker needed. `build.sh`
builds refs with the SDK-style projects (3.4 and later): a .NET ref with
`dotnet publish` and `XgLab.dll`, which `run.sh` starts with `dotnet`, an older
one with the Build.Mono configuration and `XgLab.exe` for Mono.

```bash
# build any git ref into a runnable directory
tools/lab/build.sh 63343bb /tmp/xg-3.4
tools/lab/build.sh HEAD /tmp/xg-head
# the Rust version, which needs cargo; everything below takes this folder too
tools/lab/build.sh --rust HEAD /tmp/xg-rust

# start the fake network and XG (web UI and APIs on http://127.0.0.1:15556)
tools/lab/run.sh /tmp/xg-head tools/lab/scenarios/bots.json /tmp/lab-state

# click a packet, like in the web UI
echo "enable LAB-GOOD 1" >> /tmp/lab-state/cmd
echo "packets" >> /tmp/lab-state/cmd

# watch what happened
tail /tmp/lab-state/xg.log                     # XG
tail /tmp/lab-state/irc.log                    # bots (JSON events)

tools/lab/stop.sh /tmp/lab-state
```

## The .NET and the Rust version

`tools/lab/checks.sh <build dir>...` runs every check below on each build, but for
`check-upgrade.sh` and `torture.py`. `tools/lab/compare.py <.NET build dir> <Rust build dir>`
starts both on the same data, sends them the requests of `compare.txt` and shows every
difference in the status, the headers and the body. The few things that may differ, such as
the time, are listed at the top of the script, and each line says which of them it needed.

```bash
tools/lab/checks.sh /tmp/xg-head /tmp/xg-rust
tools/lab/compare.py /tmp/xg-head /tmp/xg-rust
tools/lab/compare.py /tmp/xg-head /tmp/xg-rust 'GET /api/v1/bots?channel={#lab}'
```

`rust-pending.txt` lists the checks and the requests that the Rust version can't pass yet.
One that is listed must fail and any other must pass, so take a line out when it passes.

## The checks

`tools/lab/check-start.sh <build dir>` starts XG, stops it and starts it again: it must be
connected, know the packets of the bots, and still have the same ones after the restart.

`tools/lab/check.sh <build dir>` runs the whole Prowlarr/Sonarr path (search,
NZB, addfile, download, history) against a good, a flaky, a refusing, a mute, a
passive and a silent bot and fails unless the downloads complete, the refusing
and the silent bot fail cleanly and a second grab of the same release completes
quickly under a new name.

`tools/lab/torture.py <build dir>` (about 15 minutes) grabs 27 releases at once
from 17 bots (slow, flaky, dropping, late, passive, silent, broken offers,
awkward and hostile file names) while other clients hammer the API, kills XG and
then the IRC network in the middle of transfers, and sends garbage to both APIs.
Every file must end up byte-identical, every job completed or failed, and XG must
survive all of it.

`tools/lab/check-search.sh <build dir>` searches through the Newznab API on a
network whose bots only answer `xdcc search`: one bot of a group is asked once,
never by the RSS feed, and the found episode downloads.

`tools/lab/check-index.sh <build dir>` does the same with the search on a fake
xdcc.eu page: one request for the title and the season, only the network's bots
that are in the channel, sizes included, no subtitles, and no bot gets a question.
A film a showcase lists is looked for there when it is grabbed, not before.

`tools/lab/check-showcase.sh <build dir>` has a bot list releases in the channel
(`"showcases"` in `scenarios/showcase.json`): the RSS feeds have its episodes as TV
and its film as Movies, no magazine, nothing old and nothing of another nick, and
ask no bot; a grab asks one bot once and gives the NZB of its packet, which
downloads, or HTTP 404, and then the item is hidden; a restart keeps all of it.

`tools/lab/check-drop.sh <build dir>` has the IRC server drop XG's connection,
first by closing it 10 seconds after the join, then by resetting it in the
middle of a DCC transfer (`scenarios/drop.json`). It fails unless XG logs each
drop, connects again and joins the channel, indexes what a bot announces only
after the first drop, finishes the transfer byte-identical, and is left with one
read, write and idle worker thread of SmartIrc4net and one connection and event
thread of XG (counted by their names in `/proc/<pid>/task/*/comm`), none
reported as left behind.

`tools/lab/check-resume.sh <build dir>` breaks transfers midway, within one bot,
across two bots offering the same file and with a passive bot, and fails unless
XG resumes and the finished files are complete and byte-identical.

`tools/lab/check-duplicate.sh <build dir>` grabs the same file from two bots
(`scenarios/duplicate.json`). While the first bot sends it, the second grab gets
the first job, or a job of its own in another category, and the second bot is not
asked. When the first bot fails, the second one is asked and the same job completes.

`tools/lab/check-free-bot.sh <build dir>` grabs files whose bot is busy, queues XG or
breaks the transfer (`scenarios/free-bot.json`). The job goes to a free bot with the same
file, never to both at once, and the history names that bot. A download started by hand stays.

`tools/lab/check-compat.sh <build dir>` pins what the Newznab and SABnzbd APIs
answer Prowlarr, Sonarr and Radarr, so a new library or runtime can be shown to
give them the same answers. On a network of its own (`scenarios/compat.json`: a
bot that sends, one that never answers, every packet announced once) it asks
for the caps, the RSS feeds, searches, pages, NZBs and errors, then adds, lists,
retries and deletes jobs (one completed, one failed, two queued). The status,
the headers a client reads (Content-Type, Content-Disposition, Content-Encoding,
Location, Retry-After, Set-Cookie) and the body of every answer must be the
same, byte for byte, as in `compat/<api>/<name>.txt`. Only what differs from run
to run is replaced: packet GUIDs by `{packet:BOT#PACK}`, job ids by `{job:N}` in
the order they first appear, the API key by `{apikey}`, the state folder by
`{state}`, publish dates by `{date}`, the finish and download times of the
history by `{unixtime}` and `{seconds}`. A difference is printed as a unified
diff and fails the check. Every run keeps its answers, the raw responses and
the logs in `$XG_COMPAT_OUT` (a temporary folder by default); the Lab workflow
uploads them as the `compat-answers` artifact when the check fails.

When a change is meant to change an answer, record them again, read the diff and
commit the new files with the change:

```bash
# writes tools/lab/compat/
tools/lab/check-compat.sh --record /tmp/xg-head
# or from the failed Lab run of the branch
gh run download <run id> -R bateman/xdccgetarr -n compat-answers -D /tmp/compat-answers
rm -r tools/lab/compat && cp -r /tmp/compat-answers/answers tools/lab/compat
git diff tools/lab/compat
```

The lab API key is `0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b` (override with
`XG_LAB_API_KEY`), so the Newznab and SABnzbd APIs can be driven with curl
exactly like Prowlarr, Sonarr and Radarr do.

`tools/lab/check-music.sh <build dir>` searches and downloads as Lidarr does
(`scenarios/music.json`: an album in an archive, a song, a music video and an
episode): the caps have audio-search and Audio (3000); `t=music`, as the RSS feed
and with the artist and the album, and `t=search` in 3000 return the album and
the song as Audio, never the video, and a TV search no song; `get_config` has the
category `music`; the album added in `music` completes in a folder of its own,
which the history gives as its storage, the episode added in `tv` stays a file,
and deleting the album's job with its files deletes the folder.

`tools/lab/check-upgrade.sh <3.4 build dir> <build dir>` checks the upgrade from
3.4, the release that imports 3.3's `xgobjects.db4o`: the build stops with a
FATAL naming 3.4 on a folder with only `xgobjects.db4o`, starts on what 3.4
wrote and answers the same, and 3.4 starts again on what the build wrote (see
the script's header). The Lab workflow builds 3.4 from the commit of the image
the FATAL names.

Files:

- `fakeirc.py` – IRC server and iroffer-like bots; see the header for bot modes
- `scenarios/*.json` – bot setups
- `XgLab.cs` – starts XG like XG.Application, seeds the lab server and API key
- `build.sh`, `run.sh`, `stop.sh`, `checks.sh`, `check.sh`, `check-start.sh`, `check-resume.sh`, `check-search.sh`,
  `check-index.sh`, `check-showcase.sh`, `check-compat.sh`, `check-drop.sh`, `check-duplicate.sh`,
  `check-free-bot.sh`,
  `torture.py`
- `compare.py`, `compare.txt`, `rust-pending.txt` – the .NET and the Rust version side by side
- `compat/` – the answers `check-compat.sh` expects
