#!/usr/bin/env bash
# Search on xdcc.eu through the Newznab API, against a fake xdcc.eu page whose rows
# point to the bots of the fake IRC network, which never announce their packs.
#
#   tools/lab/check-index.sh <xg build dir>
#
# Expected: the RSS feed asks nobody; a season search asks the page once for the
# title and the season, and returns the packs of the network's bots that are in
# the channel, with their sizes, but neither subtitles nor the rows of other
# servers, other channels or bots that left; the next episode of the season comes
# from the same page; no bot gets a question; the found episode downloads; a film a
# showcase lists is looked for there when it is grabbed, not before.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(mktemp -d)"
K="0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b"
U="http://127.0.0.1:15556"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
trap '[[ -f "$STATE/page.pid" ]] && kill "$(cat "$STATE/page.pid")" 2>/dev/null; "$LAB/stop.sh" "$STATE"' EXIT

mkdir -p "$STATE/home/.config/XG/networks"
cp "$LAB/scenarios/index-network.json" "$STATE/home/.config/XG/networks/lab.json"

# the fake xdcc.eu: rows as the real page writes them, those whose words start with every word
# searched (as 3x finds 3x01 there); every request in page.log
python3 -u - "$STATE/page.log" <<'PY' >"$STATE/page.out" 2>&1 &
import re, sys, urllib.parse
from http.server import BaseHTTPRequestHandler, HTTPServer

LOG = sys.argv[1]
ROWS = [
    ("127.0.0.1", "#lab", "LAB|Serie|01", 11, "2.0M", "Lab.Show.1x01.ITA.WEB-DLRip.x264-LAB.mkv"),
    ("127.0.0.1", "#lab", "LAB|Serie|01", 12, "2.0M", "Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.mkv"),
    ("127.0.0.1", "#lab", "LAB|Serie|01", 13, "40K", "Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.srt"),
    ("127.0.0.1", "#lab", "LAB|Gone|01", 5, "2.0M", "Lab.Show.1x02.GONE.mkv"),
    ("127.0.0.1", "#other", "LAB|Serie|02", 12, "2.0M", "Lab.Show.1x02.OTHER.CHANNEL.mkv"),
    ("irc.elsewhere.example", "#lab", "OTHER|Bot|01", 3, "2.0M", "Lab.Show.1x02.OTHER.SERVER.mkv"),
    ("127.0.0.1", "#lab", "LAB|Film|01", 21, "3.0M", "L.Esorcista.II.L.Eretico.1977.iTALiAN.BDRip.x264-LAB.mkv"),
    ("127.0.0.1", "#lab", "LAB|Film|01", 22, "3.0M", "Ray.Gunn.2026.WebRip.1080x264.iTA.AC3.Sub.Ita-Silvan.mkv"),
]

def matches(query, name):
    words = [w for w in re.split(r"[^0-9a-z]+", name.lower()) if w]
    return bool(query) and all(any(w.startswith(q) for w in words) for q in query.split())

def row(host, channel, bot, pack, size, name):
    return ('<tr><td>Lab</td><td>%s<br/><a href="irc://%s/%s" rel="nofollow"><img src="connect.png"></a> '
            '<a href="#" onclick="ibox(this);return false;" data-s="%s" data-c="%s" data-p="%s xdcc send #%d"><img src="info.png"></a></td>'
            '<td>%s</td><td>#%d</td><td>0x</td><td>%s</td><td>%s</td></tr>'
            % (channel, host, channel[1:], host, channel, bot, pack, bot, pack, size, name))

class Page(BaseHTTPRequestHandler):
    def do_GET(self):
        url = urllib.parse.urlparse(self.path)
        query = urllib.parse.parse_qs(url.query).get("searchkey", [""])[0]
        with open(LOG, "a") as log:
            log.write(url.path + " " + query + "\n")
        rows = [row(*r) for r in ROWS if matches(query, r[5])]
        body = ('<html><body><p>I found %d results for your search term.</p><table id="table"><thead><tr><th>Network</th>'
                '<th>Channel</th><th>Bot</th><th>Slot #</th><th>Gets</th><th>Size</th><th>Name</th></tr></thead><tbody>%s'
                '</tbody></table></body></html>' % (len(rows), "".join(rows))).encode()
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=UTF-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass

