# XG in Rust

Not ready for use. [The plan](../docs/rust-port.md) says what is ported and in which order.

So far it opens a **copy** of an XG-made `xgobjects.sqlite`, holds one IRC connection per enabled server, indexes what the bots announce and writes it back, and serves the interface with a few answers of `/api/v1` and the messages hub.

- It has **no login**, so it only listens on `127.0.0.1`.
- It only connects to IRC servers on this host. Any other server in the store is skipped.
- It takes no `xg.lock`. Never give it the store of a running XG.

## What is where

It started as a proof of the plan's assumptions. The next PRs keep some of it and replace the rest:

| File | Now | Next |
|---|---|---|
| `src/lib.rs` | start, the tick that saves and sends changes, stop | kept; settings, folders and lock come in PR 2 |
| `src/main.rs` | takes the store, the interface and the port as arguments | replaced in PR 2: the same settings as .NET |
| `src/model.rs` | the objects in memory, .NET's dates | kept; dates without a time zone come in PR 3 |
| `src/schema.sql` | the tables, the same text as .NET's: a test compares them | kept |
| `src/store.rs` | loads everything, writes what the proof changes | kept; the other tables and columns come in PR 3 |
| `src/web.rs` | answers without a login, the hub over WebSocket | the answers and the hub are kept; login and headers come in PR 5, the search is replaced in PR 7 |
| `src/irc.rs` | one connection per server, one kind of announcement | replaced in PRs 8 and 9; the TLS part is kept |
| `src/lab.rs` | the start for `tools/lab`, as `XgLab.cs` for .NET | kept; it learns the lab's commands in PR 10 |

## Build and try

```bash
cd rust && cargo test && cargo build --release
```

[The lab](../tools/lab/README.md) runs it against a fake IRC network, alone or next to the .NET version:

```bash
tools/lab/build.sh --rust HEAD /tmp/xg-rust
tools/lab/checks.sh /tmp/xg-rust
```

`docker build -f rust/Dockerfile .` from the root makes a static image, for amd64 and arm64.

`lab/measure.py` compares the memory of the two images, on the same store and under the same load:

```bash
sudo rust/lab/measure.py net <XG image> store.sqlite
sudo rust/lab/measure.py rust <Rust image> store.sqlite
```
