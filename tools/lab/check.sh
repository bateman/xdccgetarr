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
# At the end the security settings: allowed hosts (and undoing a lock-out in
# xg.config), no login from local addresses, the settings of 4.0, Basic, and a URL base.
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
# on a failure, what XG and the fake network said: CI keeps nothing else of them
dump_logs() {
	echo "--- the end of xg.log"
	tail -n 150 "$STATE/xg.log" 2>/dev/null || true
	echo "--- the fake bots' events (irc.log)"
	grep -E '"bot_' "$STATE/irc.log" 2>/dev/null | tail -n 80 || true
}
trap 'status=$?; [[ $status -ne 0 ]] && dump_logs; "$LAB/stop.sh" "$STATE"' EXIT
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
cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p')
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
for wrong in '{"username":"xdccgetarr","password":"wrong"}' '{"username":"admin","password":"xgisgreat"}'; do
	answer=$(json_post -w ' %{http_code}' -H 'X-Requested-With: lab' -d "$wrong" "$V/login")
	[[ $answer == '{"message":"Incorrect Username or Password"} 401' ]] || fail "v1 login with $wrong answers $answer"
done
# the password alone, as before the username, is no login
code=$(json_post -o /dev/null -w '%{http_code}' -H 'X-Requested-With: lab' -d '{"password":"xgisgreat"}' "$V/login")
[[ $code == 400 ]] || fail "v1 login without a username answers HTTP $code"
# a login without the header is refused before any check, so another site's form can not lock the address out
for i in 1 2 3 4 5 6; do
	code=$(json_post -o /dev/null -w '%{http_code}' -d '{"username":"xdccgetarr","password":"wrong"}' "$V/login")
	[[ $code == 403 ]] || fail "v1 login without X-Requested-With answers HTTP $code"