HTTPServer(("127.0.0.1", 15580), Page).serve_forever()
PY
echo $! >"$STATE/page.pid"
touch "$STATE/page.log"

fail() {
	echo "FAIL $*"
	grep -E "search|xdcc.eu|network definition" "$STATE/xg.log" | tail -30 || true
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

# every message XG sent to a bot
asked() {
	python3 - "$STATE/irc.log" <<'PY'
import json, sys
for line in open(sys.argv[1]):
    try:
        event = json.loads(line)
    except ValueError:
        continue
    if event.get("event") == "bot_search" or (event.get("event") == "user_privmsg" and not event.get("target", "").startswith("#")):
        print(event.get("bot", event.get("target", "")) + " " + event.get("query", event.get("text", "")))
PY
}

# "title size" of the items of a Newznab request
items() {
	curl -sS -m 90 "$U/newznab/api?$1&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
for item in ET.parse(sys.stdin).getroot().iter("item"):
    print(item.findtext("title"), item.find("enclosure").get("length"))'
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
# the search starts once XG knows who is in the channel
sleep 12

items 't=tvsearch' >/dev/null
items 't=search' >/dev/null
items 't=movie' >/dev/null
[[ ! -s "$STATE/page.log" ]] || fail "the RSS feed asked xdcc.eu: $(cat "$STATE/page.log")"
ok "the RSS feed asks nobody"

got="$(items 't=tvsearch&q=Lab%20Show&season=1&ep=2')"
[[ "$got" == "Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.mkv 2097152" ]] || fail "tvsearch Lab Show S01E02 returned: '$got'"
[[ "$(cat "$STATE/page.log")" == "/search.php lab show 1x" ]] || fail "expected one request for 'lab show 1x', got: $(cat "$STATE/page.log")"
ok "a season search asked xdcc.eu once, for the title and the season, and kept the network's bots in the channel"

got="$(items 't=tvsearch&q=Lab%20Show&season=1&ep=1')"
[[ "$got" == "Lab.Show.1x01.ITA.WEB-DLRip.x264-LAB.mkv 2097152" ]] || fail "tvsearch Lab Show S01E01 returned: '$got'"
[[ $(wc -l <"$STATE/page.log") -eq 1 ]] || fail "the same season was asked again: $(tr '\n' ',' <"$STATE/page.log")"
ok "the next episode came from the same page"

got="$(items 't=tvsearch&q=Missing%20Show&season=1&ep=1')"
[[ -z "$got" ]] || fail "tvsearch Missing Show returned: '$got'"
[[ "$(tail -1 "$STATE/page.log")" == "/search.php missing show 1x" ]] || fail "expected a request for 'missing show 1x', got: $(tr '\n' ',' <"$STATE/page.log")"
ok "a title xdcc.eu does not have"

# Radarr's words for L'esorcista II - L'eretico: the apostrophes dropped, each L joined to its word
got="$(items 't=movie&q=lesorcista%20ii%20leretico%201977')"
[[ "$got" == "L.Esorcista.II.L.Eretico.1977.iTALiAN.BDRip.x264-LAB.mkv 3145728" ]] || fail "movie lesorcista ii leretico 1977 returned: '$got'"
[[ "$(tail -2 "$STATE/page.log" | tr '\n' ',')" == "/search.php lesorcista ii leretico 1977,/search.php esorcista ii eretico 1977," ]] || fail "expected 'lesorcista ii leretico 1977', then the words apart, got: $(tr '\n' ',' <"$STATE/page.log")"
ok "an Italian title without its apostrophes: nothing found, xdcc.eu asked again with the words apart"

asked_before=$(wc -l <"$STATE/page.log")
showcase=$(curl -sS -m 30 "$U/newznab/api?t=movie&cat=2000&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
print(*[i.findtext("link") for i in ET.parse(sys.stdin).getroot().iter("item") if i.findtext("title").startswith("Ray.Gunn.2026.")])')
[[ -n "$showcase" && $(wc -l <"$STATE/page.log") -eq $asked_before ]] || fail "the film of the showcase in the feed: '$showcase', $(tr '\n' ',' <"$STATE/page.log")"
curl -sS -m 90 "$showcase" | grep -q '<meta type="xg-title">Ray.Gunn.2026.WebRip.1080x264.iTA.AC3.Sub.Ita-Silvan.mkv</meta>' || fail "grab of the film of the showcase"
[[ "$(tail -n +$((asked_before + 1)) "$STATE/page.log")" == "/search.php ray gunn 2026" ]] || fail "expected one request for 'ray gunn 2026', got: $(tr '\n' ',' <"$STATE/page.log")"
ok "a film of a showcase is looked for on xdcc.eu when it is grabbed"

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

# the download itself is an "xdcc send"; nothing else may have gone to a bot
others="$(asked | grep -iv ' xdcc send ' || true)"
[[ -z "$others" ]] || fail "XG sent the bots: $others"
ok "no bot got a question"

# no page of XG may be framed by another (FrameGuard): the web interface, and an
# API answer, as every response has the two headers
for path in / /api/v1/auth; do
	headers="$(curl -sS -o /dev/null -D - "$U$path" | tr -d '\r')"
	{ grep -qix 'X-Frame-Options: DENY' <<<"$headers" && grep -qix "Content-Security-Policy: frame-ancestors 'none'" <<<"$headers"; } \
		|| fail "$path may be framed: $headers"
done
ok "no page may be framed"

# the web API v1 of the new web interface: the loaded definition without a
# password, and its release search is the one above, with the same cache
cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p')
[[ -n "$cookie" ]] || fail "no v1 login cookie"
python3 - "$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$U/api/v1/networks")" <<'PY' || fail "v1 networks"
import json, sys
networks = json.loads(sys.argv[1])
expected = {"id": "lab", "file": "lab.json", "name": "XG lab, searched on a fake xdcc.eu", "host": "127.0.0.1", "port": 16667,
            "tls": False, "channels": ["#lab"], "xdccEu": True, "search": False, "showcases": ["#lab ^LAB\\|Vetrine$"], "hasNickServPassword": True}
# XG's default IRC password, password123, is set and never shown
ok = networks == [expected] and "password123" not in sys.argv[1]
print(("ok   " if ok else "FAIL ") + "v1 networks: " + json.dumps(networks))
sys.exit(0 if ok else 1)
PY
releases() {
	curl -sS -m 90 -b "xg.password=$cookie" -H "X-Requested-With: lab" "$U/api/v1/release?$1" | python3 -c 'import json, sys; print(" ".join(r["title"] + " " + str(r["size"]) for r in json.load(sys.stdin)))'
}
asked_before=$(wc -l <"$STATE/page.log")
got="$(releases 'term=Lab%20Show&season=1&ep=2')"
[[ "$got" == "Lab.Show.1x02.ITA.WEB-DLRip.x264-LAB.mkv 2097152" ]] || fail "v1 release Lab Show S01E02 returned: '$got'"
[[ $(wc -l <"$STATE/page.log") -eq $asked_before ]] || fail "v1 release asked xdcc.eu again for a season it has: $(tr '\n' ',' <"$STATE/page.log")"
got="$(releases 'term=Missing%20Show')"
[[ -z "$got" && "$(tail -1 "$STATE/page.log")" == "/search.php missing show" ]] || fail "v1 release Missing Show: '$got', $(tr '\n' ',' <"$STATE/page.log")"
ok "v1 networks and release search: the Newznab search, its cache and its xdcc.eu requests"
