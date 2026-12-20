#!/usr/bin/env python3
# The answers of the Newznab and SABnzbd APIs that check-compat.sh and
# check-upgrade.sh keep, without what changes from run to run: packet GUIDs
# become {packet:BOT#PACK}, job ids {job:N} in the order they first appear, the
# API key {apikey}, the state folder {state}, publish dates {date}, the finish
# and download times of the history {unixtime} and {seconds}.
#
#   compat-clean.py <raw dir> <answers dir> <state dir> <api key> <base url> <packets.json>
#
# <raw dir> holds NNN.request (api/name, method and URL, multipart form),
# NNN.headers and NNN.body for every request; <answers dir> gets <api>/<name>.txt.
import json, os, re, sys
raw, answers, state, key, base, packets = sys.argv[1:7]
packet = {r["guid"]: "{packet:%s#%d}" % (r["botName"], r["id"]) for r in json.load(open(packets, encoding="utf-8"))["records"]}
jobs = {}
GUID = re.compile(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")
JOB = re.compile(r"XG_[0-9a-f]{32}")
DATE = re.compile(r"(Mon|Tue|Wed|Thu|Fri|Sat|Sun), [0-3][0-9] (Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec) [0-9]{4} [0-2][0-9]:[0-5][0-9]:[0-5][0-9] \+0000")
# what Prowlarr, Sonarr and Radarr read of the headers
KEEP = ("Content-Type", "Content-Disposition", "Content-Encoding", "Location", "Retry-After", "Set-Cookie")

def clean(text):
    text = text.replace(key, "{apikey}").replace(state, "{state}")
    text = GUID.sub(lambda m: packet.get(m.group(0), m.group(0)), text)
    text = JOB.sub(lambda m: jobs.setdefault(m.group(0), "{job:%d}" % (len(jobs) + 1)), text)
    text = DATE.sub("{date}", text)
    text = re.sub(r'"completed":[1-9][0-9]*', '"completed":{unixtime}', text)
    return re.sub(r'"download_time":[0-9]+', '"download_time":{seconds}', text)

def escape(value):
    return "".join(c if " " <= c < "\x7f" else "\\x%02x" % ord(c) for c in value)

for request in sorted(f for f in os.listdir(raw) if f.endswith(".request")):
    stem = os.path.join(raw, request[:-len(".request")])
    name, call, form = open(stem + ".request", encoding="utf-8").read().split("\n")[:3]
    method, _, url = call.partition(" ")
    # the last response, curl also writes interim ones
    blocks = [b for b in open(stem + ".headers", "rb").read().decode("latin-1").split("\r\n\r\n") if b.strip()]
    lines = blocks[-1].split("\r\n")
    head = [method + " " + url.replace(base, "", 1) + (" [" + form + "]" if form else ""), "HTTP " + lines[0].split(" ")[1]]
    found = {}
    for line in lines[1:]:
        field, _, value = line.partition(":")
        for keep in KEEP:
            if field.strip().lower() == keep.lower():
                found.setdefault(keep, []).append(escape(value.strip()))
    head += [k + ": " + v for k in KEEP for v in found.get(k, [])]
    body = open(stem + ".body", "rb").read().decode("utf-8", "surrogateescape")
    path = os.path.join(answers, name + ".txt")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(clean("\n".join(head) + "\n\n" + body + "\n").encode("utf-8", "surrogateescape"))
