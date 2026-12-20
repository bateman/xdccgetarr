#!/usr/bin/env bash
# End-to-end check of a lab build through the Newznab and SABnzbd APIs, the way
# Prowlarr/Sonarr/Radarr use them, against a good, a flaky and a refusing bot,
# one that accepts the connection but sends nothing twice, a passive DCC bot
# and a bot that never answers.
#
#   tools/lab/check.sh <xg build dir>
#
# Expected: good, flaky, mute and passive downloads complete, the refusing and
# the silent bot fail cleanly,
# and grabbing the good release again completes quickly under a new name.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(mktemp -d)"
K="0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b"
# fail jobs of silent bots after 30s instead of 15 minutes
export XG_COMPAT_SILENT_BOT_SECONDS=30
# tv downloads get their own folder, movies stay in the download folder
export XG_CATEGORY_FOLDERS=tv
U="http://127.0.0.1:15556"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
trap '"$LAB/stop.sh" "$STATE"' EXIT
fail() { echo "FAIL: $*"; exit 1; }

ready() {
	for i in $(seq 1 30); do
		curl -sS -m 2 -o /dev/null "$U/sabnzbd/api?mode=version" 2>/dev/null && return 0
		sleep 1
	done
	return 1
}
"$LAB/run.sh" "$XG" "$LAB/scenarios/arr.json" "$STATE" >/dev/null
ready || { echo "FAIL: XG did not start"; tail -20 "$STATE/xg.log"; exit 1; }
sleep 5

# The messages hub needs the login, the password cookie of the browser.
# The lab keeps the default password.
negotiate() {
	curl -sS -o /dev/null -w '%{http_code}' -X POST ${2:+-b "xg.password=$2"} "$U/signalr/$1/negotiate?negotiateVersion=1"
}
cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -d '{"password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f]*\);.*/\1/p')
[[ -n "$cookie" ]] || { echo "FAIL: no v1 login cookie"; exit 1; }
code=$(negotiate messages)
[[ $code == 401 || $code == 403 ]] || { echo "FAIL: the messages hub connects without login (HTTP $code)"; exit 1; }
code=$(negotiate messages "$cookie")
[[ $code == 200 ]] || { echo "FAIL: the messages hub refuses the login cookie (HTTP $code)"; exit 1; }
echo "ok   the messages hub connects with the login only"

# The web interface (UiHandler): its files from the ui folder next to XG, its
# index.html for every other path (the pages of the single-page app), nothing
# outside that folder, and never for the paths of the APIs and the hubs, which
# keep their own answers. /v2, where it was served next to the old interface,
# sends to the same page at /.
mkdir -p "$XG/ui/assets"
printf '<!doctype html><title>lab-ui</title>' >"$XG/ui/index.html"
printf 'console.log("lab-asset")' >"$XG/ui/assets/lab.js"
printf 'lab-outside' >"$XG/lab-outside.txt"
mkdir -p "$XG/ui2"
printf 'lab-outside' >"$XG/ui2/lab-outside.txt"
for path in / /networks /settings/general; do
	[[ $(curl -sS "$U$path") == *lab-ui* ]] || fail "$path does not answer with the UI's index.html"
done
[[ $(curl -sS -o /dev/null -w '%{http_code}' "$U/assets/missing.js") == 404 ]] || fail "a missing file of the UI is not a 404"
[[ $(curl -sS "$U/assets/lab.js") == *lab-asset* ]] || fail "/assets/lab.js is not served"
for path in /../lab-outside.txt /..%2flab-outside.txt /%2e%2e/lab-outside.txt /assets/../../lab-outside.txt /../ui2/lab-outside.txt; do
	[[ $(curl -sS --path-as-is "$U$path") != *lab-outside* ]] || fail "$path reads a file outside ui/"
