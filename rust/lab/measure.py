#!/usr/bin/env python3
"""
Measures the .NET XG and the proof the same way: the same store, the same fake IRC network, the
same requests, both in a container, memory from /proc/<pid>/status and smaps_rollup.

    rust/lab/measure.py <net|rust> <image> <xgobjects.sqlite> [--idle S] [--minutes M] [--env K=V ...]

It makes a copy of the store, whose servers become this host's (one plain and one TLS connection,
two more through 127.0.0.2 and 127.0.0.3), starts tools/lab/fakeirc.py, then the image with
--network host, waits (idle), then works through reads of /api/v1 and holds one client of the
messages hub (used). One line of JSON at the end. Needs Docker, openssl and root (to read the
container's /proc). Nothing leaves this host.
"""

import argparse
import asyncio
import base64
import json
import os
import pathlib
import shutil
import sqlite3
import ssl
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
import uuid

FAKEIRC = pathlib.Path(__file__).resolve().parents[2] / "tools/lab/fakeirc.py"
PORT = 15557
URL = "http://127.0.0.1:%d" % PORT
NAME = "xg-measure"
NEVER = 1 << 62
# where the proof finds what the image has
RUST_STORE = "/config/.config/XG/xgobjects.sqlite"
HOSTS = (("127.0.0.1", 16667), ("127.0.0.2", 16667), ("127.0.0.3", 16667), ("ircs://127.0.0.1", 6697))


def scenario(folder):
    """8 bots that announce 30 packs each, every 10 seconds, to every connection."""
    path = folder / "scenario.json"
    path.write_text(json.dumps({"port": 16667, "channel": "#lab", "announce_every": 10, "bots": [
        {"nick": "LAB-%d" % b, "packs": [
            {"id": i, "name": "Lab.Show.%d.S01E%02d.1080p.mkv" % (b, i), "size": 1 << 30} for i in range(1, 31)]}
        for b in range(8)]}))
    return path


def prepare_store(source, target):
    """The store's own server and channel join the lab, three more servers with #lab next to it."""
    shutil.copy(source, target)
    store = sqlite3.connect(target)
    store.execute("UPDATE channel SET enabled = 0")
    first = store.execute("SELECT guid FROM server ORDER BY rowid").fetchone()
    for host, port in HOSTS:
        if first:
            server, first = first[0], None
            store.execute("UPDATE server SET name = ?, port = ?, enabled = 1 WHERE guid = ?", (host, port, server))
        else:
            server = str(uuid.uuid4())
            store.execute("INSERT INTO server VALUES (?, ?, 1, ?, ?, ?)", (server, host, NEVER, NEVER, port))
        store.execute("INSERT INTO channel VALUES (?, ?, '#lab', 1, ?, ?, NULL, 0, 0, NULL)",
                      (str(uuid.uuid4()), server, NEVER, NEVER))
    store.commit()
    store.close()


async def relays(folder):
    """127.0.0.2 and 127.0.0.3 to the fake network, and TLS with a self-signed certificate on 6697."""
    async def pipe(reader, writer):
        try:
            while data := await reader.read(65536):
                writer.write(data)
                await writer.drain()
        except OSError:
            pass
        finally:
            writer.close()

    open_relays = []

    async def relay(reader, writer):
        open_relays.append(writer)
        upstream, up = await asyncio.open_connection("127.0.0.1", 16667)
        await asyncio.gather(pipe(reader, up), pipe(upstream, writer))

    certificate, key = folder / "cert.pem", folder / "key.pem"
    subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "2", "-subj", "/CN=lab",
                    "-keyout", key, "-out", certificate], check=True, capture_output=True)
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.load_cert_chain(certificate, key)
    await asyncio.start_server(relay, "127.0.0.2", 16667)
    await asyncio.start_server(relay, "127.0.0.3", 16667)
    await asyncio.start_server(relay, "127.0.0.1", 6697, ssl=tls)
    return open_relays


