#!/usr/bin/env python3
"""
Sends the same requests to the .NET and the Rust version and shows every difference.

    tools/lab/compare.py <.NET build dir> <Rust build dir> ['GET /api/v1/bots' ...]

The .NET version first fills a store on the fake network. Then both run at the same time, each
on its own copy, so they have the same GUIDs. Without requests of your own it sends those of
compare.txt. The status, all headers and every byte of the body must be the same, but for the
EXCEPTIONS below; a line says which ones it needed.

A request listed in rust-pending.txt must differ, any other must not. With the .NET version as
both builds nothing may differ: that checks this script.
"""

import contextlib
import difflib
import http.client
import json
import os
import pathlib
import re
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import time
from datetime import datetime, timedelta
from email.utils import parsedate_to_datetime

LAB = pathlib.Path(__file__).resolve().parent
SCENARIO = LAB / "scenarios/bots.json"
LAST_PACKET = "Passive.Show.S01E47.720p.mkv"
PORTS = {"net": 15556, "rust": 15566}
LOGIN = '{"username":"xdccgetarr","password":"xgisgreat"}'

# what may differ, and nothing else
#   time      a date and time, up to CLOCK seconds apart, that is not in the store they started from
#   date header  up to CLOCK seconds apart
#   duration  XG's uptime and how long a task took, up to CLOCK seconds apart
#   id        a GUID that is not in the store they started from, and the ids of a hub connection
#   version   the version of XG on its status page
#   folder    the folder of the data and of the build, each version has its own
#   port      each version has its own
CLOCK = 60
TIME = re.compile(r"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{0,6}[1-9])?Z")
DATE_HEADER = re.compile(r"(?m)^date: .*")
DURATION = re.compile(r'(?<="uptimeSeconds":)\d+|(?<="lastDuration":)[\d.]+|(?<="ended":"{time}","duration":)[\d.]+')
GUID = re.compile(r"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}")
CONNECTION = re.compile(r'(?<="connectionId":")[\w-]{22}(?=")|(?<="connectionToken":")[\w-]{22}(?=")')
VERSION = re.compile(r'(?<="version":")[^"]*(?=","startTime":)')


# the time columns of the store: .NET's binary dates
DATES = {
    "bot": ("last_message_time", "last_contact"),
    "packet": ("last_updated", "last_mentioned"),
}


def ask(side, method, path, body=None, cookie=None):
    connection = http.client.HTTPConnection("127.0.0.1", PORTS[side], timeout=30)
    headers = {"X-Requested-With": "lab"}
    if body is not None:
        headers["Content-Type"] = "application/json"
    if cookie:
        headers["Cookie"] = cookie
    connection.request(method, path, body, headers)
    response = connection.getresponse()
    content = response.read()
    connection.close()
    return response.status, [(name.lower(), value) for name, value in response.getheaders()], content


def wait(what, ready):
    until = time.monotonic() + 60
    while time.monotonic() < until:
        try:
            if ready():
                return
        except (OSError, http.client.HTTPException):
            pass
        time.sleep(0.2)
    raise SystemExit("ERROR waited 60 seconds for " + what)


def interface(build):
    """A page and a file for the web server, as check.sh has them."""
    files = build / "ui"
    (files / "assets").mkdir(parents=True, exist_ok=True)
    (files / "index.html").write_text("<!doctype html><title>lab-ui</title>")
    (files / "assets/lab.js").write_text('console.log("lab-asset")')
    # the ETag and Last-Modified come from the file's time
    for file in ("index.html", "assets/lab.js"):
        os.utime(files / file, (1_700_000_000, 1_700_000_000))


def start(side, build, state, only_xg):
    environment = dict(os.environ, XG_LAB_PORT=str(PORTS[side]), XG_PASSIVE_DCC_PORTS="")
    if only_xg:
        environment["LAB_XG_ONLY"] = "1"
    subprocess.run([LAB / "run.sh", build, SCENARIO, state], env=environment, check=True, stdout=subprocess.DEVNULL)


