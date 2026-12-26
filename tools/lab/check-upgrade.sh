#!/usr/bin/env bash
# The upgrade to this build, which no longer reads 3.3's xgobjects.db4o, from
# 3.4, the release that imports it into xgobjects.sqlite: 3.3 goes through 3.4.
#
#   tools/lab/check-upgrade.sh <3.4 build dir> <xg build dir>
#
# The 3.4 build is the release the new build's FATAL names (lab.yml builds it).
#  1. the new build on a folder with only xgobjects.db4o (3.3's data, never
#     imported): it stops with a FATAL that names 3.4, writes no xgobjects.sqlite
#     and leaves the file as it was.
# Then, on the network of check-compat.sh (scenarios/compat.json), in one data
# folder:
#  2. 3.4 collects state: the lab's server, channel and API key, two bots and
#     their ten packets, a saved search, a second (disabled) API key and a
#     SABnzbd job that downloads and completes;
#  3. it starts again with the network down and answers v1 lists, Newznab
#     (offline bots included, so that the publish dates are the stored ones) and
#     SABnzbd requests;
#  4. the new build starts on the folder, with an xgobjects.db4o put next to
#     xgobjects.sqlite, the network still down: it must seed
#     neither the lab's server nor its key again, warn once that the xgobjects.db4o
#     next to it was never imported (3.4 started the store empty) and leave it as it is, and give the same lists and the same
#     answers, byte for byte, but for the categories of the RSS feed;
#  5. restarted with the network up: the answers of check-compat.sh are the
#     recorded ones (compat/), the packets keep their GUIDs, a second XG on the
#     folder stops at once, a change made now stays, and the first statistics
#     sample, five minutes after the start, counts the bytes of a download, the
#     bots online, the packets and the network;
#  6. 3.4 again (a rollback): it starts on xgobjects.sqlite, with that change,
#     once the password is back in plain text in xg.config (the new build keeps
#     its hash only).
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
# 3.4 reads XG_DB_IMPORT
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
		pgrep -f "XgLab\.(exe|dll|rust)" >/dev/null || return 0
		sleep 1
	done
	fail "XG did not stop"
}

