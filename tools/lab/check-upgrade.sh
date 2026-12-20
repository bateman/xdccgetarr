#!/usr/bin/env bash
# The upgrade from XG 3.3, which keeps its objects in xgobjects.db4o, to 3.4,
# which imports them into xgobjects.sqlite at its first start.
#
#   tools/lab/check-upgrade.sh <db4o build dir> <xg build dir>
#
# The db4o build is the last commit before 3.4 (lab.yml builds it). On the
# network of check-compat.sh (scenarios/compat.json), in one data folder:
#  1. the db4o build collects state: the lab's server, channel and API key, two
#     bots and their ten packets, a saved search, a second (disabled) API key and
#     a SABnzbd job that downloads and completes;
#  2. it starts again with the network down, as 3.3 sees its data after a
#     restart, and answers v1 lists, Newznab (offline bots included, so that the
#     publish dates are the stored ones) and SABnzbd requests;
#  3. the new build starts on the folder with the network still down: it must
#     import (one log line with the counts), leave xgobjects.db4o byte for byte
#     as it was, keep xgobjects.sqlite and no temporary file, seed neither the
#     lab's server nor its key again, and give the same lists and the same
#     answers, byte for byte;
#  4. restarted with the network up: no second import, the answers of
#     check-compat.sh are the recorded ones (compat/), the packets keep their
#     GUIDs, a second XG on the folder stops at once, a change made now stays,
#     and the first statistics sample, five minutes after the start, counts the
#     bytes of a download, the bots online, the packets and the network;
#  5. the db4o build again (a rollback): its data as it left it, without that
#     change;
#  6. the new build again: it says that xgobjects.db4o changed after the import.
#
# Every run keeps the answers and the logs in $XG_UPGRADE_OUT (default: a new
# temporary folder).
set -euo pipefail
OLD="$(realpath "$1")"
NEW="$(realpath "$2")"
LAB="$(cd "$(dirname "$0")" && pwd)"
SCENARIO="$LAB/scenarios/compat.json"
STATE="$(realpath "$(mktemp -d)")"
OUT="$(realpath -m "${XG_UPGRADE_OUT:-$(mktemp -d)}")"
DATA="$STATE/home/.config/XG"
K="${XG_LAB_API_KEY:-0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b}"
U="http://127.0.0.1:15556"
N="$U/newznab/api"
S="$U/sabnzbd/api"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
export XG_CATEGORY_FOLDERS=tv
unset XG_DB_IMPORT XG_COMPAT_SILENT_BOT_SECONDS
rm -rf "$OUT"
mkdir -p "$OUT"
trap 'cp "$STATE"/xg.log* "$STATE/irc.log" "$OUT/" 2>/dev/null || true; "$LAB/stop.sh" "$STATE"' EXIT

fail() {
	echo "FAIL $*"
	tail -30 "$STATE/xg.log" 2>/dev/null || true
	exit 1
}

ready() {
	for i in $(seq 1 60); do
		curl -sS -m 2 -o /dev/null "$S?mode=version" 2>/dev/null && return 0
		sleep 1
	done
	return 1
}

start_irc() {
	python3 -u "$LAB/fakeirc.py" "$SCENARIO" >>"$STATE/irc.log" 2>&1 &
	echo $! >"$STATE/irc.pid"
	sleep 1
}

stop_irc() {
	kill "$(cat "$STATE/irc.pid")"
	sleep 1
}

# start_xg <build>: XG alone, the network as it is
start_xg() {
	LAB_XG_ONLY=1 "$LAB/run.sh" "$1" "$SCENARIO" "$STATE" >/dev/null
	ready || fail "XG $(cat "$1/REVISION") did not start"
	login
}

# stops XG the way a container stop does, so that it writes what it has
stop_xg() {
	echo quit >>"$STATE/cmd"
	for i in $(seq 1 60); do
		pgrep -f XgLab.exe >/dev/null || return 0
		sleep 1
	done
	fail "XG did not stop"
}