done
headers=$(json_post -o /dev/null -D - -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat","rememberMe":true}' "$V/login" | tr -d '\r')
grep -q '^HTTP/1\.[01] 204' <<<"$headers" || fail "v1 login: $(head -1 <<<"$headers")"
set_cookie=$(grep -i '^set-cookie: *xg\.password=' <<<"$headers" || true)
# a signed ticket of 7 days, kept by the browser with Remember Me only
[[ $set_cookie =~ xg\.password=2\.[0-9a-f]{32}\.[0-9]+\.[0-9]+\.1\.[0-9a-f]{64}\; && $set_cookie == *"; HttpOnly"* && $set_cookie == *"; SameSite=Strict"* && $set_cookie == *"Max-Age=604800"* && $set_cookie != *Secure* ]] \
	|| fail "v1 login cookie: $set_cookie"
[[ $cookie =~ ^2\.[0-9a-f]{32}\.[0-9]+\.[0-9]+\.0\.[0-9a-f]{64}$ ]] || fail "v1 login cookie without Remember Me: $cookie"
set_cookie=$(json_post -o /dev/null -D - -H 'X-Forwarded-Proto: https' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$V/login" | tr -d '\r' | grep -i '^set-cookie:' || true)
[[ $set_cookie == *"; Secure"* ]] || fail "v1 login behind a TLS proxy sets no Secure cookie: $set_cookie"
echo "ok   v1 login: 401 with a wrong username or password, an HttpOnly SameSite=Strict cookie with the right ones"

[[ $(curl -sS "$V/auth") == '{"loggedIn":false,"authenticationMethod":"forms","loginRequired":true}' ]] || fail "v1 auth without cookie: $(curl -sS "$V/auth")"
[[ $(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/auth") == '{"loggedIn":true,"authenticationMethod":"forms","loginRequired":true,"passwordIsDefault":true}' ]] || fail "v1 auth with cookie (the lab keeps the default password)"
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
# a logout with a cookie ends its login: a copy of the cookie is refused afterwards
copied=$(json_post -o /dev/null -D - -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$V/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p')
[[ $copied != "$cookie" ]] || fail "two logins got the same cookie"
[[ $(curl -sS -o /dev/null -w '%{http_code}' -b "xg.password=$copied" -H 'X-Requested-With: lab' "$V/system/status") == 200 ]] || fail "the copied cookie logs in before the logout"
[[ $(curl -sS -o /dev/null -w '%{http_code}' -X POST -b "xg.password=$copied" -H 'X-Requested-With: lab' "$V/logout") == 204 ]] || fail "v1 logout with the cookie"
code=$(curl -sS -o /dev/null -w '%{http_code}' -b "xg.password=$copied" -H 'X-Requested-With: lab' "$V/system/status")
[[ $code == 401 ]] || fail "a copy of a logged-out cookie answers HTTP $code"
echo "ok   v1 logout clears the cookie and ends its login, copies of the cookie too"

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
# the event of the refused download carries the reason of the log
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/notifications?level=error&pageSize=500")
python3 - "$answer" <<'PY'
import json, sys
reasons = {r["objectName1"]: r["reason"] or "" for r in json.loads(sys.argv[1])["records"] if r["type"] == "botConnectFailed"}
refuse = reasons.get("Refuse.Show.S01E01.720p.mkv", "")
ok = refuse.startswith("attempt 3 of 3 failed (") and "refused" in refuse
print(("ok   " if ok else "FAIL ") + "v1 event of the refused download, with its reason: " + json.dumps(reasons)[:400])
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

# XG's own history: a download started by hand is in it too, the apps' jobs stay in it
# after the apps removed them, and Clear empties it but not what the apps see
guid=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/release?term=good%20show" | python3 -c 'import json, sys; print(next(r["guid"] for r in json.load(sys.stdin) if r["title"] == "Good.Show.S01E01.720p.mkv"))')
json_post -o /dev/null -b "xg.password=$cookie" -H "X-Requested-With: lab" -d "{\"guid\":\"$guid\"}" "$V/release"
v1_history() {
	curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/history?pageSize=500$1"
}
for i in $(seq 1 20); do
	[[ $(v1_history "&filter=manual") == *'"status":"completed"'* ]] && break
	sleep 1
done
sab_jobs() {
	curl -sS "$U/sabnzbd/api?mode=history&apikey=$K" | grep -o '"nzo_id"' | wc -l
}
jobs=$(sab_jobs)
first=$(curl -sS "$U/sabnzbd/api?mode=history&apikey=$K" | python3 -c 'import json, sys; print(json.load(sys.stdin)["history"]["slots"][0]["nzo_id"])')
curl -sS -o /dev/null "$U/sabnzbd/api?mode=history&name=delete&value=$first&apikey=$K"
[[ $(sab_jobs) == $((jobs - 1)) ]] || fail "the app did not remove its job $first"
python3 - "$(v1_history "")" "$first" <<'PY'
import json, sys
page = json.loads(sys.argv[1])
records = page["records"]
manual = [r for r in records if r["manual"]]
ok = len(manual) == 1 and manual[0]["status"] == "completed" and manual[0]["nzoId"] is None and manual[0]["storage"].endswith(".mkv")
ok = ok and any(r["nzoId"] == sys.argv[2] for r in records)
ok = ok and all(r["bot"] and r["network"] and r["duration"] is not None for r in records)
print(("ok   " if ok else "FAIL ") + "v1 history: by hand too, and after the app removed its job: " + json.dumps(manual)[:400])
sys.exit(0 if ok else 1)
PY
code=$(curl -sS -o /dev/null -w '%{http_code}' -X DELETE -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/history")
[[ $code == 204 && $(v1_history "") == *'"totalRecords":0'* && $(sab_jobs) == $((jobs - 1)) ]] || fail "v1 DELETE /history answers HTTP $code: $(v1_history "")"
echo "ok   v1 DELETE /history empties XG's history, not the apps'"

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

# The security settings (Settings › General › Security and Host): allowed hosts
# refuse every other Host, local addresses skip the login but not the CSRF header
# nor the API key of the compat APIs, Basic asks the browser for the password, and
# the URL base moves everything below it. A lock-out is undone by editing xg.config.
CONFIG="$STATE/home/.config/XG/xg.config"
setting() {
	python3 - "$CONFIG" "$1" "$2" <<'PY'
import sys, xml.etree.ElementTree as ET
path, name, value = sys.argv[1:4]
tree = ET.parse(path)
section = tree.getroot().find("userSettings/XG.Config.Properties.Settings")
node = next((s for s in section.findall("setting") if s.get("name") == name), None)
if node is None:
    node = ET.SubElement(section, "setting", {"name": name, "serializeAs": "String"})
    ET.SubElement(node, "value")
node.find("value").text = value or None
tree.write(path, encoding="utf-8", xml_declaration=True)
PY
}
# stops XG the way a container stop does, before xg.config is edited
stop_xg() {
	echo quit >>"$STATE/cmd"
	for i in $(seq 1 60); do
		pgrep -f "XgLab\.(exe|dll|rust)" >/dev/null || return 0
		sleep 1
	done
	fail "XG did not stop"
}
start_xg() {
	LAB_XG_ONLY=1 "$LAB/run.sh" "$XG" "$LAB/scenarios/arr.json" "$STATE" >/dev/null
	for i in $(seq 1 30); do
		[[ $(curl -sS -m 2 -o /dev/null -w '%{http_code}' "$1" 2>/dev/null) == 200 ]] && return 0
		sleep 1
	done
	fail "XG did not answer $1 after the restart"
}
login() {
	curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$1/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p'
}
config_put() {
	curl -sS -w '\n%{http_code}' -X PUT -H 'Content-Type: application/json' -H 'X-Requested-With: lab' "$@"
}
code_of() { curl -sS -o /dev/null -w '%{http_code}' "$@"; }

cookie=$(login "$U")
[[ -n $cookie ]] || fail "no v1 login cookie for the security settings"
answer=$(curl -sS -b "xg.password=$cookie" -H "X-Requested-With: lab" "$V/config")
[[ $answer == *'"authenticationMethod":"forms"'* && $answer == *'"authenticationRequired":"enabled"'* && $answer == *'"trustedNetworks":[]'* \
	&& $answer == *'"allowedHosts":[]'* && $answer == *'"certificateValidation":"enabled"'* && $answer != *allowedNetworks* && $answer != *trustedHostNames* \
	&& $answer == *'"clientAddress":"127.0.0.1"'* && $answer == *'"urlBase":""'* && $answer == *'"bindAddress":"*"'* ]] || fail "v1 security settings: $answer"
echo "ok   v1 config has the security and host settings, at Sonarr's defaults, and the caller as XG sees it"

answer=$(config_put -b "xg.password=$cookie" -d '{"allowedHosts":["xg.example.com"]}' "$V/config")
[[ $(tail -1 <<<"$answer") == 400 && $answer == *'"confirmationRequired":true'* && $answer == *'(127.0.0.1) is not in the new Allowed Hosts'* ]] || fail "allowed hosts without the page's host, not confirmed: $answer"
[[ $(code_of "$U/") == 200 ]] || fail "a refused change of the allowed hosts was applied"
answer=$(config_put -b "xg.password=$cookie" -d '{"allowedHosts":["xg.example.com"],"confirm":true}' "$V/config")
[[ $(tail -1 <<<"$answer") == 200 ]] || fail "allowed hosts, confirmed: $answer"
for path in / /settings/general /assets/lab.js /api/v1/auth /api/v1/system/status "/sabnzbd/api?mode=version" "/newznab/api?t=caps&apikey=$K" /signalr/messages/negotiate; do
	headers=$(curl -sS -o /dev/null -D - -b "xg.password=$cookie" -H "X-Requested-With: lab" "$U$path" | tr -d '\r')
	grep -q '^HTTP/1\.[01] 400' <<<"$headers" || fail "$path under 127.0.0.1, not an allowed host: $(head -1 <<<"$headers")"
	grep -qi '^X-Frame-Options: DENY' <<<"$headers" || fail "the 400 of $path has no frame headers"
done
[[ $(code_of -H "Host: xg.example.com:15556" "$U/") == 200 ]] || fail "the allowed host gets no answer"
grep -q "refused the host '127.0.0.1' of 127.0.0.1: not in the Allowed Hosts" "$STATE/xg.log" || fail "the refused host is not logged"
echo "ok   allowed hosts xg.example.com: 127.0.0.1 gets a 400 for everything, once the change was confirmed"
stop_xg
setting AllowedHosts ""
start_xg "$U/"
cookie=$(login "$U")
[[ -n $cookie ]] || fail "no login after undoing the lock-out in xg.config"
echo "ok   the lock-out is undone by emptying AllowedHosts in xg.config and restarting"

# Sonarr's Remember Me, lockout and reset: the login lasts over a restart (the key of
# xg.sessionkey), 5 failures lock the address out, a token of the log resets the password
remembered=$(json_post -o /dev/null -D - -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat","rememberMe":true}' "$V/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f.]*\);.*/\1/p')
stop_xg
start_xg "$U/"
[[ $(code_of -b "xg.password=$remembered" -H "X-Requested-With: lab" "$V/system/status") == 200 ]] || fail "the login does not last over a restart"
[[ $(stat -c %a "$STATE/home/.config/XG/xg.sessionkey") == 600 && $(stat -c %s "$STATE/home/.config/XG/xg.sessionkey") == 32 ]] || fail "xg.sessionkey: $(ls -l "$STATE/home/.config/XG/xg.sessionkey")"
for i in 1 2 3 4; do
	[[ $(json_post -o /dev/null -w '%{http_code}' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"wrong"}' "$V/login") == 401 ]] || fail "wrong login $i"
done
answer=$(json_post -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"wrong"}' "$V/login")
[[ $answer == *'"message":"Too many failed sign in attempts. Please try again in 5:00."'* && $answer == *'"lockoutUntil":'* ]] || fail "the 5th failure: $answer"
[[ $(json_post -o /dev/null -w '%{http_code}' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"xgisgreat"}' "$V/login") == 401 ]] || fail "locked out, the right password logs in"
grep -q 'Auth-Failure ip 127.0.0.1' "$STATE/xg.log" && grep -q 'Auth-Lockout ip 127.0.0.1' "$STATE/xg.log" || fail "no Auth-Failure and Auth-Lockout in the log"
# in memory, as Sonarr's: a restart ends it
stop_xg
start_xg "$U/"
[[ $(curl -sS -X POST -H 'X-Requested-With: lab' "$V/reset-password/request") == '{"tokenUnavailable":false}' ]] || fail "no reset token written"
token=$(grep -o 'Auth-ResetRequested ip 127.0.0.1 token: [A-Za-z0-9]* valid for 15 minutes' "$STATE/xg.log" | tail -1 | sed 's/.*token: \([A-Za-z0-9]*\) valid.*/\1/')
[[ ${#token} == 20 ]] || fail "no reset token in the log: '$token'"
[[ $(curl -sS -X POST -H 'X-Requested-With: lab' "$V/reset-password/request") == '{"tokenUnavailable":true}' ]] || fail "a second reset token within a minute"
reset() { json_post -o /dev/null -w '%{http_code}' -H 'X-Requested-With: lab' -d "{\"token\":\"$1\",\"username\":\"xdccgetarr\",\"password\":\"lab reset one\",\"passwordConfirmation\":\"lab reset one\"}" "$V/reset-password"; }
[[ $(reset "$token") == 204 ]] || fail "the reset with the token of the log"
[[ $(reset "$token") == 401 ]] || fail "the token of the log was taken twice"
[[ $(code_of -b "xg.password=$remembered" -H "X-Requested-With: lab" "$V/system/status") == 401 ]] || fail "a login before the reset still works"
[[ $(json_post -o /dev/null -w '%{http_code}' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"lab reset one"}' "$V/login") == 204 ]] || fail "no login with the reset password"
grep -q "Auth-PasswordReset ip 127.0.0.1 username 'xdccgetarr'" "$STATE/xg.log" || fail "no Auth-PasswordReset in the log"
echo "ok   Remember Me lasts over a restart, 5 failures lock out (the right password too), a token of the log resets the password once"

# the web password as Sonarr keeps it: one in plain text in xg.config (an older XG, an old
# backup) is hashed at the start, and an emptied one is the default again
stop_xg
setting Password "lab plain one"
setting PasswordSalt ""
start_xg "$U/"
grep -q 'lab plain one' "$CONFIG" && fail "xg.config still holds the web password in plain text"
grep -q '<value>220000</value>' "$CONFIG" || fail "xg.config has no hash of 220,000 iterations"
[[ -z $(login "$U") ]] || fail "the default password logs in while xg.config has another"
[[ $(json_post -o /dev/null -w '%{http_code}' -H 'X-Requested-With: lab' -d '{"username":"xdccgetarr","password":"lab plain one"}' "$V/login") == 204 ]] || fail "no login with the hashed password"
stop_xg
setting Password ""
start_xg "$U/"
cookie=$(login "$U")
[[ -n $cookie ]] || fail "no login with the default password once Password is emptied"
echo "ok   a web password in plain text in xg.config is hashed at the start; emptied, it is the default again"

answer=$(config_put -b "xg.password=$cookie" -d '{"authenticationRequired":"disabledForLocalAddresses"}' "$V/config")
[[ $(tail -1 <<<"$answer") == 400 && $answer == *'no longer required from local addresses'* ]] || fail "no login for local addresses, not confirmed: $answer"
answer=$(config_put -b "xg.password=$cookie" -d '{"authenticationRequired":"disabledForLocalAddresses","confirm":true}' "$V/config")
[[ $(tail -1 <<<"$answer") == 200 ]] || fail "no login for local addresses, confirmed: $answer"
[[ $(code_of -H "X-Requested-With: lab" "$V/system/status") == 200 ]] || fail "v1 status from a local address needs the cookie"
[[ $(code_of "$V/system/status") == 403 ]] || fail "v1 status from a local address without X-Requested-With is no 403"
[[ $(curl -sS "$V/auth") == '{"loggedIn":true,"authenticationMethod":"forms","loginRequired":false,"passwordIsDefault":true}' ]] || fail "v1 auth from a local address: $(curl -sS "$V/auth")"
[[ $(code_of -X POST "$U/signalr/messages/negotiate?negotiateVersion=1") == 200 ]] || fail "the hub from a local address needs the cookie"
answer=$(curl -sS "$U/sabnzbd/api?mode=queue&output=json")
[[ $answer == *'"status":false'* && $answer == *'API Key Required'* ]] || fail "SABnzbd from a local address without apikey: $answer"
[[ $(curl -sS "$U/newznab/api?t=search&q=good") == *'code="100"'* ]] || fail "Newznab from a local address without apikey answers"
# behind the proxy on this host, always a known one: the client it names decides
[[ $(code_of -H "X-Requested-With: lab" -H "X-Forwarded-For: 203.0.113.5" "$V/system/status") == 401 ]] || fail "a client on the internet named by the proxy skips the login"
[[ $(code_of -H "X-Requested-With: lab" -H "X-Forwarded-For: 192.168.1.5" "$V/system/status") == 200 ]] || fail "a local client named by the proxy needs the login"
[[ $(code_of -H "X-Requested-With: lab" -H "X-Forwarded-For: 192.168.1.5, 203.0.113.5" "$V/system/status") == 401 ]] || fail "what no known proxy vouches for skips the login"
# as in Sonarr: without Allowed Hosts any name gets in, and the health check says so
[[ $(code_of -H "Host: evil.example:15556" -H "X-Requested-With: lab" "$V/system/status") == 200 ]] || fail "a local address under any name"
[[ $(curl -sS -H "X-Requested-With: lab" "$V/health") == *'Allowed Hosts is not configured'* ]] || fail "no health warning without Allowed Hosts"
echo "ok   no login from local addresses: v1 status passes without the cookie, still needs X-Requested-With; SABnzbd and Newznab still need the key"

# the settings of XG 4.0 become Sonarr's at the next start
stop_xg
setting AuthenticationRequired DisabledForTrustedNetworks
setting AllowedNetworks "10.0.0.0/8"
setting TrustedHostNames "xg.example.com"
setting TrustedNetworks "10.0.0.0/8,127.0.0.0/8"
setting SecuritySettingsVersion 0
# with Allowed Hosts: without them the login would be required everywhere
setting AllowedHosts "localhost,127.0.0.1"
start_xg "$U/"
grep -q "AuthenticationRequired DisabledForTrustedNetworks is now DisabledForLocalAddresses" "$STATE/xg.log" || fail "the requirement of XG 4.0 is not migrated"
grep -q "AllowedNetworks '10.0.0.0/8' is dropped" "$STATE/xg.log" || fail "the allowed networks are not dropped"
grep -q "TrustedHostNames 'xg.example.com' is dropped" "$STATE/xg.log" || fail "the trusted host names are not dropped"
grep -q "TrustedNetworks '10.0.0.0/8,127.0.0.0/8' is dropped" "$STATE/xg.log" || fail "the trusted networks of XG 4.0 are not dropped"
grep -q "<value>DisabledForLocalAddresses</value>" "$CONFIG" || fail "the migration is not saved in xg.config"
[[ $(code_of -H "X-Requested-With: lab" "$V/system/status") == 200 ]] || fail "the migrated requirement does not skip the login from 127.0.0.1"
echo "ok   the settings of XG 4.0: DisabledForTrustedNetworks becomes DisabledForLocalAddresses, the dropped lists are logged"

answer=$(config_put -d '{"authenticationMethod":"basic","authenticationRequired":"enabled","confirm":true}' "$V/config")
[[ $(tail -1 <<<"$answer") == 200 ]] || fail "Basic, confirmed: $answer"
headers=$(curl -sS -o /dev/null -D - "$U/" | tr -d '\r')
grep -q '^HTTP/1\.[01] 401' <<<"$headers" && grep -q '^WWW-Authenticate: Basic realm="XDCCGetarr"' <<<"$headers" || fail "Basic: $headers"
[[ $(code_of -u xdccgetarr:xgisgreat "$U/") == 200 ]] || fail "Basic with the username and the web password"
[[ $(code_of -u XdccGetarr:xgisgreat -H "X-Requested-With: lab" "$V/system/status") == 200 ]] || fail "v1 with Basic"
failures=$(grep -c "Auth-Failure ip 127.0.0.1" "$STATE/xg.log" || true)
[[ $(code_of -u xdccgetarr:wrong "$U/") == 401 ]] || fail "Basic with a wrong password"
[[ $(code_of -u lab:xgisgreat "$U/") == 401 ]] || fail "Basic with a wrong username"
[[ $(grep -c "Auth-Failure ip 127.0.0.1" "$STATE/xg.log") -gt $failures ]] || fail "a wrong Basic password is not logged"
[[ $(curl -sS "$U/sabnzbd/api?mode=version&output=json") == '{"version":"4.3.0"}' ]] || fail "SABnzbd asks for Basic"
answer=$(config_put -u xdccgetarr:xgisgreat -d '{"authenticationMethod":"forms"}' "$V/config")
[[ $(tail -1 <<<"$answer") == 200 ]] || fail "back to Forms: $answer"
[[ $(code_of "$U/") == 200 ]] || fail "the UI after going back to Forms"
echo "ok   Basic: 401 with WWW-Authenticate until the username and the web password come, never for the compat APIs"

cookie=$(login "$U")
answer=$(config_put -b "xg.password=$cookie" -d '{"urlBase":"xg/","instanceName":"Lab XG"}' "$V/config")
[[ $(tail -1 <<<"$answer") == 200 && $answer == *'"urlBase":"/xg"'* ]] || fail "URL base: $answer"
# the host settings wait for the restart
[[ $(code_of "$V/auth") == 200 ]] || fail "the URL base took effect before the restart"
stop_xg
start_xg "$U/xg/"
page=$(curl -sS "$U/xg/networks")
[[ $page == *'<base href="/xg/" />'* && $page == *'<title>Lab XG</title>'* ]] || fail "the UI below /xg: $page"
[[ $(curl -sS "$U/xg/assets/lab.js") == *lab-asset* ]] || fail "the UI's files below /xg"
answer=$(curl -sS -o /dev/null -w '%{http_code} %{redirect_url}' "$U/")
[[ $answer == "302 $U/xg/" ]] || fail "/ with a URL base: $answer"
answer=$(curl -sS -o /dev/null -w '%{http_code} %{redirect_url}' "$U/xg/v2/networks")
[[ $answer == "302 $U/xg/networks" ]] || fail "/xg/v2/networks: $answer"
for path in /api/v1/auth /networks "/sabnzbd/api?mode=version"; do
	[[ $(code_of "$U$path") == 404 ]] || fail "$path answers outside the URL base"
done
[[ $(curl -sS "$U/xg/api/v1/auth") == *'"loggedIn":false'* ]] || fail "v1 auth below /xg"
cookie=$(login "$U/xg")
[[ -n $cookie && $(code_of -b "xg.password=$cookie" -H "X-Requested-With: lab" "$U/xg/api/v1/system/status") == 200 ]] || fail "v1 login below /xg"
[[ $(curl -sS "$U/xg/sabnzbd/api?mode=version&output=json") == '{"version":"4.3.0"}' ]] || fail "SABnzbd below /xg"
link=$(curl -sS "$U/xg/newznab/api?t=search&q=good%20show&apikey=$K" | grep -o '<link>[^<]*t=get[^<]*' | head -1)
[[ $link == "<link>$U/xg/newznab/api?t=get"* ]] || fail "Newznab links below /xg: $link"
echo "ok   URL base /xg: the UI (its <base href> and the instance name) and the APIs answer below it, / leads there"