login() {
	cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p')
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

# the status code of a response kept by ask
status() {
	head -1 "$1" | tr -d '\r' | awk '{print $2}'
}

count_log() {
	grep -c "$1" "$STATE/xg.log" || true
}

# lab_xg <home> <log>: the new build's XgLab alone on <home>, on its own
# ports, for a minute at most; its exit code in $code
lab_xg() {
	set +e
	local launch=(mono XgLab.exe)
	[[ -f "$NEW/XgLab.dll" ]] && launch=(dotnet XgLab.dll)
	[[ -f "$NEW/XgLab.rust" ]] && launch=(./XgLab.rust)
	(cd "$NEW" && HOME="$1" XDG_CONFIG_HOME="$1/.config" timeout 60 "${launch[@]}" 127.0.0.1 16667 "#lab" "$K" 15557 </dev/null >"$2" 2>&1)
	code=$?
	set -e
}

# --- 1. 3.3's data alone: the new build stops and names 3.4 ---
only="$STATE/db4o-only/.config/XG"
mkdir -p "$only"
head -c 65536 /dev/urandom >"$only/xgobjects.db4o"
only_sum=$(sha256sum <"$only/xgobjects.db4o")
lab_xg "$STATE/db4o-only" "$OUT/db4o-only.log"
[[ $code != 0 && $code != 124 ]] || fail "the new build did not stop on xgobjects.db4o alone (exit $code): $(tail -5 "$OUT/db4o-only.log")"
grep -q "FATAL.*xgobjects.db4o is the data of XG 3.3, which this version no longer reads: start XG 3.4.0.0 (image any ghcr.io/bateman/xdccgetarr:3.4.0.0-" "$OUT/db4o-only.log" \
	|| fail "the new build gave another reason: $(grep -m1 FATAL "$OUT/db4o-only.log")"
[[ ! -e "$only/xgobjects.sqlite" ]] || fail "the new build wrote xgobjects.sqlite next to xgobjects.db4o"
[[ $(sha256sum <"$only/xgobjects.db4o") == "$only_sum" ]] || fail "xgobjects.db4o changed"
echo "ok   on xgobjects.db4o alone the new build stops (exit $code) and says to $(grep -m1 -o 'start XG 3.4.0.0 (image [^)]*)' "$OUT/db4o-only.log") first"

# --- 2. 3.4 collects state ---
"$LAB/run.sh" "$OLD" "$SCENARIO" "$STATE" >/dev/null
ready || fail "XG $(cat "$OLD/REVISION") did not start"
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
echo "ok   3.4 collected servers, channels, bots, packets, a search, two API keys and a completed SABnzbd job"

# --- 3. what 3.4 answers after a restart ---
stop_irc
start_xg "$OLD"
offline_asks "$OUT/3.4/raw"
lists "$OUT/3.4"
stop_xg
[[ -f "$DATA/xgobjects.sqlite" && ! -e "$DATA/xgobjects.db4o" ]] || fail "3.4 keeps $(data_files)"

# --- 4. the first start of the new build ---
# what 3.4 leaves after its import: 3.3's file next to xgobjects.sqlite
echo "3.3's data" >"$DATA/xgobjects.db4o"
db4o_sum=$(sha256sum <"$DATA/xgobjects.db4o")
start_xg "$NEW"
lists "$OUT/upgrade"
offline_asks "$OUT/upgrade/raw"
[[ $(count_log "LAB seeded") == 0 ]] || fail "the lab server was seeded again: the new build lost it"
# 3.4 started this store empty, so the xgobjects.db4o put next to it was never imported: XG must
# warn so, and never say that it can be deleted
[[ $(count_log "xgobjects.db4o was never imported into xgobjects.sqlite, which XG started empty") == 1 ]] || fail "the new build did not warn once that xgobjects.db4o was never imported"
[[ $(count_log "it can be deleted") == 0 ]] || fail "the new build said that an xgobjects.db4o it never imported can be deleted"
[[ $(sha256sum <"$DATA/xgobjects.db4o") == "$db4o_sum" ]] || fail "xgobjects.db4o changed"
# the same lists, but for what runs and is not stored (a connection, a download's speed)
python3 - "$OUT/3.4" "$OUT/upgrade" <<'PY' || fail "the web API v1 lists differ after the upgrade (above)"
import json, os, sys
RUNTIME = {"connected", "errorCode", "state", "queuePosition", "queueTime", "speed", "hasNetworkProblems",
           "offersPassiveDccOnly", "downloading", "progress", "timeMissing"}
def rows(d, name):
    data = json.load(open(os.path.join(d, name + ".json"), encoding="utf-8"))
    records = data["records"] if isinstance(data, dict) else data
    return [{k: v for k, v in r.items() if k not in RUNTIME} for r in records]
def same_fields(before, after):
    # fields 3.4 does not have yet (added to the API since) are left out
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
for body in "$OUT/3.4/raw"/*.body; do
	name=$(head -1 "${body%.body}.request")
	before="$body" after="$OUT/upgrade/raw/$(basename "$body")"
	if [[ $name == newznab/rss-offline ]]; then
		# 3.4 gives an item every category of the request, 4.0 the one its name tells
		grep -v 'name="category"' "$before" >"$OUT/rss-before" && grep -v 'name="category"' "$after" >"$OUT/rss-after"
		before="$OUT/rss-before" after="$OUT/rss-after"
	fi
	cmp -s "$before" "$after" || { diff "$before" "$after" | head -20; fail "$name answers differently after the upgrade"; }
	# the status code: Nowin (3.4) sends no reason phrase, Kestrel does
	[[ $(status "${body%.body}.headers") == $(status "$OUT/upgrade/raw/$(basename "${body%.body}").headers") ]] || fail "$name: another status after the upgrade"
done
stop_xg
echo "ok   the new build starts on 3.4's xgobjects.sqlite, warns once that the xgobjects.db4o next to it was never imported and leaves it, and lists and answers the same, publish dates included"

# --- 5. restarted, with the network up ---
start_irc
started=$(date +%s)
start_xg "$NEW"
for i in $(seq 1 60); do
	[[ $(v1 bots | grep -o '"connected":true' | wc -l) == 2 ]] && break
	sleep 1
done
[[ $(v1 bots | grep -o '"connected":true' | wc -l) == 2 ]] || fail "the bots are not online: $(v1 bots)"
# and announce their ten packets again, 2 s apart, a second after the join
sleep 25
v1 "packets?offline=true&pageSize=500" >"$OUT/packets.json"
python3 - "$OUT/3.4/packets.json" "$OUT/packets.json" <<'PY' || fail "the packets have other GUIDs once the bots announce them again"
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
echo "ok   restarted: the $n answers of check-compat.sh are the recorded ones, the packets keep their GUIDs"

# a second XG on the same folder stops before it opens anything
second_log="$OUT/second-xg.log"
lab_xg "$STATE/home" "$second_log"
[[ $code != 0 && $code != 124 ]] || fail "a second XG on the same folder did not stop (exit $code): $(tail -5 "$second_log")"
grep -q "another XG is running on" "$second_log" || fail "the second XG gave another reason: $(tail -5 "$second_log")"
ready || fail "the first XG went away"
echo "ok   a second XG on the same folder stops at once (exit $code)"

# a change after the upgrade, and a download for the statistics sample
v1 searches -H 'Content-Type: application/json' -d '{"name":"after the upgrade"}' >/dev/null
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

# --- 6. a rollback: 3.4 on what the new build wrote ---
# 3.4 would take the hash of the web password for the password itself: as docs/upgrading.md says,
# the password goes back into Password in plain text first, PasswordSalt emptied
grep -q '<setting name="PasswordSalt" serializeAs="String">' "$DATA/xg.config" || fail "no hash of the web password in xg.config"
grep -q 'xgisgreat' "$DATA/xg.config" && fail "xg.config holds the web password in plain text"
python3 - "$DATA/xg.config" <<'PY' || fail "can not put the password back into xg.config"
import sys, xml.etree.ElementTree as ET
tree = ET.parse(sys.argv[1])
tree.getroot().find(".//setting[@name='Password']/value").text = "xgisgreat"
tree.getroot().find(".//setting[@name='PasswordSalt']/value").text = None
tree.write(sys.argv[1], encoding="utf-8", xml_declaration=True)
PY
start_xg "$OLD"
v1 searches >"$OUT/rollback-searches.json"
grep -q '"Compat Show"' "$OUT/rollback-searches.json" || fail "3.4 lost its own search after the rollback"
grep -q '"after the upgrade"' "$OUT/rollback-searches.json" || fail "3.4 does not have the search made after the upgrade"
[[ $(v1 "packets?offline=true&pageSize=500" | grep -o '"guid"' | wc -l) == 10 ]] || fail "3.4 lost packets after the rollback"
stop_xg
echo "ok   a rollback to 3.4 starts on xgobjects.sqlite, with what changed after the upgrade"