login() {
	cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -d '{"password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f]*\);.*/\1/p')
	[[ -n "$cookie" ]] || fail "no v1 login cookie"
}

v1() {
	local path="$1"
	shift
	curl -sS -m 10 -b "xg.password=$cookie" -H "X-Requested-With: lab" "$@" "$U/api/v1/$path"
}

# lists <dir>: what the web API v1 lists, kept for a comparison
lists() {
	mkdir -p "$1"
	for list in servers channels bots searches apikeys files "packets?offline=true&pageSize=500" "history?pageSize=100"; do
		v1 "$list" >"$1/${list%%\?*}.json"
	done
}

# ask <api> <name> <curl arguments>: one request, kept in $RAW as check-compat.sh keeps it
ask() {
	local api="$1" name="$2"
	shift 2
	n=$((n + 1))
	ANSWER="$RAW/$(printf %03d "$n")"
	printf '%s/%s\n' "$api" "$name" >"$ANSWER.request"
	: >"$ANSWER.body"
	curl -sS -m 90 -H 'Expect:' -D "$ANSWER.headers" -o "$ANSWER.body" -w '%{method} %{url_effective}\n' "$@" >>"$ANSWER.request" \
		|| fail "$api $name: no answer"
	printf '\n' >>"$ANSWER.request"
}

# the download link of the item titled $2 in the Newznab answer $1
link() {
	python3 - "$1" "$2" <<'PY'
import sys, xml.etree.ElementTree as ET
links = [i.findtext("link") for i in ET.parse(sys.argv[1]).getroot().iter("item") if i.findtext("title") == sys.argv[2]]
print(links[0] if links else "")
PY
}

sab_history() {
	curl -sS -m 10 "$S?mode=history&apikey=$K&output=json"
}

# the requests of phases 2 and 3: stored state only, the bots offline
offline_asks() {
	RAW="$1"
	n=0
	mkdir -p "$RAW"
	ask newznab search-offline "$N?t=search&q=compat&offline=1&apikey=$K"
	ask newznab rss-offline "$N?t=search&cat=2000,5000&extended=1&offline=1&apikey=$K&offset=0&limit=100"
	ask newznab tvsearch-offline "$N?t=tvsearch&q=Compat%20Show&season=1&ep=1&cat=5000&extended=1&offline=1&apikey=$K"
	ask newznab get "$good"
	ask sabnzbd history "$S?mode=history&start=0&limit=60&apikey=$K&output=json"
	ask sabnzbd queue-empty "$S?mode=queue&start=0&limit=0&apikey=$K&output=json"
}

# the files of the data folder, but the logs and downloads
data_files() {
	(cd "$DATA" && find . -maxdepth 1 -type f ! -name '*.log' -printf '%f\n' | sort | tr '\n' ' ')
}

count_log() {
	grep -c "$1" "$STATE/xg.log" || true
}

# --- 1. the db4o build collects state ---
"$LAB/run.sh" "$OLD" "$SCENARIO" "$STATE" >/dev/null
if ! ready; then
	# the first start of a db4o build can crash creating xgsnapshots.db, the second works
	"$LAB/stop.sh" "$STATE"
	"$LAB/run.sh" "$OLD" "$SCENARIO" "$STATE" >/dev/null
	ready || fail "the db4o build did not start"
fi
login
for i in $(seq 1 90); do
	v1 "packets?offline=true&pageSize=500" >"$OUT/packets.json" || true
	grep -q '"Compat.Silent.S01E01.720p.mkv"' "$OUT/packets.json" && break
	sleep 1