def memory(pid):
    values = {}
    for file in ("status", "smaps_rollup"):
        for line in pathlib.Path("/proc/%s/%s" % (pid, file)).read_text().splitlines():
            name, _, rest = line.partition(":")
            if name in ("VmRSS", "VmHWM", "RssAnon", "Pss", "Threads"):
                number = int(rest.split()[0])
                values[name] = number if name == "Threads" else round(number / 1024, 1)
    return values


def get(path, timeout=10):
    request = urllib.request.Request(URL + path, headers={"X-Requested-With": "lab"})
    with urllib.request.urlopen(request, timeout=timeout) as response:
        return response.read()


class Hub:
    """A client of the messages hub over a WebSocket: SignalR's JSON protocol."""

    def __init__(self):
        self.messages = {}

    async def run(self):
        request = urllib.request.Request(URL + "/signalr/messages/negotiate?negotiateVersion=1", b"", method="POST")
        answer = json.loads(await asyncio.to_thread(lambda: urllib.request.urlopen(request, timeout=10).read()))
        assert "WebSockets" in [t["transport"] for t in answer["availableTransports"]]
        reader, writer = await asyncio.open_connection("127.0.0.1", PORT)
        writer.write(("GET /signalr/messages?id=%s HTTP/1.1\r\nHost: 127.0.0.1:%d\r\nUpgrade: websocket\r\n"
                      "Connection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: %s\r\n\r\n"
                      % (answer["connectionToken"], PORT, base64.b64encode(os.urandom(16)).decode())).encode())
        assert b" 101 " in (await reader.readuntil(b"\r\n\r\n")).split(b"\r\n")[0] + b" "
        self.send(writer, '{"protocol":"json","version":1}')
        asyncio.ensure_future(self.ping(writer))
        first, text = True, b""
        while True:
            head = await reader.readexactly(2)
            length = head[1] & 127
            if length > 125:
                length = int.from_bytes(await reader.readexactly(2 if length == 126 else 8), "big")
            data = await reader.readexactly(length)
            # a text or the next fragment of one: a message ends with its separator, not with a frame
            if head[0] & 15 > 1:
                continue
            *frames, text = (text + data).split(b"\x1e")
            for frame in frames:
                frame = json.loads(frame)
                if first:
                    assert frame == {}, frame
                    first = False
                elif frame["type"] == 1:
                    assert frame["target"] == "receiveMessage"
                    message = frame["arguments"][0]
                    name = message["name"] + " " + message["body"]["action"]
                    self.messages[name] = self.messages.get(name, 0) + 1

    @staticmethod
    def send(writer, text):
        data, mask = (text + "\x1e").encode(), os.urandom(4)
        writer.write(bytes([0x81, 0x80 | len(data)]) + mask + bytes(b ^ mask[i % 4] for i, b in enumerate(data)))

    async def ping(self, writer):
        while True:
            await asyncio.sleep(10)
            self.send(writer, '{"type":6}')


def docker(*arguments):
    return subprocess.run(["docker", *arguments], check=True, capture_output=True, text=True).stdout.strip()