done
echo "ok   / serves the UI's files and its index.html for every page, nothing outside ui/"
for path in /api/nonexistent /api/v1/nonexistent /sabnzbd/nonexistent /newznab/nonexistent /signalr/nonexistent; do
	answer=$(curl -sS -w '\n%{http_code}' "$U$path")
	[[ $answer != *lab-ui* ]] || fail "$path answers with the UI's index.html"
	# the hub's paths need the login first (401)
	[[ $path == /signalr/* || $(tail -1 <<<"$answer") == 404 ]] || fail "$path is no 404: $answer"
done
answer=$(curl -sS -w '\n%{http_code} %{content_type}' "$U/sabnzbd/api?mode=version&output=json")
[[ $answer == '{"version":"4.3.0"}'$'\n''200 application/json'* ]] || fail "SABnzbd version: $answer"
answer=$(curl -sS -w '\n%{http_code} %{content_type}' "$U/newznab/api?t=caps&apikey=$K")
[[ $answer == *'<caps>'*'<search available="yes"'*'</caps>'*$'\n''200 application/xml'* ]] || fail "Newznab caps: $answer"
echo "ok   the APIs and the hubs never get the UI's index.html, SABnzbd and Newznab answer as before"
for path in "/v2" "/v2/" "/v2/networks" "/v2/some/path?x=1" "/v2//lab.example/x"; do
	expected="${path#/v2}"
	expected="/${expected##/}"
	[[ $path == "/v2//lab.example/x" ]] && expected=/lab.example/x
	answer=$(curl -sS -o /dev/null -w '%{http_code} %{redirect_url}' "$U$path")
	[[ $answer == "302 $U$expected" ]] || fail "$path: $answer, not a 302 to $expected"
done
# escaped controls stay escaped: a tab would make /<tab>/host another site, CR LF a header of its own
answer=$(curl -sS -o /dev/null -w '%{http_code} %{redirect_url}' "$U/v2/%09/lab.example/x")
[[ $answer == "302 $U/%09/lab.example/x" ]] || fail "/v2/%09/lab.example/x: $answer"
headers=$(curl -sS -o /dev/null -D - "$U/v2/x?a%0d%0aX-Lab:1" | tr -d '\r')
grep -q '^HTTP/1\.[01] 302' <<<"$headers" || fail "/v2/x?a%0d%0a…: $(head -1 <<<"$headers")"
! grep -qi '^X-Lab:' <<<"$headers" || fail "/v2/x?a%0d%0a… made a header of its own"
echo "ok   /v2 and every page below it send to the same page at /, never to another host"

# The web API v1 of the new web interface: the same login, as a cookie the
# page's scripts can not read; every write needs the X-Requested-With header;
# the config it returns holds no password.
V="$U/api/v1"
json_post() { curl -sS -H 'Content-Type: application/json' "$@"; }
code=$(json_post -o /dev/null -w '%{http_code}' -d '{"password":"wrong"}' "$V/login")
[[ $code == 401 ]] || fail "v1 login with a wrong password answers HTTP $code"
headers=$(json_post -o /dev/null -D - -d '{"password":"xgisgreat"}' "$V/login" | tr -d '\r')
grep -q '^HTTP/1\.[01] 204' <<<"$headers" || fail "v1 login: $(head -1 <<<"$headers")"
set_cookie=$(grep -i '^set-cookie: *xg\.password=' <<<"$headers" || true)
[[ $set_cookie == *"xg.password=$cookie;"* && $set_cookie == *"; HttpOnly"* && $set_cookie == *"; SameSite=Strict"* && $set_cookie == *"Max-Age=1814400"* && $set_cookie != *Secure* ]] \
	|| fail "v1 login cookie: $set_cookie"
set_cookie=$(json_post -o /dev/null -D - -H 'X-Forwarded-Proto: https' -d '{"password":"xgisgreat"}' "$V/login" | tr -d '\r' | grep -i '^set-cookie:' || true)
[[ $set_cookie == *"; Secure"* ]] || fail "v1 login behind a TLS proxy sets no Secure cookie: $set_cookie"
echo "ok   v1 login: 401 with a wrong password, an HttpOnly SameSite=Strict cookie with the right one"

[[ $(curl -sS "$V/auth") == '{"loggedIn":false}' ]] || fail "v1 auth without cookie: $(curl -sS "$V/auth")"
[[ $(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/auth") == '{"loggedIn":true}' ]] || fail "v1 auth with cookie"
code=$(curl -sS -o /dev/null -w '%{http_code}' "$V/servers")
[[ $code == 401 ]] || fail "v1 servers without login answers HTTP $code"
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" -w '\n%{http_code} %{content_type}' "$V/servers")
[[ $(tail -1 <<<"$answer") == "200 application/json"* ]] || fail "v1 servers: $(tail -1 <<<"$answer")"
server=$(head -n -1 <<<"$answer" | python3 -c '
import json, sys
servers = json.load(sys.stdin)
lab = [s for s in servers if s["name"] == "127.0.0.1" and s["enabled"] is True and s["channelCount"] == 1 and "Name" not in s]
print(lab[0]["guid"] if lab else "")') || true
[[ -n $server ]] || fail "v1 servers has no lab server in camelCase: $answer"
echo "ok   v1 auth tells who is logged in, servers needs the login and answers camelCase JSON"

put() { json_post -X PUT -b "xg.password=$cookie" "$@"; }
code=$(put -o /dev/null -w '%{http_code}' -d '{"enabled":true}' "$V/servers/$server")
[[ $code == 403 ]] || fail "v1 PUT without X-Requested-With answers HTTP $code"
answer=$(put -w '\n%{http_code}' -H 'X-Requested-With: XMLHttpRequest' -d '{"enabled":true}' "$V/servers/$server")
[[ $(tail -1 <<<"$answer") == 200 && $answer == *'"enabled":true'* ]] || fail "v1 PUT with X-Requested-With: $answer"
answer=$(put -w '\n%{http_code}' -H 'X-Requested-With: XMLHttpRequest' -d '{"enabled":true}' "$V/servers/$(python3 -c 'import uuid; print(uuid.uuid4())')")
[[ $(tail -1 <<<"$answer") == 404 && $answer == *'"message":'* ]] || fail "v1 PUT of an unknown server: $answer"
answer=$(put -w '\n%{http_code}' -H 'X-Requested-With: XMLHttpRequest' -d '{"enabled":"yes"}' "$V/servers/$server")
[[ $(tail -1 <<<"$answer") == 400 && $answer == *'"message":'* ]] || fail "v1 PUT with a wrong type: $answer"
echo "ok   v1 writes: 403 without X-Requested-With, 200 with it, 404 and 400 as JSON"
# reads need the header too: the release search starts IRC traffic, and SameSite=Strict
# counts every app below the same domain as the same site
code=$(curl -sS -o /dev/null -w '%{http_code}' -b "xg.password=$cookie" "$V/release?term=good")
[[ $code == 403 ]] || fail "v1 release search without X-Requested-With answers HTTP $code"
code=$(curl -sS -o /dev/null -w '%{http_code}' -b "xg.password=$cookie" "$V/servers")
[[ $code == 403 ]] || fail "v1 GET without X-Requested-With answers HTTP $code"
for path in "packets?term=good%0AERROR%20forged" "release?term=good%0D%0Aforged"; do
	code=$(curl -sS -o /dev/null -w '%{http_code}' -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/$path")
	[[ $code == 400 ]] || fail "v1 $path with a line break answers HTTP $code"
done
echo "ok   v1 reads: 403 without X-Requested-With, 400 for a search term with a line break"

config=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/config")
[[ $config == *'"ircPasswordSet":true'* && $config != *'"jabberPasswordSet"'* && $config != *'"useElasticSearch"'* && $config == *'"webserverPort":15556'* ]] || fail "v1 config: $config"
if grep -qiE 'xgisgreat|password123|"(password|ircPasswort|ircPassword)"' <<<"$config"; then fail "v1 config shows a password: $config"; fi
echo "ok   v1 config holds no password"

# the messages hub sends what changes, as v1 resources: ASP.NET Core SignalR's JSON
# protocol over long polling (negotiate, the handshake, then polls), as a browser falls back to
python3 - "$U" "$cookie" <<'PY'
import json, sys, threading, time, urllib.error, urllib.parse, urllib.request
u, cookie = sys.argv[1], sys.argv[2]
RS = "\x1e"
def call(path, data=None, method=None, headers=(), timeout=10):
    request = urllib.request.Request(u + path, data, method=method)
    request.add_header("Cookie", "xg.password=" + cookie)
    for name, value in headers:
        request.add_header(name, value)
    with urllib.request.urlopen(request, timeout=timeout) as response:
        return response.status, response.read().decode()
_, neg = call("/signalr/messages/negotiate?negotiateVersion=1", b"", "POST")
neg = json.loads(neg)
ok = "LongPolling" in [t["transport"] for t in neg.get("availableTransports", [])]
path = "/signalr/messages?id=" + urllib.parse.quote(neg["connectionToken"], safe="")
# the first poll answers at once, then the handshake: XG only sends to the connections it saw
# connect (OnConnectedAsync), with the cookie of the current password
call(path, timeout=10)
call(path, (json.dumps({"protocol": "json", "version": 1}) + RS).encode(), "POST", (("Content-Type", "text/plain"),))
received, frames = [], []
def poll():
    deadline = time.time() + 25
    while time.time() < deadline and not any(m["name"] == "search" for m in received):
        try:
            status, body = call(path, timeout=30)
        except OSError:
            continue
        if status == 204:
            break
        for frame in filter(None, body.split(RS)):
            frame = json.loads(frame)
            frames.append(frame)
            if frame.get("type") == 1 and frame.get("target", "").lower() == "receivemessage":
                received.append(frame["arguments"][0])
poller = threading.Thread(target=poll)
poller.start()
time.sleep(1)
status, body = call("/api/v1/searches", json.dumps({"name": "lab v1 search", "size": 0}).encode(), "POST",
                    (("Content-Type", "application/json"), ("X-Requested-With", "XMLHttpRequest")))
search = json.loads(body)
poller.join()
ok = ok and frames[:1] == [{}] and status == 201 and sorted(search) == ["guid", "name", "size"]
messages = [m for m in received if m["name"] == "search" and m["body"]["action"] == "added" and m["body"]["resource"].get("guid") == search.get("guid")]
ok = ok and len(messages) == 1 and messages[0]["body"]["resource"] == search
status, _ = call("/api/v1/searches/" + search.get("guid", "x"), None, "DELETE", (("X-Requested-With", "XMLHttpRequest"),))
ok = ok and status == 204
call(path, None, "DELETE")
print(("ok   " if ok else "FAIL ") + "messages hub sends the added search as its v1 resource: " + json.dumps(frames)[:300])
sys.exit(0 if ok else 1)
PY

answer=$(json_post -w '\n%{http_code}' -b "xg.password=$cookie" -H 'X-Requested-With: XMLHttpRequest' -d "{\"guid\":\"$(python3 -c 'import uuid; print(uuid.uuid4())')\"}" "$V/release")
[[ $(tail -1 <<<"$answer") == 404 ]] || fail "v1 release of an unknown packet: $answer"
headers=$(curl -sS -o /dev/null -D - -X POST -H 'X-Requested-With: XMLHttpRequest' "$V/logout" | tr -d '\r')
grep -q '^HTTP/1\.[01] 204' <<<"$headers" && grep -qi '^set-cookie: *xg\.password=;.*Max-Age=0' <<<"$headers" || fail "v1 logout: $headers"
echo "ok   v1 logout clears the cookie"

grab() {
	local link
	link=$(curl -sS "$U/newznab/api?t=search&q=$1&apikey=$K" | grep -o '<link>[^<]*t=get[^<]*' | head -1 | sed 's/<link>//; s/&amp;/\&/g' || true)
	[[ -n "$link" ]] || { echo "FAIL: no search result for $1"; exit 1; }
	curl -sS -o "$STATE/grab.nzb" "$link"
	curl -sS -F "name=@$STATE/grab.nzb" "$U/sabnzbd/api?mode=addfile&cat=$2&apikey=$K&output=json" | grep -q '"status":true' || { echo "FAIL: addfile $1"; exit 1; }
}
grab "good%20show" tv
grab "flaky%20movie" movies
grab "refuse%20show" tv
grab "mute%20show" tv
grab "passive%20show" tv
grab "silent%20show" tv

for i in $(seq 1 40); do
	sleep 3
	history=$(curl -sS "$U/sabnzbd/api?mode=history&apikey=$K")
	[[ $(grep -o '"status":"\(Completed\|Failed\)"' <<<"$history" | wc -l) -ge 6 ]] && break
done

python3 - "$history" <<'PY'
import json, sys
slots = {s["name"]: s for s in json.loads(sys.argv[1])["history"]["slots"]}
expected = {
    "Good.Show.S01E01.720p.mkv": "Completed",
    "Flaky.Movie.2014.1080p.mkv": "Completed",
    "Refuse.Show.S01E01.720p.mkv": "Failed",
    "Mute.Show.S01E01.720p.mkv": "Completed",
    "Passive.Show.S01E01.720p.mkv": "Completed",
    "Silent.Show.S01E01.720p.mkv": "Failed",
}
ok = True
for name, status in expected.items():
    got = slots.get(name, {}).get("status", "missing")
    print(("ok   " if got == status else "FAIL ") + name + ": " + got + " (expected " + status + ")")
    ok = ok and got == status
for name, folder in (("Good.Show.S01E01.720p.mkv", "/dl/tv/"), ("Flaky.Movie.2014.1080p.mkv", "/dl/")):
    storage = slots.get(name, {}).get("storage", "")
    good = storage.endswith(folder + name)
    print(("ok   " if good else "FAIL ") + name + " stored in " + folder + ": " + storage)
    ok = ok and good
sys.exit(0 if ok else 1)
PY

# grabbing the same release again must not wait for the old request timer
# and must not replace the first file
grab "good%20show" tv
for i in $(seq 1 15); do
	sleep 3
	history=$(curl -sS "$U/sabnzbd/api?mode=history&apikey=$K")
	[[ $(grep -o '"status":"\(Completed\|Failed\)"' <<<"$history" | wc -l) -ge 7 ]] && break
done
python3 - "$history" <<'PY'
import json, sys
paths = sorted(s["storage"] for s in json.loads(sys.argv[1])["history"]["slots"]
               if s["name"] == "Good.Show.S01E01.720p.mkv" and s["status"] == "Completed")
ok = len(paths) == 2 and any(p.endswith("Good.Show.S01E01.720p_(1).mkv") for p in paths)
print(("ok   " if ok else "FAIL ") + "second grab of Good.Show.S01E01.720p.mkv: " + ", ".join(paths))
sys.exit(0 if ok else 1)
PY


# what the new web interface shows of the same downloads
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/history?pageSize=500")
python3 - "$answer" <<'PY'
import json, sys
page = json.loads(sys.argv[1])
records = page["records"]
good = [r for r in records if r["name"] == "Good.Show.S01E01.720p.mkv" and r["status"] == "completed"]
failed = [r for r in records if r["status"] == "failed"]
ok = page["totalRecords"] == len(records) >= 7 and page["sortDirection"] == "descending"
# the jobs were added with curl, its User-Agent names the client
ok = ok and len(good) == 2 and all(r["client"] == "curl" and r["category"] == "tv" and r["storage"].endswith(".mkv") and r["completed"].endswith("Z") for r in good)
ok = ok and len(failed) == 2 and all(r["failMessage"] and r["storage"] is None for r in failed)
print(("ok   " if ok else "FAIL ") + "v1 history: " + json.dumps(records[:2])[:400])
sys.exit(0 if ok else 1)
PY
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/packets?term=good.show&offline=true&sortKey=size&sortDirection=descending")
python3 - "$answer" <<'PY'
import json, sys
page = json.loads(sys.argv[1])
names = [r["name"] for r in page["records"]]
ok = page["totalRecords"] >= 1 and "Good.Show.S01E01.720p.mkv" in names and all(r["botName"] and r["serverName"] == "127.0.0.1" for r in page["records"])
print(("ok   " if ok else "FAIL ") + "v1 packets search, dots as spaces: " + json.dumps(page)[:300])
sys.exit(0 if ok else 1)
PY
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/packets?offline=true&pageSize=500")
python3 - "$answer" <<'PY'
import json, sys
page = json.loads(sys.argv[1])
names = [r["name"].lower() for r in page["records"]]
ok = page["sortKey"] == "name" and page["totalRecords"] == len(names) >= 6 and names == sorted(names)
print(("ok   " if ok else "FAIL ") + "v1 packets of every bot by name: " + json.dumps(names)[:300])
sys.exit(0 if ok else 1)
PY
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/release?term=good%20show")
python3 - "$answer" <<'PY'
import json, sys
releases = json.loads(sys.argv[1])
ok = any(r["title"] == "Good.Show.S01E01.720p.mkv" and r["packetId"] >= 1 and r["botName"] for r in releases)
print(("ok   " if ok else "FAIL ") + "v1 release search: " + json.dumps(releases)[:300])
sys.exit(0 if ok else 1)
PY
for path in system/status channels bots files searches apikeys networks notifications; do
	code=$(curl -sS -o /dev/null -w '%{http_code}' -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/$path")
	[[ $code == 200 ]] || fail "v1 $path answers HTTP $code"
done
echo "ok   v1 status, channels, bots, files, searches, apikeys, networks and notifications answer"

# An api key goes by its id in URLs, never by the key: proxies log URLs
created=$(json_post -b "xg.password=$cookie" -H "X-Requested-With: lab" -d '{"name":"lab-id"}' "$V/apikeys")
read -r key_id key < <(python3 -c 'import json, sys; k = json.loads(sys.argv[1]); print(k["id"], k["key"])' "$created")
[[ $key_id =~ ^[0-9a-f]{16}$ && $key != *"$key_id"* ]] || fail "v1 api key id: $created"
code=$(put -o /dev/null -w '%{http_code}' -H "X-Requested-With: lab" -d '{"enabled":true}' "$V/apikeys/$key")
[[ $code == 404 ]] || fail "v1 PUT /apikeys/<key> answers HTTP $code"
answer=$(put -H "X-Requested-With: lab" -d '{"enabled":true}' "$V/apikeys/$key_id")
[[ $answer == *'"enabled":true'* ]] || fail "v1 PUT /apikeys/<id>: $answer"
code=$(curl -sS -o /dev/null -w '%{http_code}' -X DELETE -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/apikeys/$key_id")
[[ $code == 204 ]] || fail "v1 DELETE /apikeys/<id> answers HTTP $code"
echo "ok   v1 api keys: changed and deleted by their id, not by the key"

# every IRC message must be handled once; a second copy of an offer shows up as this
if grep -q "is already connected" "$STATE/xg.log"; then
	echo "FAIL a DCC offer was handled twice:"
	grep "is already connected" "$STATE/xg.log" | head -3
	exit 1
fi
echo "ok   every DCC offer was handled once"