done
grep -q '"Compat.Silent.S01E01.720p.mkv"' "$OUT/packets.json" || fail "the bots did not announce their packets"
v1 searches -H 'Content-Type: application/json' -d '{"name":"Compat Show"}' >/dev/null
v1 apikeys -H 'Content-Type: application/json' -d '{"name":"sonarr"}' >/dev/null
curl -sS -m 10 -o "$OUT/rss.xml" "$N?t=search&cat=2000,5000&extended=1&apikey=$K&offset=0&limit=100"
good=$(link "$OUT/rss.xml" "Compat.Show.S01E01.720p.mkv")
second=$(link "$OUT/rss.xml" "Compat.Show.S01E02.720p.mkv")
[[ -n $good && -n $second ]] || fail "download links missing from the RSS feed"
curl -sS -m 10 -o "$OUT/good.nzb" "$good"
curl -sS -m 10 -o /dev/null -F "name=@$OUT/good.nzb;type=application/x-nzb;filename=Compat.Show.S01E01.720p.mkv.nzb" "$S?mode=addfile&cat=tv&priority=-100&apikey=$K&output=json"
for i in $(seq 1 90); do
	sab_history | grep -q '"status":"Completed"' && break
	sleep 1
done
sab_history | grep -q '"status":"Completed"' || fail "Compat.Show.S01E01.720p.mkv did not download: $(sab_history)"
stop_xg
echo "ok   the db4o build collected servers, channels, bots, packets, a search, two API keys and a completed SABnzbd job"

# --- 2. what 3.3 sees after a restart ---
stop_irc
start_xg "$OLD"
offline_asks "$OUT/db4o/raw"
lists "$OUT/db4o"
stop_xg
[[ -f "$DATA/xgobjects.db4o" && ! -f "$DATA/xgobjects.sqlite" ]] || fail "the db4o build keeps $(data_files)"
db4o_sum=$(sha256sum <"$DATA/xgobjects.db4o")

# --- 3. the first start of the new build: the import ---
start_xg "$NEW"
lists "$OUT/import"
offline_asks "$OUT/import/raw"
imported=$(grep "imported into xgobjects.sqlite" "$STATE/xg.log" || true)
[[ $(count_log "imported into xgobjects.sqlite") == 1 ]] || fail "no import in the log"
echo "     $imported"
expected=$(python3 - "$OUT/db4o" <<'PY'
import json, os, sys
d = sys.argv[1]
def load(name):
    data = json.load(open(os.path.join(d, name + ".json"), encoding="utf-8"))
    return data["records"] if isinstance(data, dict) else data
print("%d server, %d channel, %d bot, %d packet, %d file, %d search, %d api_key" % tuple(len(load(n)) for n in
      ("servers", "channels", "bots", "packets", "files", "searches", "apikeys")))
PY
)
[[ $imported == *": $expected in "* ]] || fail "the import counted something else than the db4o build listed: $expected"
[[ $(count_log "LAB seeded") == 0 ]] || fail "the lab server was seeded again: the import lost it"
[[ $(sha256sum <"$DATA/xgobjects.db4o") == "$db4o_sum" ]] || fail "xgobjects.db4o changed"
[[ ! -e "$DATA/xgobjects.sqlite.importing" && -f "$DATA/xgobjects.sqlite" && -f "$DATA/xg.lock" ]] || fail "the data folder has $(data_files)"
# the same lists, but for what runs and is not stored (a connection, a download's speed)
python3 - "$OUT/db4o" "$OUT/import" <<'PY' || fail "the web API v1 lists differ after the import (above)"
import json, os, sys
RUNTIME = {"connected", "errorCode", "state", "queuePosition", "queueTime", "speed", "hasNetworkProblems",
           "offersPassiveDccOnly", "downloading", "progress", "timeMissing"}
def rows(d, name):
    data = json.load(open(os.path.join(d, name + ".json"), encoding="utf-8"))
    records = data["records"] if isinstance(data, dict) else data
    return [{k: v for k, v in r.items() if k not in RUNTIME} for r in records]
def same_fields(before, after):
    # fields the db4o build does not have yet (added to the API since, e.g. messageAfterConnect) are left out
    return [json.dumps({k: v for k, v in a.items() if k in b}, sort_keys=True) for b, a in zip(before, after)]
