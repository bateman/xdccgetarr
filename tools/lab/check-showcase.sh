#!/usr/bin/env bash
# The releases a showcase bot lists in its channel, in the RSS feed and grabbed.
#
#   tools/lab/check-showcase.sh <xg build dir>
#
# Expected: t=tvsearch without a query lists the episodes of the showcase as TV,
# t=movie its film as Movies, with size 0, or the packet's when a bot announces the
# release; never a magazine, a line of a skipped section, one of last week or of
# another nick; the feed asks no bot. A grab asks one bot once and ends in the NZB
# of its packet, which downloads, or in HTTP 404, and then the item is hidden.
# Grabs ask no more than a third of maxPerDay (6), a search still does. A restart
# keeps the items, their dates and what is hidden.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(realpath "$(mktemp -d)")"
K="${XG_LAB_API_KEY:-0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b}"
U="http://127.0.0.1:15556"
N="$U/newznab/api"
S="$U/sabnzbd/api"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
unset XG_SHOWCASE_DAYS
trap 'status=$?; [[ $status -ne 0 ]] && tail -n 60 "$STATE/xg.log"; "$LAB/stop.sh" "$STATE"' EXIT
fail() { echo "FAIL $*"; exit 1; }
ok() { echo "ok   $*"; }

DATA="$STATE/home/.config/XG"
mkdir -p "$DATA/networks"
cp "$LAB/scenarios/showcase-network.json" "$DATA/networks/lab.json"

ready() {
	for i in $(seq 1 30); do
		curl -sS -m 2 -o /dev/null "$S?mode=version" 2>/dev/null && return 0
		sleep 1
	done
	return 1
}

# "title categories size" per item of the feed $1; with $2 also the publish date and the GUID
items() {
	curl -sS -m 30 "$N?$1&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
ns = "{http://www.newznab.com/DTD/2010/feeds/attributes/}"
for item in ET.parse(sys.stdin).getroot().iter("item"):
    attrs = lambda name: ",".join(a.get("value") for a in item.iter(ns + "attr") if a.get("name") == name)
    assert attrs("size") == item.find("enclosure").get("length")
    print(item.findtext("title"), attrs("category"), attrs("size"), *([item.findtext("pubDate"), item.findtext("guid")] if sys.argv[1] else []))' "${2:-}"
}