async def measure(options, folder):
    open_relays = await relays(folder)
    data = folder / "config/.config/XG"
    data.mkdir(parents=True)
    prepare_store(options.store, data / "xgobjects.sqlite")
    (data / "xg.config").write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n<configuration><userSettings><XG.Config.Properties.Settings>'
        '<setting name="WebserverPort" serializeAs="String"><value>%d</value></setting>'
        '</XG.Config.Properties.Settings></userSettings></configuration>\n' % PORT)
    for path in [folder / "config", *(folder / "config").rglob("*")]:
        os.chown(path, 99, 100)
    folder.chmod(0o755)
    command = [] if options.kind == "net" else [RUST_STORE, "/ui", str(PORT)]
    environment = ["XG__AUTH__REQUIRED=DisabledForLocalAddresses", *options.env]
    began = time.monotonic()
    docker("run", "-d", "--name", NAME, "--network", "host", "-v", "%s:/config" % (folder / "config"),
           *(["--memory", options.memory] if options.memory else []), *(part for value in environment for part in ("-e", value)), options.image, *command)
    try:
        while True:
            try:
                await asyncio.to_thread(get, "/api/v1/servers", 2)
                break
            except (OSError, urllib.error.URLError):
                if time.monotonic() - began > 60:
                    raise
                await asyncio.sleep(0.02)
        result = {"kind": options.kind, "env": options.env, "limit": options.memory, "start_s": round(time.monotonic() - began, 2)}
        pid = docker("inspect", "-f", "{{.State.Pid}}", NAME)
        await asyncio.sleep(options.idle)
        connected = [s["name"] for s in json.loads(await asyncio.to_thread(get, "/api/v1/servers")) if s["connected"]]
        assert len(connected) == len(HOSTS), "connected: %s" % connected
        result["idle"] = memory(pid)

        hub = Hub()
        client = asyncio.ensure_future(hub.run())
        bots = json.loads(await asyncio.to_thread(get, "/api/v1/bots"))
        biggest = max(bots, key=lambda bot: bot["packetCount"])["guid"]
        # every relayed connection breaks once: the live updates of three servers, their channels and bots
        for writer in open_relays:
            writer.close()
        paths = ["/api/v1/servers", "/api/v1/channels", "/api/v1/bots", "/api/v1/packets?bot=%s&pageSize=500" % biggest,
                 "/api/v1/packets?term=show+s01&offline=true&pageSize=100", "/"]
        requests, slowest, until = 0, 0, time.monotonic() + options.minutes * 60
        while time.monotonic() < until:
            for path in paths:
                asked = time.monotonic()
                await asyncio.to_thread(get, path)
                slowest = max(slowest, time.monotonic() - asked)
                requests += 1
            assert not client.done() or client.result()
            await asyncio.sleep(0.2)
        result["used"] = memory(pid)
        assert hub.messages.get("server updated", 0) >= 3, hub.messages
        result.update(requests=requests, slowest_ms=round(slowest * 1000), hub=hub.messages,
                      docker_stats=docker("stats", "--no-stream", "--format", "{{.MemUsage}}", NAME).split(" / ")[0])
        client.cancel()
        stopping = time.monotonic()
        docker("stop", "-t", "30", NAME)
        result["stop_s"] = round(time.monotonic() - stopping, 2)
        result["exit"] = int(docker("inspect", "-f", "{{.State.ExitCode}}", NAME))
        store = sqlite3.connect(data / "xgobjects.sqlite")
        result["packets"] = store.execute("SELECT COUNT(*) FROM packet").fetchone()[0]
        store.close()
        if options.keep:
            shutil.copy(data / "xgobjects.sqlite", options.keep)
        print(json.dumps(result))
    except BaseException:
        sys.stderr.write(subprocess.run(["docker", "logs", "--tail", "20", NAME], capture_output=True, text=True).stderr)
        raise
    finally:
        subprocess.run(["docker", "rm", "-f", NAME], capture_output=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("kind", choices=("net", "rust"))
    parser.add_argument("image")
    parser.add_argument("store")
    parser.add_argument("--idle", type=float, default=30)
    parser.add_argument("--minutes", type=float, default=1)
    parser.add_argument("--env", action="append", default=[], metavar="NAME=VALUE")
    parser.add_argument("--memory", help="a limit for the container, like 384m")
    parser.add_argument("--keep", help="copy the store here afterwards")
    options = parser.parse_args()
    with tempfile.TemporaryDirectory() as folder:
        folder = pathlib.Path(folder)
        network = subprocess.Popen([sys.executable, FAKEIRC, scenario(folder)], stdout=subprocess.DEVNULL)
        try:
            time.sleep(1)
            asyncio.run(measure(options, folder))
        finally:
            network.terminate()


if __name__ == "__main__":
    main()