bad = False
for name in ("servers", "channels", "bots", "packets", "files", "searches", "apikeys", "history"):
    before, after = rows(sys.argv[1], name), rows(sys.argv[2], name)
    after = same_fields(before, after) if len(before) == len(after) else [json.dumps(a, sort_keys=True) for a in after]
    before = [json.dumps(b, sort_keys=True) for b in before]
    if before != after:
        bad = True
        print("%s before:\n  %s\nafter:\n  %s" % (name, "\n  ".join(before), "\n  ".join(after)))
sys.exit(1 if bad else 0)
PY
for body in "$OUT/db4o/raw"/*.body; do
	name=$(head -1 "${body%.body}.request")
	cmp -s "$body" "$OUT/import/raw/$(basename "$body")" || { diff "$body" "$OUT/import/raw/$(basename "$body")" | head -20; fail "$name answers differently after the import"; }
	[[ $(head -1 "${body%.body}.headers") == $(head -1 "$OUT/import/raw/$(basename "${body%.body}").headers") ]] || fail "$name: another status after the import"
done
stop_xg
echo "ok   the new build imported xgobjects.db4o once, left it as it was, and lists and answers the same, publish dates included"

# --- 4. restarted, with the network up ---
start_irc
started=$(date +%s)
start_xg "$NEW"
[[ $(count_log "imported into xgobjects.sqlite") == 0 ]] || fail "a restart imported again"
for i in $(seq 1 60); do
	[[ $(v1 bots | grep -o '"connected":true' | wc -l) == 2 ]] && break
	sleep 1
done
[[ $(v1 bots | grep -o '"connected":true' | wc -l) == 2 ]] || fail "the bots are not online: $(v1 bots)"
# and announce their ten packets again, 2 s apart, a second after the join
sleep 25
v1 "packets?offline=true&pageSize=500" >"$OUT/packets.json"
python3 - "$OUT/db4o/packets.json" "$OUT/packets.json" <<'PY' || fail "the packets have other GUIDs once the bots announce them again"
import json, sys
guids = [sorted((r["botName"], r["id"], r["guid"]) for r in json.load(open(p, encoding="utf-8"))["records"]) for p in sys.argv[1:3]]
sys.exit(0 if guids[0] == guids[1] else 1)
PY
RAW="$OUT/compat/raw"
n=0
mkdir -p "$RAW"
for name in caps rss-search rss-tvsearch rss-movie search search-no-category search-accent tvsearch-episode tvsearch-episode-2x02 \
	tvsearch-season tvsearch-nothing movie movie-excluded-word page-1 page-2 page-past-end; do
	url=$(sed -n 's/^GET \/newznab\/api?\(.*\)/\1/p' "$LAB/compat/newznab/$name.txt" | sed "s/{apikey}/$K/")
	ask newznab "$name" "$N?$url"
done
cafe=$(link "$RAW/002.body" "Tom.&.Jerry's.Café.2019.720p.mkv")
ask newznab get "$good"
ask newznab get-non-ascii "$cafe"
ask sabnzbd version "$S?mode=version&output=json"
ask sabnzbd history "$S?mode=history&start=0&limit=60&apikey=$K&output=json"
ask sabnzbd queue-empty "$S?mode=queue&start=0&limit=0&apikey=$K&output=json"
python3 "$LAB/compat-clean.py" "$RAW" "$OUT/compat/answers" "$STATE" "$K" "$U" "$OUT/packets.json"
for answer in "$OUT/compat/answers"/*/*.txt; do
	recorded="$LAB/compat/${answer#"$OUT/compat/answers/"}"
	diff -u "$recorded" "$answer" || fail "${answer#"$OUT/compat/answers/"} is not the recorded answer (diff above)"
done
echo "ok   restarted without importing again: the $n answers of check-compat.sh are the recorded ones, the packets keep their GUIDs"