# the download link of the item titled $1
link() {
	curl -sS -m 30 "$N?t=search&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
print(*[i.findtext("link") for i in ET.parse(sys.stdin).getroot().iter("item") if i.findtext("title") == sys.argv[1]])' "$1"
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

# grab <link> <file>: prints the HTTP status
grab() {
	curl -sS -m 90 -o "$2" -w '%{http_code}' "$1"
}

EPISODE="Von.Fock.S01E04.Episodio.4.ITA.WeB.DLMux.x264.ARH.mkv"
PACKET="Von.Fock.S01.E04.Episodio.4.ITA.WeB-DLMux.x264-ARH.mkv"
NAMED="Von.Fock.S01E04.Episodio.4.ITA.WeB-DLMux.x264-ARH.mkv"
ANNOUNCED="Lab.Announced.1x02.ITA.720p.mkv"
MISSING="Lab.Missing.1x07.ITA.WEB.x264.mkv"
THIRD="Lab.Third.1x09.ITA.WEB.x264.mkv"
FILM="Ray.Gunn.2026.WebRip.1080x264.ITA.AC3.Sub.Ita.Silvan.mkv"

"$LAB/run.sh" "$XG" "$LAB/scenarios/showcase.json" "$STATE" >/dev/null
ready || fail "XG did not start"
for i in $(seq 1 60); do
	got=$(items "t=tvsearch&cat=5000&extended=1&offset=0&limit=100" | sort)
	grep -q "^$THIRD" <<<"$got" && grep -q "^$ANNOUNCED 5000 1048576" <<<"$got" && break
	sleep 1
done
want=$(printf '%s\n' "$EPISODE 5000 0" "$ANNOUNCED 5000 1048576" "$MISSING 5000 0" "$THIRD 5000 0" | sort)
[[ $got == "$want" ]] || fail "the TV feed: $got"
ok "t=tvsearch: the episodes as TV, size 0 or that of the announced packet, once"

got=$(items "t=movie&cat=2000&extended=1&offset=0&limit=100")
[[ $got == "$FILM 2000 0" ]] || fail "the film feed: $got"
ok "t=movie: the film as Movies"
[[ $(items "t=search" | wc -l) -eq 5 ]] || fail "t=search: $(items "t=search")"
[[ -z $(items "t=tvsearch&q=Von%20Fock%20Nothing") ]] || fail "a search returned a showcase item"
ok "no magazine, no skipped section, nothing old or of another nick"

# the search above asked for its own words, the feeds for nothing
sleep 10
before=$(asked | grep -vc "nothing" || true)
[[ $before -eq 0 ]] || fail "the feed asked a bot: $(asked)"
ok "the feeds asked no bot"

[[ $(grab "$(link "$EPISODE")" "$STATE/episode.nzb") == 200 ]] || fail "grab of $EPISODE: $(cat "$STATE/episode.nzb")"
grep -q "<meta type=\"xg-title\">$PACKET</meta>" "$STATE/episode.nzb" || fail "not the packet's NZB: $(cat "$STATE/episode.nzb")"
[[ $(asked | grep -v nothing) == "LAB|Serie|01 von.fock.s01.e04" ]] || fail "expected one question, got: $(asked)"
# now that XG knows the packet, the feed has its name
[[ $(grab "$(link "$NAMED")" "$STATE/episode.nzb") == 200 ]] || fail "second grab: $(items "t=tvsearch")"
[[ $(asked | grep -vc nothing) -eq 1 ]] || fail "asked again: $(asked)"
ok "a grab asked one bot once and is the NZB of its packet"

curl -sS -m 10 -F "name=@$STATE/episode.nzb;type=application/x-nzb" "$S?mode=addfile&cat=tv&apikey=$K&output=json" | grep -q '"status":true' || fail "addfile"
for i in $(seq 1 90); do
	history=$(curl -sS -m 10 "$S?mode=history&apikey=$K&output=json")
	grep -q '"status":"\(Completed\|Failed\)"' <<<"$history" && break
	sleep 1
done
grep -q "\"name\":\"$PACKET\".*\"status\":\"Completed\"" <<<"$history" || fail "the episode did not download: $history"
ok "it downloads"

missing=$(link "$MISSING")
[[ $(grab "$missing" "$STATE/missing.xml") == 404 ]] || fail "grab of $MISSING: $(cat "$STATE/missing.xml")"
grep -q '<error code="300" description="No pack found for' "$STATE/missing.xml" || fail "$(cat "$STATE/missing.xml")"
[[ $(asked | tail -1) == "LAB|Serie|01 lab.missing.1x07" ]] || fail "expected a question for lab.missing.1x07, got: $(asked)"
[[ -z $(link "$MISSING") ]] || fail "$MISSING is still offered"
questions=$(asked | wc -l)
# Prowlarr's redirect, with the link of an earlier feed
curl -sS -m 90 -G -d mode=addurl --data-urlencode "name=$missing" -d "cat=tv&apikey=$K&output=json" "$S" | grep -q '"status":false,"error":"No pack found' || fail "addurl of $MISSING"
[[ $(asked | wc -l) -eq $questions ]] || fail "asked again: $(asked)"
[[ $(grab "$N?t=get&id=00000000-0000-4000-8000-0000000000aa&apikey=$K" "$STATE/unknown.xml") == 404 ]] || fail "an unknown item: $(cat "$STATE/unknown.xml")"
ok "a release no bot has is a 404, then hidden and not asked for again"

[[ $(grep -c "Showcase: resolved lab $EPISODE\$" "$STATE/xg.log") -eq 2 && $(grep -c "Showcase: not found lab $MISSING\$" "$STATE/xg.log") -eq 2 ]] \
	|| fail "the log does not count the grabs: $(grep Showcase "$STATE/xg.log")"
ok "every grab is one line of the log"

[[ $(grab "$(link "$THIRD")" "$STATE/third.xml") == 404 ]] || fail "grab of $THIRD: $(cat "$STATE/third.xml")"
[[ $(asked | wc -l) -eq $questions ]] || fail "a third grab asked: $(asked)"
items "t=tvsearch&q=Lab%20Third" >/dev/null
[[ $(asked | tail -1) == "LAB|Serie|01 lab.third" ]] || fail "a search did not ask: $(asked)"
ok "grabs use a third of the day's searches, the others are left"

# --- a restart, of XG alone ---
feed=$(items "t=search&offline=1" dates)
echo quit >>"$STATE/cmd"
for i in $(seq 1 60); do
	curl -sS -m 2 -o /dev/null "$S?mode=version" 2>/dev/null || break
	sleep 1
done
for i in $(seq 1 30); do
	[[ -f "$DATA/showcase.json" ]] && break
	sleep 1
done
[[ -f "$DATA/showcase.json" ]] || fail "no showcase.json"
sleep 5
LAB_XG_ONLY=1 "$LAB/run.sh" "$XG" "$LAB/scenarios/showcase.json" "$STATE" >/dev/null
ready || fail "XG did not start again"
again=$(items "t=search&offline=1" dates)
[[ $again == "$feed" ]] || fail "the feed after the restart: $again; before: $feed"
sleep 15
[[ -z $(link "$MISSING") ]] || fail "$MISSING is offered again"
ok "a restart keeps the items, their dates and what is hidden"
