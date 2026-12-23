#!/usr/bin/env bash
# The same file grabbed from two bots through the SABnzbd API, as Sonarr does when
# two of its searches find it.
#
#   tools/lab/check-duplicate.sh <xg build dir>
#
# Expected: a second grab while the first bot sends the file gets the id of the first
# job, in another category a job of its own; the second bot is never asked and nothing
# fails. When the first bot fails, the second one is asked and the same job completes.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(realpath "$(mktemp -d)")"
K="${XG_LAB_API_KEY:-0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b}"
U="http://127.0.0.1:15556"
N="$U/newznab/api"
S="$U/sabnzbd/api"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
# how often XG looks after its jobs is a quarter of it
export XG_COMPAT_SILENT_BOT_SECONDS=60
SHOW="Twice.Show.S01E01.720p.mkv"
MOVIE="Twice.Movie.2014.1080p.mkv"
trap 'status=$?; [[ $status -ne 0 ]] && tail -n 80 "$STATE/xg.log"; "$LAB/stop.sh" "$STATE"' EXIT
fail() { echo "FAIL: $*"; exit 1; }
ok() { echo "ok   $*"; }

# the download link of the item that bot $1 has
link() {
	curl -sS -m 90 "$N?t=search&q=twice&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
print(next((i.findtext("link") for i in ET.parse(sys.stdin).getroot().iter("item") if "from " + sys.argv[1] + " " in i.findtext("description")), ""))' "$1"
}

# addfile of the item of bot $1, in category $2; prints the job id
add() {
	curl -sS -m 10 -o "$STATE/$1.nzb" "$(link "$1")"
	curl -sS -m 10 -F "name=@$STATE/$1.nzb;type=application/x-nzb;filename=$1.nzb" "$S?mode=addfile&cat=$2&priority=-100&apikey=$K&output=json" \
		| python3 -c 'import sys, json; print(json.load(sys.stdin)["nzo_ids"][0])'
}

# "status fail_message" of job $1 in the history
status() {
	curl -sS -m 10 "$S?mode=history&apikey=$K&output=json" | python3 -c '
import sys, json
print(next((s["status"] + " " + s["fail_message"] for s in json.load(sys.stdin)["history"]["slots"] if s["nzo_id"] == sys.argv[1]), ""))' "$1"
}

completed() {
	for i in $(seq 1 60); do
		case "$(status "$1")" in Completed*) return 0 ;; Failed*) return 1 ;; esac
		sleep 1
	done
	return 1
}

# waits for the event $1 of bot $2 on the fake network
event() {
	for i in $(seq 1 30); do
		grep -q "\"bot\": \"$2\".*\"event\": \"$1\"" "$STATE/irc.log" && return 0
		sleep 0.5
	done
	return 1
}

"$LAB/run.sh" "$XG" "$LAB/scenarios/duplicate.json" "$STATE" >/dev/null
for i in $(seq 1 60); do
	[[ -n $(link LAB-DUP-A 2>/dev/null) && -n $(link LAB-DUP-D 2>/dev/null) ]] && break
	sleep 1
done
[[ -n $(link LAB-DUP-D) ]] || fail "the bots did not announce their packets"

first=$(add LAB-DUP-A tv)
event bot_connected LAB-DUP-A || fail "bot A does not send the file"
second=$(add LAB-DUP-B tv)
other=$(add LAB-DUP-B xg)
[[ $second == "$first" ]] || fail "the second grab got $second, not the first job $first"
[[ $other != "$first" ]] || fail "the grab in another category got a job its client does not see"
ok "a second grab of the file gets the first job, in another category its own"
completed "$first" || fail "the job: $(status "$first")"
completed "$other" || fail "the job of the other category: $(status "$other")"
! grep '"target": "LAB-DUP-B"' "$STATE/irc.log" | grep -qi "xdcc send" || fail "bot B was asked too"
ok "both jobs completed with one transfer, bot B was never asked"

first=$(add LAB-DUP-C movies)
second=$(add LAB-DUP-D movies)
[[ $second == "$first" ]] || fail "the second grab got $second, not the first job $first"
completed "$first" || fail "the job whose first bot refuses: $(status "$first")"
event bot_sent LAB-DUP-D || fail "bot D did not send the file"
ok "bot C failed, the same job completed from bot D"

python3 - "$LAB" "$STATE/home/.config/XG/dl" "$SHOW" 3145728 "$MOVIE" 2097152 <<'PY'
import os, sys
sys.path.insert(0, sys.argv[1])
from fakeirc import file_bytes
for name, size in ((sys.argv[3], int(sys.argv[4])), (sys.argv[5], int(sys.argv[6]))):
    if open(os.path.join(sys.argv[2], name), "rb").read() != file_bytes(name, size):
        sys.exit("FAIL: %s differs from what the bots have" % name)
if len(os.listdir(sys.argv[2])) != 2:
    sys.exit("FAIL: more than the two files: %s" % os.listdir(sys.argv[2]))
print("ok   two files, byte-identical")
PY
! grep -q "Fail() " "$STATE/xg.log" || fail "a job failed: $(grep "Fail() " "$STATE/xg.log")"
ok "no job failed"