def login():
    """A cookie of the .NET version: the other one has the same key and must take it."""
    _, headers, _ = ask("net", "POST", "/api/v1/login", LOGIN)
    return next(value.split(";")[0] for name, value in headers if name == "set-cookie")


def stored_values(path):
    """The GUIDs and the dates of a store, the dates as /api/v1 writes them."""
    values = {"00000000-0000-0000-0000-000000000000"}
    with contextlib.closing(sqlite3.connect(path)) as store:
        for table in ("server", "channel", "bot", "packet", "file", "search", "api_key"):
            values.update(guid for guid, in store.execute("SELECT guid FROM " + table))
        for table, columns in DATES.items():
            for row in store.execute("SELECT %s FROM %s" % (", ".join(columns), table)):
                for binary in row:
                    # two bits of kind, then 100 ns ticks since year 1
                    seconds, ticks = divmod(binary & ((1 << 62) - 1), 10_000_000)
                    date = (datetime(1, 1, 1) + timedelta(seconds=seconds)).isoformat()
                    values.add((date + ".%07d" % ticks).rstrip("0").rstrip(".") + "Z")
    return values


def header_time(line):
    try:
        return parsedate_to_datetime(line.removeprefix("date: ")).timestamp()
    except ValueError:
        # near nothing
        return float("nan")


def without_exceptions(answers, folders, stored):
    """Both answers as text, and the names of the exceptions they needed."""
    texts, used = [], []

    def replace(name, new):
        """An exception that both need in the same way changes nothing."""
        if new != texts and texts[0] != texts[1]:
            texts[:] = new
            if name not in used:
                used.append(name)

    def near(name, pattern, seconds):
        """Only values that are close: any other stays, and differs."""
        found = [pattern.findall(text) for text in texts]
        if found[0] != found[1] and len(found[0]) == len(found[1]):
            close = [not {a, b} & stored and abs(seconds(a) - seconds(b)) <= CLOCK for a, b in zip(*found)]
            marks = [iter(close), iter(close)]
            replace(name, [pattern.sub(lambda m, i=i: "{%s}" % name if next(marks[i]) else m[0], text) for i, text in enumerate(texts)])

    def new_ids(text):
        ids = {}
        return GUID.sub(lambda m: m[0] if m[0] in stored else ids.setdefault(m[0], "{id:%d}" % len(ids)), text)

    for status, headers, body in answers.values():
        # a length changes with what is excepted in the body, which is compared itself
        lines = sorted("%s: %s" % (name, "{right}" if (name, value) == ("content-length", str(len(body))) else value) for name, value in headers)
        texts.append("\n".join(["HTTP %d" % status, *lines, "", body.decode("utf-8", "backslashreplace")]))
    replace("folder", [text.replace(str(state), "{data}").replace(str(build), "{build}")
                       for text, (state, build) in zip(texts, folders)])
    replace("port", [re.sub(r"(?<![\d.])%d(?!\d)" % port, "{port}", text) for text, port in zip(texts, PORTS.values())])
    if VERSION.findall(texts[0]) != VERSION.findall(texts[1]):
        replace("version", [VERSION.sub("{version}", text) for text in texts])
    replace("id", [CONNECTION.sub("{connection}", new_ids(text)) for text in texts])
    near("date header", DATE_HEADER, header_time)
    near("time", TIME, lambda value: datetime.fromisoformat(value).timestamp())
    near("duration", DURATION, float)
    return texts, used


def readable(text):
    """JSON on many lines, for the difference; as it came if it is none."""
    head, _, body = text.partition("\n\n")
    try:
        body = json.dumps(json.loads(body), indent=1, ensure_ascii=False)
    except ValueError:
        pass
    return (head + "\n\n" + body).splitlines()


def difference(texts):
    lines = [readable(text) for text in texts]
    if lines[0] == lines[1]:
        # the same JSON, written in another way
        lines = [text.splitlines() for text in texts]
    return "\n".join(difflib.unified_diff(*lines, ".NET", "Rust", lineterm="", n=1))


