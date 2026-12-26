# The Rust proof

Not the port and not for use: a small program that tests the assumptions of [the plan](../docs/rust-port.md).

It opens a **copy** of an XG-made `xgobjects.sqlite`, holds one IRC connection per enabled server, indexes what the bots announce and writes it back, and serves the interface with `/api/v1/auth`, `/servers`, `/channels`, `/bots`, `/packets` and the messages hub (WebSocket only).

- It has **no login**, so it only listens on `127.0.0.1`.
- It only connects to IRC servers on this host. Any other server in the store is skipped.
- It takes no `xg.lock`. Never give it the store of a running XG.

```bash
cd rust && cargo test && cargo build --release
python3 ../tools/lab/fakeirc.py ../tools/lab/scenarios/bots.json &
target/release/xg-proof /tmp/copy-of-xgobjects.sqlite ../ui/dist 5556
```

`docker build -f rust/Dockerfile .` from the root makes the image, static, for amd64 and arm64.

`lab/measure.py` compares the memory of an XG image and the proof's image, on the same store and under the same load:

```bash
sudo rust/lab/measure.py net <XG image> store.sqlite
sudo rust/lab/measure.py rust <proof image> store.sqlite
```