# a second XG on the same folder stops before it opens anything
second_log="$OUT/second-xg.log"
set +e
(cd "$NEW" && HOME="$STATE/home" XDG_CONFIG_HOME="$STATE/home/.config" timeout 60 mono XgLab.exe 127.0.0.1 16667 "#lab" "$K" 15557 </dev/null >"$second_log" 2>&1)
code=$?
set -e
[[ $code != 0 && $code != 124 ]] || fail "a second XG on the same folder did not stop (exit $code): $(tail -5 "$second_log")"
grep -q "another XG is running on" "$second_log" || fail "the second XG gave another reason: $(tail -5 "$second_log")"
ready || fail "the first XG went away"
echo "ok   a second XG on the same folder stops at once (exit $code)"

# a change after the import, and a download for the statistics sample
v1 searches -H 'Content-Type: application/json' -d '{"name":"after the import"}' >/dev/null
curl -sS -m 10 -o "$OUT/second.nzb" "$second"
curl -sS -m 10 -o /dev/null -F "name=@$OUT/second.nzb;type=application/x-nzb;filename=Compat.Show.S01E02.720p.mkv.nzb" "$S?mode=addfile&cat=tv&priority=-100&apikey=$K&output=json"
for i in $(seq 1 90); do
	[[ $(sab_history | grep -o '"status":"Completed"' | wc -l) == 2 ]] && break
	sleep 1
done
[[ $(sab_history | grep -o '"status":"Completed"' | wc -l) == 2 ]] || fail "Compat.Show.S01E02.720p.mkv did not download: $(sab_history)"
# the first sample comes five minutes after the start
until python3 - "$DATA/xgobjects.sqlite" <<'PY'
import sqlite3, sys
db = sqlite3.connect("file:%s?mode=ro" % sys.argv[1], uri=True)
sys.exit(0 if db.execute("SELECT COUNT(*) FROM snapshot").fetchone()[0] > 0 else 1)
PY
do
	(( $(date +%s) - started < 420 )) || fail "no statistics sample 7 minutes after the start"
	sleep 10
done
python3 - "$DATA/xgobjects.sqlite" <<'PY' || fail "the statistics sample is not what XG had"
import sqlite3, sys
db = sqlite3.connect("file:%s?mode=ro" % sys.argv[1], uri=True)
sample = db.execute("SELECT id, time, bytes_received, bots_online, packets FROM snapshot").fetchone()
networks = db.execute("SELECT s.name, n.connected FROM snapshot_network n JOIN snapshot_server s ON s.id = n.server WHERE n.snapshot_id = ?", (sample[0],)).fetchall()
print("     sample: time %d, %d bytes received, %d bots online, %d packets, networks %s" % (sample[1], sample[2], sample[3], sample[4], networks))
# the download of phase 4 (1 MB) and the XDCC lists, if any; both bots; every packet; the lab's network
sys.exit(0 if sample[2] >= 1048576 and sample[3] == 2 and sample[4] == 10 and networks == [("127.0.0.1", 1)] else 1)
PY
stop_xg
echo "ok   the first statistics sample counts the download, both bots, the 10 packets and the connected network"

# --- 5. a rollback: the db4o build on its untouched data ---
start_xg "$OLD"
v1 searches >"$OUT/rollback-searches.json"
grep -q '"Compat Show"' "$OUT/rollback-searches.json" || fail "the db4o build lost its search after the rollback"
! grep -q '"after the import"' "$OUT/rollback-searches.json" || fail "the db4o build has a search made after the import"
[[ $(v1 "packets?offline=true&pageSize=500" | grep -o '"guid"' | wc -l) == 10 ]] || fail "the db4o build lost packets after the rollback"
stop_xg
echo "ok   a rollback to the db4o build starts on its data as it left it, without what changed after the import"

# --- 6. the new build after the rollback ---
start_xg "$NEW"
[[ $(count_log "xgobjects.db4o changed after it was imported") == 1 ]] || fail "the new build did not say that xgobjects.db4o changed"
v1 searches | grep -q '"after the import"' || fail "the new build lost what changed after the import"
stop_xg
echo "ok   back on the new build: its data, and a warning that xgobjects.db4o changed after the import"
