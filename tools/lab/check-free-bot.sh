#!/usr/bin/env bash
# The jobs of the *arr apps go to a free bot with the same file.
#
#   tools/lab/check-free-bot.sh <xg build dir>
#
# Expected: of two episodes grabbed from one bot the second comes from another bot; a
# bot that keeps XG in its queue is left for a free one, never both at once; a part from
# the first bot goes on, or starts again when the new bot's file differs; the history
# names the bot that sent the file; a download started by hand stays on its bot.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(realpath "$(mktemp -d)")"
K="${XG_LAB_API_KEY:-0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b}"
U="http://127.0.0.1:15556"
S="$U/sabnzbd/api"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
# a third of it is the time before another bot is asked, a quarter how often XG looks
export XG_COMPAT_SILENT_BOT_SECONDS=60
trap 'status=$?; [[ $status -ne 0 ]] && { tail -n 120 "$STATE/xg.log"; grep "\"bot_" "$STATE/irc.log" | tail -n 60; } || true; "$LAB/stop.sh" "$STATE"' EXIT
fail() { echo "FAIL: $*"; exit 1; }
ok() { echo "ok   $*"; }

# the download link of the item $2 that bot $1 has
link() {
	curl -sS -m 90 "$U/newznab/api?t=search&q=free&limit=100&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
print(next((i.findtext("link") for i in ET.parse(sys.stdin).getroot().iter("item") if "from " + sys.argv[1] + " " in i.findtext("description") and sys.argv[2] in i.findtext("title")), ""))' "$1" "$2"
}

# addfile of the item $2 of bot $1; prints the job id
add() {
	curl -sS -m 10 -o "$STATE/grab.nzb" "$(link "$1" "$2")"
	curl -sS -m 10 -F "name=@$STATE/grab.nzb;type=application/x-nzb;filename=grab.nzb" "$S?mode=addfile&cat=tv&priority=-100&apikey=$K&output=json" \
		| python3 -c 'import sys, json; print(json.load(sys.stdin)["nzo_ids"][0])'
}

# "status fail_message" of job $1 in the history
status() {
	curl -sS -m 10 "$S?mode=history&apikey=$K&output=json" | python3 -c '
import sys, json
print(next((s["status"] + " " + s["fail_message"] for s in json.load(sys.stdin)["history"]["slots"] if s["nzo_id"] == sys.argv[1]), ""))' "$1"
}

completed() {
	for i in $(seq 1 90); do
		case "$(status "$1")" in Completed*) return 0 ;; Failed*) return 1 ;; esac
		sleep 1
	done
	return 1
}

# whether the event $1 of bot $2 is on the fake network
seen() { grep "\"bot\": \"$2\"" "$STATE/irc.log" | grep -q "\"event\": \"$1\""; }

"$LAB/run.sh" "$XG" "$LAB/scenarios/free-bot.json" "$STATE" >/dev/null
for i in $(seq 1 60); do
	[[ -n $(link LAB-FREE-A S01E02 2>/dev/null) && -n $(link LAB-FREE-J Hand 2>/dev/null) ]] && break
	sleep 1
done
[[ -n $(link LAB-FREE-J Hand) ]] || fail "the bots did not announce their packets"

echo "enable LAB-FREE-I 1" >>"$STATE/cmd"
for i in $(seq 1 20); do seen bot_queued LAB-FREE-I && break; sleep 0.5; done
hand=$(add LAB-FREE-I Hand)
one=$(add LAB-FREE-A S01E01)
two=$(add LAB-FREE-A S01E02)
queue=$(add LAB-FREE-C Queue)
resume=$(add LAB-FREE-E Resume)
differs=$(add LAB-FREE-G Differs)

completed "$two" || fail "the second episode: $(status "$two")"
seen bot_sent LAB-FREE-B || fail "bot B did not send the second episode"
! seen bot_sent LAB-FREE-A || fail "the second episode waited for the first"
completed "$one" || fail "the first episode: $(status "$one")"
ok "two episodes of a busy bot came from two bots at once"

completed "$queue" || fail "the job in the queue of bot C: $(status "$queue")"
python3 - "$STATE/irc.log" <<'PY' || fail "bot D was asked before XG left the queue of bot C"
import json, sys
events = [json.loads(line) for line in open(sys.argv[1]) if '"bot_' in line]
left = min(e["t"] for e in events if e["bot"] == "LAB-FREE-C" and e["event"] == "bot_cancel")
asked = min(e["t"] for e in events if e["bot"] == "LAB-FREE-D" and e["event"] == "bot_offer")
sys.exit(0 if left <= asked else 1)
PY
ok "a bot that queues is left, then the free one is asked"

completed "$resume" || fail "the job with a part of bot E: $(status "$resume")"
seen bot_resume LAB-FREE-F || fail "bot F did not go on with the part of bot E"
completed "$differs" || fail "the job with a part of bot G: $(status "$differs")"
seen bot_resume LAB-FREE-H || fail "the part of bot G was not tried on bot H"
grep -q "starting again without the part" "$STATE/xg.log" || fail "no rollback check failed"
ok "a part goes on with the free bot, or starts again when the file differs"

python3 - "$LAB" "$STATE/home/.config/XG/dl" <<'PY'
import os, sys
sys.path.insert(0, sys.argv[1])
from fakeirc import file_bytes
files = {"Free.Show.S01E01.720p.mkv": (6 << 20, None), "Free.Show.S01E02.720p.mkv": (3 << 20, None), "Free.Queue.2014.1080p.mkv": (3 << 20, None),
         "Free.Resume.2015.1080p.mkv": (3 << 20, None), "Free.Differs.2016.1080p.mkv": (3 << 20, "another encode")}
for name, (size, content) in files.items():
    if open(os.path.join(sys.argv[2], name), "rb").read() != file_bytes(content or name, size):
        sys.exit("FAIL: %s differs from what the bot has" % name)
if len(os.listdir(sys.argv[2])) != len(files):
    sys.exit("FAIL: other files too: %s" % os.listdir(sys.argv[2]))
print("ok   five files, byte-identical")
PY

cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p')
curl -sS -b "xg.password=$cookie" -H 'X-Requested-With: lab' "$U/api/v1/history?pageSize=100" | python3 -c '
import json, sys
bots = {r["nzoId"]: r["bot"] for r in json.load(sys.stdin)["records"]}
expected = dict(zip(sys.argv[1:], ("LAB-FREE-A", "LAB-FREE-B", "LAB-FREE-D", "LAB-FREE-F", "LAB-FREE-H")))
sys.exit(0 if bots == expected else "FAIL: the history has %s, not %s" % (bots, expected))' "$one" "$two" "$queue" "$resume" "$differs"
[[ $(grep -c "MoveTo() " "$STATE/xg.log") == 4 ]] || fail "not one log line per move: $(grep "MoveTo() " "$STATE/xg.log")"
ok "the history names the bots that sent the files, the log each move"

# long after a job of an app would have moved
[[ -z $(status "$hand") ]] && ! seen bot_offer LAB-FREE-J && ! seen bot_cancel LAB-FREE-I || fail "the download started by hand left its bot"
ok "a download started by hand stays on its bot"
