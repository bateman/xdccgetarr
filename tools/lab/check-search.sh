#!/usr/bin/env bash
# Live search through the Newznab API, against bots that never announce their
# packs and only answer "xdcc search", like the bots of many Italian networks.
#
#   tools/lab/check-search.sh <xg build dir>
#
# Expected: the network definition is loaded; nobody is asked during the warmup
# or by the RSS feed; a title search asks one bot of the matching group once, and
# the next episode of the same title comes from that answer; a movie search asks
# the movie bot; the found episode downloads although the answer had no size; no
# bot is asked for its version or, after "nothing found, try XDCC LIST", for its list.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(mktemp -d)"
K="0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b"
U="http://127.0.0.1:15556"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
trap '"$LAB/stop.sh" "$STATE"' EXIT

# the network definition XG reads at start, from its data folder
mkdir -p "$STATE/home/.config/XG/networks"
cp "$LAB/scenarios/search-network.json" "$STATE/home/.config/XG/networks/lab.json"

fail() {
	echo "FAIL $*"
	grep -E "search|network definition" "$STATE/xg.log" | tail -30 || true
	exit 1
}

ok() {
	echo "ok   $*"
}

ready() {
	for i in $(seq 1 30); do
		curl -sS -m 2 -o /dev/null "$U/sabnzbd/api?mode=version" 2>/dev/null && return 0
		sleep 1
	done
	return 1
}

# the questions the fake bots got, one "bot query" per line
asked() {
	python3 - "$STATE/irc.log" <<'PY'
import json, sys
for line in open(sys.argv[1]):
    try:
        event = json.loads(line)
    except ValueError:
        continue
    if event.get("event") == "bot_search":
        print(event["bot"] + " " + event["query"])
PY
}

# the item titles of a Newznab request
titles() {
	curl -sS -m 90 "$U/newznab/api?$1&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
for item in ET.parse(sys.stdin).getroot().iter("item"):
    print(item.findtext("title"))'
}

"$LAB/run.sh" "$XG" "$LAB/scenarios/search.json" "$STATE" >/dev/null
ready || { echo "FAIL: XG did not start"; tail -20 "$STATE/xg.log"; exit 1; }

grep -q "network definition lab.json loaded" "$STATE/xg.log" || fail "the network definition was not loaded"
for i in $(seq 1 30); do
	grep -q "search lab starts at" "$STATE/xg.log" && break
	sleep 1
done
grep -q "search lab starts at" "$STATE/xg.log" || fail "XG did not join #lab"
ok "network definition loaded, #lab joined"

# somebody who searches the moment he joins looks like a bot
got="$(titles 't=tvsearch&q=Lab%20Show&season=1&ep=2')"
[[ -z "$got" ]] || fail "results during the warmup: $got"
[[ -z "$(asked)" ]] || fail "a bot was asked during the warmup: $(asked)"
ok "nobody is asked during the warmup"

sleep 12
titles 't=tvsearch' >/dev/null
titles 't=search' >/dev/null
titles 't=movie' >/dev/null
[[ -z "$(asked)" ]] || fail "the RSS feed asked a bot: $(asked)"
ok "the RSS feed asks nobody"

got="$(titles 't=tvsearch&q=Lab%20Show&season=1&ep=2')"
[[ "$got" == "Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.mkv" ]] || fail "tvsearch Lab Show S01E02 returned: '$got'"
mapfile -t questions < <(asked)
[[ ${#questions[@]} -eq 1 && "${questions[0]}" =~ ^LAB\|Serie\|0[12]\ lab\.show$ ]] || fail "expected one question to one LAB|Serie bot, got: ${questions[*]}"
ok "a title search asked one bot of the group: ${questions[0]}"

got="$(titles 't=tvsearch&q=Lab%20Show&season=1&ep=1')"
[[ "$got" == "Lab.Show.1x01.ITA.WEB-DLRip.x264-LAB.mkv" ]] || fail "tvsearch Lab Show S01E01 returned: '$got'"
[[ $(asked | wc -l) -eq 1 ]] || fail "the same title was asked again: $(asked | tr '\n' ',')"
ok "the next episode came from the first answer"

got="$(titles 't=movie&q=Lab%20Movie%202020')"
[[ "$got" == "Lab.Movie.2020.iTA-ENG.1080p.x265-LAB.mkv" ]] || fail "movie Lab Movie 2020 returned: '$got'"
[[ "$(asked | tail -1)" == "LAB|Film|01 lab.movie.2020" ]] || fail "expected a question to LAB|Film|01, got: $(asked | tr '\n' ',')"
ok "a movie search asked the movie bot"

got="$(titles 't=tvsearch&q=Missing%20Show&season=1&ep=1')"
[[ -z "$got" ]] || fail "tvsearch Missing Show returned: '$got'"
[[ "$(asked | tail -1)" =~ ^LAB\|Serie\|0[12]\ missing\.show$ ]] || fail "expected a question for missing.show, got: $(asked | tr '\n' ',')"
ok "a title the bots do not have"

# the answer named no size; the DCC offer brings it
link=$(curl -sS -m 90 "$U/newznab/api?t=tvsearch&q=Lab%20Show&season=1&ep=2&apikey=$K" | grep -o '<link>[^<]*t=get[^<]*' | head -1 | sed 's/<link>//; s/&amp;/\&/g' || true)
[[ -n "$link" ]] || fail "no download link for Lab Show S01E02"
curl -sS -o "$STATE/grab.nzb" "$link"
curl -sS -F "name=@$STATE/grab.nzb" "$U/sabnzbd/api?mode=addfile&cat=tv&apikey=$K&output=json" | grep -q '"status":true' || fail "addfile Lab Show S01E02"
for i in $(seq 1 40); do
	sleep 3
	history=$(curl -sS "$U/sabnzbd/api?mode=history&apikey=$K")
	grep -q '"status":"\(Completed\|Failed\)"' <<<"$history" && break
done
python3 - "$history" <<'PY' || fail "the found episode did not download"
import json, sys
slots = {s["name"]: s for s in json.loads(sys.argv[1])["history"]["slots"]}
status = slots.get("Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.mkv", {}).get("status", "missing")
print(("ok   " if status == "Completed" else "FAIL ") + "Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.mkv: " + status)
sys.exit(0 if status == "Completed" else 1)
PY

if grep -q "AskForVersion(" "$STATE/xg.log"; then
	fail "XG asked a bot for its version"
fi
ok "no bot was asked for its version"

# "nothing found, try XDCC LIST" must not make XG ask for the list (it would after CommandWaitTime, 15s)
sleep 20
list_requests="$(python3 - "$STATE/irc.log" <<'PY'
import json, sys
for line in open(sys.argv[1]):
    try:
        event = json.loads(line)
    except ValueError:
        continue
    if event.get("event") == "user_privmsg" and "XDCC LIST" in event.get("text", "").upper():
        print(event["target"] + ": " + event["text"])
PY
)"
[[ -z "$list_requests" ]] || fail "XG asked a bot for its list: $list_requests"
ok "no bot was asked for its list"
