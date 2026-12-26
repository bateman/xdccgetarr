# Porting XG to Rust: the plan

The plan for [#95](https://github.com/bateman/xdccgetarr/issues/95). The port is under way: [rust/](../rust/README.md) says what is there, and [rust-pending.txt](../tools/lab/rust-pending.txt) what does not work yet. The work lives in the `rust` branch; `main` stays on .NET.

**In short:** the port is feasible and would save most of the memory. It is a whole rewrite of about 40,000 lines, so the risk is not the technology but the many small behaviours to copy. About a third of the memory can be saved on .NET today, with three settings.

## Numbers

Same machine, same store, same load for both: four IRC connections to the lab (one over TLS), bots announcing packets, about 1,000 API requests. Memory is RSS from `/proc`, in MiB. "Private" is the part that is not mapped files (`RssAnon`).

| | .NET, as it is | .NET, three settings | Proof |
|---|---|---|---|
| **arm64**, no packets: idle | 191 (private 90) | 133 (35) | 6.8 (1.6) |
| after some use | 215 (98) | 143 (34) | 7.0 (1.8) |
| `docker stats` after use | 136 | 64 | 2.5 |
| **arm64**, 100,000 packets: idle | 289 (184) | 236 (134) | 25 (20) |
| after some use | 345 (227) | 249 (139) | 26 (20) |
| `docker stats` after use | 266 | 169 | 21 |
| **amd64**, no packets: after 8 minutes, 13,800 requests | 243 (130) | not measured | 8.0 (1.8) |
| Start, until the first answer | 0.9 s; 10 s with 100,000 packets | the same | 0.2 s for both |
| Image, amd64: on disk / to download | 371 / 106 MB | the same | 13 / 4 MB; on Ubuntu 147 / 38 MB |

The arm64 numbers come from the `memory` job of the `Rust` workflow, which runs again at every push to `rust/`. "Idle" is 30 seconds after the start; "some use" is under a minute of requests.

**What the cheap settings give on .NET** (amd64, RSS after some use, no packets / 100,000 packets):

| Setting | MiB | Worth it |
|---|---|---|
| none | 223 / 387 | |
| `DOTNET_GCConserveMemory=9` | 225 / 309 | only with a big store |
| `DOTNET_GCHeapHardLimit` (48 MB / 200 MB) | 154 / 300 | no: XG could crash when it needs more |
| `DOTNET_TieredPGO=0` | 209 / 365 | a little |
| `DOTNET_GCgen0size=0x400000` | 156 / 319 | yes, the biggest single gain |
| A container limit of 384 MB | 184 / 341 | a little |
| Trimming | 198 / 366 | no: 214 warnings on code found by reflection, and little gain. The image is 69 MB to download |
| **ConserveMemory, PGO off and gen0size** | **139 / 238** | **yes** |

These runs lasted about a minute each. More frequent garbage collections cost some CPU, which was not measured; the slowest answers did not get slower.

**Do not read this as the final gain.** The proof has no downloads, file handlers, bot parsers, download tracker for the \*arr apps, Newznab, SABnzbd, search rules, login, logs, scheduler, backups, notifications, showcases, xdcc.eu or writing API. A complete port will use more. What does carry over is the part that grows with the store: the proof holds every column of every packet in memory, as XG does.

## What the C# code does today

39,757 lines without tests, SmartIrc4net and the UI. Tests: 22,951 lines.

| Area | Lines | Notes |
|---|---|---|
| Web: `/api/v1` | 6,728 | the biggest area |
| Web: SABnzbd | 2,643 | of which 1,490 follow the \*arr jobs and move them to a free bot |
| Web: login, cookies, proxies, host checks | 2,628 | |
| Web: Newznab, search, NZB | 2,341 | |
| Web: server, messages hub, UI files | 1,670 | |
| Web: Discord and webhooks, other | 2,027 | |
| IRC: bot message parsers | 2,942 | about 100 regular expressions |
| IRC: networks (showcases, xdcc.eu, live search) | 2,026 | |
| IRC: connections, queue, DCC | 4,219 | 5 threads per server, 1 per download |
| Business: finishing files, file handlers, statistics, backups | 5,471 | |
| Model, store, settings, scheduler, start | 7,062 | |
| SmartIrc4net (copied library) | 11,767 | XG uses about 12 methods and 18 events of it |

**Dead, no port needed:** most of SmartIrc4net; its encoding fallback and version strings; `ServerUserDelegate`; `MutliDownloadMinimumTime`; `Packet.Next`; the speed limit in `ThrottledStream`; the search branches for servers and connected bots, with their Lucene fields; `Auth.FixedTimeEquals`; `Config/app.config`. The classes in `Job/` look unused but are loaded by reflection: they are alive.

**Two surprises:**
- The UI does **not** use the messages hub. It has no SignalR or WebSocket code: it polls `/api/v1`. The hub is only in the documentation and in `tools/lab/check.sh`.
- Lucene is only used to match the start of words. It keeps a second copy of the packet names in memory, and a much smaller index does the same.

## Choices

The versions were checked on crates.io in December 2026, and the documentation was read in the published crates. All had a release in the last twelve months.

| Question | Recommendation | Why |
|---|---|---|
| Whole or in parts | Whole rewrite, one binary, compared with .NET at each step | Everything shares one in-memory model and one locked store: two processes would need a protocol that is thrown away later |
| Web server | `axum` on `tokio`, one thread | Maintained by the tokio team, and one thread costs the least memory |
| Live updates | Write it: SignalR's JSON protocol, about 150 lines | There is no maintained SignalR server for Rust. The proof's one works with Microsoft's own client |
| SQLite | `rusqlite`, SQLite built in | Same library and same file; nothing to install |
| IRC and DCC | Port XG's own code | The `irc` crate has no DCC, accepts only valid certificates or all of them, and has its own flood rules |
| TLS | `rustls` with `aws-lc-rs`, own certificate check | No OpenSSL, builds static on both architectures. XG needs its own check to accept a server's self-signed certificate |
| HTTP client | `ureq` | A few calls to webhooks and xdcc.eu: small, with no second async stack |
| Logging | `tracing`, writing XG's current log lines | The log page and the log files keep their format |
| Scheduling | Own timers on `tokio` | About ten tasks with fixed intervals: no crate needed |
| Settings files | `quick-xml` for `xg.config`, `serde_json` for the rest | The formats are fixed by .NET |
| Search | A small word index of our own | Same answers without a search engine |
| Regular expressions | `regex`; `fancy-regex` for the few with lookaround and for those written by users | `regex` has no lookaround |
| Static build | musl, with musl's own `malloc` | The first builds used zig 0.17, whose `malloc` never gave back about 2 KB per HTTP connection. zig 0.15 is fine |
| Sorting names | `icu_collator` | .NET sorts names by language rules (`Éa` before `eb`), not by byte |

## Files and going back

Everything is in `XG/` under the configuration folder. The port keeps names, formats and the way each file is replaced.

| File | Format | Who writes |
|---|---|---|
| `xgobjects.sqlite` | SQLite, WAL, `user_version` 1; .NET's own binary dates | XG |
| `xg.lock` | SQLite file held with an exclusive lock | XG |
| `xg.config` | .NET settings XML, some values are JSON | XG |
| `arr-jobs.json`, `.bak` | JSON | XG |
| `showcase.json` | JSON | XG |
| `xg.sessionkey` | 32 bytes, mode 0600 | XG |
| `networks.hosts` | text, `id host` | XG |
| `networks/*.json` | JSON | user |
| `log4net.xml` | log4net XML, optional | user |
| `logs/` | text, 1 MB × 50 | XG |
| `Backups/{scheduled,manual}/*.zip` | zip: store, settings, jobs, `INFO` | XG |
| `tmp/`, `dl/` | parts of files, finished files | XG |

**Going back** is: stop the Rust version, start the .NET image on the same folder. For this to hold until the port is trusted:
- No change to any format, table or `user_version`. One extra table, index or trigger is enough for .NET to refuse a backup.
- Both take the same `xg.lock`, so they never run on the same folder together.
- Each PR that writes a file has a test: written by .NET, changed by Rust, read by .NET.

The proof did this for the store: .NET started on what Rust had written, and showed it.

## Order of work

Each line is one PR into `rust` (the biggest may become two). Every check runs on both versions. What the Rust one can't pass yet is listed in [rust-pending.txt](../tools/lab/rust-pending.txt), and each PR takes its lines out: CI fails when a listed check passes or any other fails.

| # | PR | Check that proves it |
|---|---|---|
| 1 | The lab can start either version; CI for both | `check-start.sh` on both; `compare.py` finds no difference between .NET and itself |
| 2 | Settings, environment, folders, lock, start and stop | files written by .NET, read and rewritten; same exit codes |
| 3 | Store: load, save, history, snapshots | .NET → Rust → .NET |
| 4 | Rules on names: release labels, categories, showcase IDs, dates | results recorded from .NET on a long list of names |
| 5 | Web server, UI files, login, proxies, headers | the cases of the .NET security tests, over HTTP |
| 6 | Reading part of `/api/v1`, and the hub with WebSocket and long polling | each GET compared on both with `compare.py` |
| 7 | Search and Newznab | the newznab requests of `check-compat.sh`, with `compare.py` |
| 8 | IRC: connect, join, NickServ, send queue, waits | the reconnects of `check-drop.sh`; the time and text of every line sent, compared; user lists with an unusual prefix in 005, several prefixes, and no `PREFIX` |
| 9 | Bot message parsers | the cases of the .NET parser tests |
| 10 | Active DCC, resume, finishing files | `check-drop.sh`; `check-resume.sh` but for its passive bot |
| 11 | Passive DCC, free space, file handlers | `check-resume.sh` |
| 12 | SABnzbd and the \*arr jobs | `check-compat.sh`, `check-duplicate.sh`, `check-free-bot.sh` |
| 13 | Live search, xdcc.eu, showcases, music | `check-search.sh`, `check-index.sh`, `check-showcase.sh`, `check-music.sh`; the xdcc.eu log line with and without nicks that look like bots |
| 14 | Writing part of `/api/v1`, notifications | `check.sh`; each call on both, then the store compared |
| 15 | Scheduler, backups, logs, statistics, health | a backup made by one, restored by the other |
| 16 | Image for amd64 and arm64, never tagged `latest` | `torture.py`, `check-upgrade.sh`, a week in the lab |

**Fixes made on `main`:** `main` is merged into `rust` before each PR. The C# stays in the branch, so both versions always build from the same commit. The merge message lists each fix as ported, not yet reached, or not needed. A fix on `main` should bring a lab check or a test case: then the Rust side fails until it has the fix too.

## Things that would behave differently

Except the messages hub and the last two rows, which the owner decided, nothing here is decided. Everything else that turns up is added to this list before it is built.

| What | Effect |
|---|---|
| `log4net.xml` | Cannot be read by Rust. The port would warn and use the standard log |
| Regular expressions written by users | Most work. A few .NET-only forms do not, and would be refused with a message at start |
| TLS | Two old cipher suites (ECDHE with CBC and SHA-256/384) are lost. TLS 1.2 servers with GCM and all TLS 1.3 servers are fine |
| Status page | It shows the .NET version: `runtime`, `runtimeName`, `runtimeVersion` and `isNetCore` need other values. `databaseVersion` is that of the SQLite built in, 3.55.0 instead of 3.54.0 |
| **Messages hub** (decided, PR 6) | WebSocket and long polling, while .NET also offers server-sent events |
| **Channel user list** (asked for, PR 8) | The marks before a nick come from `PREFIX` in the server's 005 reply, and several in a row are removed. The same check for NICK, JOIN and MODE. Without `PREFIX`, today's `~ & @ + %`. .NET removes only one of those five, so a nick with another mark, such as `!`, never matches the bot's name on xdcc.eu |
| **xdcc.eu log line** (asked for, PR 13) | When every row of a network is left out because its bots are absent, the line also says how many users XG sees in those channels, and up to five nicks that look like bots (with a `\|`), or that there are none. No other nick is logged |

## Risks, the biggest first

1. **Behaviour that no check covers.** The job tracker and the odd cases of IRC are where a silent difference means a lost download. Answer: record from .NET first, then port.
2. **`main` still moves fast:** 260 commits in the five days to 24 December. Each one may have to be done twice.
3. **.NET details:** sorting, dates without a time zone, text length, rounding, what `$` matches. Each is small, and there are many.
4. **A smaller gain than the proof shows.** Measured again at PRs 8, 10 and 13, over hours and not minutes: the proof had a leak that a short run did not show.
5. **Scripts of users** that rely on what is in today's image.

**We stop if:**
- the Newznab or SABnzbd answers cannot be made the same;
- after PR 8, with the store, search and IRC in place, memory is not under half of .NET with its best settings;
- the port falls further behind `main` for a month.

## Decisions

- **The messages hub stays**, with WebSocket and long polling, without server-sent events.
- **The image is on Ubuntu with `curl`**, as now: file handlers and the documented health check use its programs. Memory is the same as with the binary alone.
- **Known bugs of the .NET version are copied first**, then fixed in both. Otherwise the comparison cannot tell a bug from a mistake.
- **All PRs go ahead**, in order.

**Known bugs, to copy and then fix in both.** Each PR adds what it finds.

| What | PR |
|---|---|
| After a nick collision XG keeps using the old nick | 8 |

**Still open:** lower the memory of the .NET version now, with settings in its image? Recommended: the three settings above, after a few days of trial. It is three lines in the `Dockerfile` on `main`, saves about a third, and shows how much the port still adds.