def listed(file):
    lines = (line.strip() for line in (LAB / file).read_text().splitlines())
    return [line for line in lines if line and not line.startswith("#")]


def compare(builds, requests, pending, folder):
    states = {side: folder / side for side in PORTS}
    for build in builds.values():
        interface(build)
    start("net", builds["net"], states["net"], False)
    wait("the .NET version", lambda: ask("net", "GET", "/api/v1/auth")[0] == 200)
    cookie = login()
    wait("the packets", lambda: LAST_PACKET.encode() in ask("net", "GET", "/api/v1/packets?offline=true", None, cookie)[2])
    with open(states["net"] / "cmd", "a") as commands:
        commands.write("quit\n")
    wait("the .NET version to stop", lambda: subprocess.run(["pgrep", "-f", r"XgLab\.dll"], stdout=subprocess.DEVNULL).returncode == 1)

    stored = stored_values(states["net"] / "home/.config/XG/xgobjects.sqlite")
    states["rust"].mkdir()
    shutil.copytree(states["net"] / "home", states["rust"] / "home")
    for side in PORTS:
        start(side, builds[side], states[side], True)
    for side in PORTS:
        # every bot is back in the channel
        wait(side + " on the fake network", lambda: ask(side, "GET", "/api/v1/bots", None, cookie)[2].count(b'"connected":true') == 4)
    # until the task that runs every 5 seconds has run on both
    time.sleep(6)
    cookie = login()

    folders = [(states[side], builds[side]) for side in PORTS]
    names = {}
    for kind in ("servers", "channels", "bots"):
        for item in json.loads(ask("net", "GET", "/api/v1/" + kind, None, cookie)[2]):
            names[item["name"]] = item["guid"]

    wrong = 0
    for request in requests:
        method, path, *body = request.split(None, 2)
        path = re.sub(r"\{(.+?)\}", lambda found: names[found.group(1)], path)
        # what changes just between the two requests is the same a moment later
        for attempt in range(1, 2 if request in pending else 4):
            answers = {side: ask(side, method, path, body[0] if body else None, cookie) for side in PORTS}
            texts, used = without_exceptions(answers, folders, stored)
            statuses = {status for status, _, _ in answers.values()}
            if texts[0] == texts[1] or method != "GET" or len(statuses) > 1:
                break
            time.sleep(0.5)
        notes = ("; except: " + ", ".join(used) if used else "") + ("; at attempt %d" % attempt if attempt > 1 else "")
        same = texts[0] == texts[1]
        if same and request in pending:
            print("FAIL %s is the same on both%s: take it out of rust-pending.txt" % (request, notes))
        elif same:
            print("ok   %s%s" % (request, notes))
        else:
            print("%s %s%s\n%s" % ("todo" if request in pending else "FAIL", request, notes, difference(texts)))
        wrong += same == (request in pending)
    return wrong


def main():
    if len(sys.argv) < 3:
        raise SystemExit(__doc__)
    builds = {side: pathlib.Path(build).resolve() for side, build in zip(PORTS, sys.argv[1:3])}
    pending = [re.sub(r"\s+# .*", "", line) for line in listed("rust-pending.txt")]
    pending = [line for line in pending if not line.endswith(".sh")]
    if not (builds["rust"] / "XgLab.rust").exists():
        pending = []
    requests = listed("compare.txt")
    unknown = set(pending) - set(requests)
    if unknown:
        raise SystemExit("ERROR rust-pending.txt lists requests that compare.txt does not have: %s" % sorted(unknown))
    # no cleanup by `with`: the logs stay for a look when something fails
    folder = pathlib.Path(tempfile.mkdtemp())
    print("the logs are in %s" % folder, flush=True)
    try:
        wrong = compare(builds, sys.argv[3:] or requests, pending, folder)
    finally:
        subprocess.run([LAB / "stop.sh", folder / "net"])
    print("%d of the requests are not as expected" % wrong)
    sys.exit(1 if wrong else 0)


if __name__ == "__main__":
    main()
