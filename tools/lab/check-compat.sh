#!/usr/bin/env bash
# Pins what the Newznab and SABnzbd compatibility APIs answer Prowlarr, Sonarr
# and Radarr, so that a new library or runtime can be shown to give them the
# same answers.
#
#   tools/lab/check-compat.sh [--record] <xg build dir>
#
# A lab XG on a network of its own (scenarios/compat.json: a bot that sends and
# one that never answers) gets a fixed list of requests: caps, RSS feeds,
# searches, pages, NZBs and errors of the Newznab API; version, config, addfile,
# addurl, queue, history, retry, deletes and errors of the SABnzbd API, with one
# job completed, one failed and two queued. The status, the headers a client
# reads and the body of every answer are compared with
# tools/lab/compat/<api>/<name>.txt. Only what changes from run to run is
# replaced: packet GUIDs by {packet:BOT#PACK}, job ids by {job:N} in the order
# they first appear, the API key by {apikey}, the state folder by {state},
# publish dates by {date}, the finish and download times of the history by
# {unixtime} and {seconds}.
#
# Expected: no difference. --record writes the answers into tools/lab/compat/
# instead. Every run keeps its answers, the raw responses and the logs in
# $XG_COMPAT_OUT (default: a new temporary folder).
set -euo pipefail
RECORD=
if [[ ${1:-} == --record ]]; then
	RECORD=1
	shift
fi
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(realpath "$(mktemp -d)")"
OUT="$(realpath -m "${XG_COMPAT_OUT:-$(mktemp -d)}")"
K="${XG_LAB_API_KEY:-0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b}"
U="http://127.0.0.1:15556"
N="$U/newznab/api"
S="$U/sabnzbd/api"
# fixed, so they read the same in every answer
WRONG_KEY="11111111-2222-4333-8444-555555555555"
UNKNOWN="00000000-0000-4000-8000-0000000000aa"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
# tv downloads get their own folder, the other categories stay in the download folder
export XG_CATEGORY_FOLDERS=tv
# the silent bot's jobs stay queued for the whole check (15 minutes)
unset XG_COMPAT_SILENT_BOT_SECONDS
rm -rf "$OUT/raw" "$OUT/answers" "$OUT/nzb"
mkdir -p "$OUT/raw" "$OUT/answers" "$OUT/nzb"
trap 'cp "$STATE/xg.log" "$STATE/irc.log" "$OUT/" 2>/dev/null || true; "$LAB/stop.sh" "$STATE"' EXIT

fail() {
	echo "FAIL $*"
	tail -20 "$STATE/xg.log" 2>/dev/null || true
	exit 1
}

ready() {
	for i in $(seq 1 30); do
		curl -sS -m 2 -o /dev/null "$S?mode=version" 2>/dev/null && return 0
		sleep 1
	done
	return 1
}

# ask <api> <name> <curl arguments>: one request, its answer kept for the comparison;
# FORM=... describes a multipart upload in the request line
n=0
ask() {
	local api="$1" name="$2"
	shift 2
	n=$((n + 1))
	ANSWER="$OUT/raw/$(printf %03d "$n")"
	printf '%s/%s\n' "$api" "$name" >"$ANSWER.request"
	: >"$ANSWER.body"
	curl -sS -m 90 -H 'Expect:' -D "$ANSWER.headers" -o "$ANSWER.body" -w '%{method} %{url_effective}\n' "$@" >>"$ANSWER.request" \
		|| fail "$api $name: no answer"
	printf '%s\n' "${FORM:-}" >>"$ANSWER.request"
}

# the download link of the item titled $2 in the Newznab answer $1
link() {
	python3 - "$1" "$2" <<'PY'
import sys, xml.etree.ElementTree as ET
links = [i.findtext("link") for i in ET.parse(sys.argv[1]).getroot().iter("item") if i.findtext("title") == sys.argv[2]]
print(links[0] if links else "")
PY
}

job() {
	grep -o 'XG_[0-9a-f]*' "$ANSWER.body" | head -1 || true
}

sab_history() {
	curl -sS -m 10 "$S?mode=history&apikey=$K&output=json"
}

"$LAB/run.sh" "$XG" "$LAB/scenarios/compat.json" "$STATE" >/dev/null
if ! ready; then
	# the first start can crash creating xgsnapshots.db, the second works
	"$LAB/stop.sh" "$STATE"; "$LAB/run.sh" "$XG" "$LAB/scenarios/compat.json" "$STATE" >/dev/null
	ready || fail "XG did not start"
fi

# the packets with their GUIDs, through the web API v1, once the last one is announced
cookie=$(curl -sS -o /dev/null -D - -H 'Content-Type: application/json' -d '{"password":"xgisgreat"}' "$U/api/v1/login" | tr -d '\r' | sed -n 's/^[Ss]et-[Cc]ookie: *xg\.password=\([0-9a-f]*\);.*/\1/p')
[[ -n "$cookie" ]] || fail "no v1 login cookie"
for i in $(seq 1 90); do
	curl -sS -m 10 -b "xg.password=$cookie" -H "X-Requested-With: lab" "$U/api/v1/packets?offline=true&pageSize=500" >"$OUT/packets.json" || true
	grep -q '"Compat.Silent.S01E01.720p.mkv"' "$OUT/packets.json" && break
	sleep 1
done
grep -q '"Compat.Silent.S01E01.720p.mkv"' "$OUT/packets.json" || fail "the bots did not announce their packets: $(cat "$OUT/packets.json")"
sleep 2

# --- Newznab, as Prowlarr's Generic Newznab indexer asks ---
ask newznab caps "$N?t=caps&apikey=$K"
# the RSS sync: no query, newest first
ask newznab rss-search "$N?t=search&cat=2000,5000&extended=1&apikey=$K&offset=0&limit=100"
rss="$ANSWER.body"
ask newznab rss-tvsearch "$N?t=tvsearch&cat=5000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab rss-movie "$N?t=movie&cat=2000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab search-no-query "$N?t=search&apikey=$K"
ask newznab search "$N?t=search&q=Compat%20Show&cat=5000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab search-no-category "$N?t=search&q=compat%20movie&apikey=$K"
ask newznab search-accent "$N?t=search&q=caf%C3%A9&apikey=$K"
ask newznab tvsearch-episode "$N?t=tvsearch&q=Compat%20Show&season=1&ep=2&cat=5000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab tvsearch-episode-2x02 "$N?t=tvsearch&q=Compat%20Show&season=2&ep=2&cat=5000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab tvsearch-season "$N?t=tvsearch&q=Compat%20Show&season=2&cat=5000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab tvsearch-nothing "$N?t=tvsearch&q=Missing%20Show&season=1&ep=1&cat=5000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab movie "$N?t=movie&q=Compat%20Movie%202021&cat=2000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab movie-excluded-word "$N?t=movie&q=Compat%20Movie%202021%20-cam&cat=2000&extended=1&apikey=$K&offset=0&limit=100"
ask newznab page-1 "$N?t=search&q=compat&apikey=$K&offset=0&limit=2"
ask newznab page-2 "$N?t=search&q=compat&apikey=$K&offset=2&limit=2"
ask newznab page-past-end "$N?t=search&q=compat&apikey=$K&offset=8&limit=2"

good=$(link "$rss" "Compat.Show.S01E01.720p.mkv")
cafe=$(link "$rss" "Tom.&.Jerry's.Café.2019.720p.mkv")
silent_movie=$(link "$rss" "Compat.Silent.Movie.2020.1080p.mkv")
silent_show=$(link "$rss" "Compat.Silent.S01E01.720p.mkv")
[[ -n $good && -n $cafe && -n $silent_movie && -n $silent_show ]] || fail "download links missing from the RSS feed: $(cat "$rss")"
id=$(sed -n 's/.*[?&]id=\([0-9a-f-]*\).*/\1/p' <<<"$good")
ask newznab get "$good"
cp "$ANSWER.body" "$OUT/nzb/good.nzb"
ask newznab get-non-ascii "$cafe"
curl -sS -m 10 -o "$OUT/nzb/silent-movie.nzb" "$silent_movie"

ask newznab error-no-apikey "$N?t=caps"
ask newznab error-wrong-apikey "$N?t=caps&apikey=$WRONG_KEY"
ask newznab error-no-function "$N?apikey=$K"
ask newznab error-unknown-function "$N?t=details&id=$id&apikey=$K"
ask newznab error-get-no-id "$N?t=get&apikey=$K"
ask newznab error-get-bad-id "$N?t=get&id=nope&apikey=$K"
ask newznab error-get-unknown-id "$N?t=get&id=$UNKNOWN&apikey=$K"
ask newznab error-get-changed "$N?t=get&id=$id&v=000000000000&apikey=$K"
ask newznab error-bad-offset "$N?t=search&q=compat&offset=-1&apikey=$K"

# --- SABnzbd, as the download client of Sonarr, Radarr and Prowlarr asks ---
ask sabnzbd version "$S?mode=version&output=json"
ask sabnzbd error-no-apikey "$S?mode=queue&output=json"
ask sabnzbd error-wrong-apikey "$S?mode=queue&apikey=$WRONG_KEY&output=json"
ask sabnzbd error-no-mode "$S?apikey=$K&output=json"
ask sabnzbd error-unknown-mode "$S?mode=pause&apikey=$K&output=json"
ask sabnzbd get_config "$S?mode=get_config&apikey=$K&output=json"
ask sabnzbd get_cats "$S?mode=get_cats&apikey=$K&output=json"
ask sabnzbd fullstatus "$S?mode=fullstatus&skip_dashboard=1&apikey=$K&output=json"
ask sabnzbd queue-empty "$S?mode=queue&start=0&limit=0&apikey=$K&output=json"
ask sabnzbd history-empty "$S?mode=history&start=0&limit=60&apikey=$K&output=json"

# the NZB as a multipart file, everything else in the query
FORM="name=@Compat.Show.S01E01.720p.mkv.nzb" ask sabnzbd addfile \
	-F "name=@$OUT/nzb/good.nzb;type=application/x-nzb;filename=Compat.Show.S01E01.720p.mkv.nzb" "$S?mode=addfile&cat=tv&priority=-100&apikey=$K&output=json"
job_good=$(job)
FORM="nzbfile=@Compat.Silent.Movie.2020.1080p.mkv.nzb" ask sabnzbd addfile-nzbfile \
	-F "nzbfile=@$OUT/nzb/silent-movie.nzb;type=application/x-nzb;filename=Compat.Silent.Movie.2020.1080p.mkv.nzb" "$S?mode=addfile&cat=movies&priority=-100&apikey=$K&output=json"
job_movie=$(job)
# the same release again while its job is active
FORM="nzbfile=@Compat.Silent.Movie.2020.1080p.mkv.nzb" ask sabnzbd addfile-again \
	-F "nzbfile=@$OUT/nzb/silent-movie.nzb;type=application/x-nzb;filename=Compat.Silent.Movie.2020.1080p.mkv.nzb" "$S?mode=addfile&cat=movies&priority=-100&apikey=$K&output=json"
# Prowlarr's redirect: the Newznab link instead of the NZB, in a category XG does not have yet
ask sabnzbd addurl -G -d mode=addurl --data-urlencode "name=$silent_show" -d "cat=anime&priority=-100&apikey=$K&output=json" "$S"
job_show=$(job)
[[ -n $job_good && -n $job_movie && -n $job_show ]] || fail "addfile or addurl returned no job"

ask sabnzbd addfile-no-file "$S?mode=addfile&cat=tv&apikey=$K&output=json"
printf '<?xml version="1.0" encoding="utf-8"?>\n<html />\n' >"$OUT/nzb/not-an-nzb.nzb"
FORM="name=@not-an-nzb.nzb" ask sabnzbd addfile-not-an-nzb \
	-F "name=@$OUT/nzb/not-an-nzb.nzb;type=application/x-nzb" "$S?mode=addfile&cat=tv&apikey=$K&output=json"
sed "s/$id/$UNKNOWN/g" "$OUT/nzb/good.nzb" >"$OUT/nzb/unknown-packet.nzb"
FORM="name=@unknown-packet.nzb" ask sabnzbd addfile-unknown-packet \
	-F "name=@$OUT/nzb/unknown-packet.nzb;type=application/x-nzb" "$S?mode=addfile&cat=tv&apikey=$K&output=json"
sed 's/Compat\.Show\.S01E01\.720p\.mkv/Compat.Show.S01E09.720p.mkv/g' "$OUT/nzb/good.nzb" >"$OUT/nzb/changed.nzb"
FORM="name=@changed.nzb" ask sabnzbd addfile-changed \
	-F "name=@$OUT/nzb/changed.nzb;type=application/x-nzb" "$S?mode=addfile&cat=tv&apikey=$K&output=json"
ask sabnzbd addurl-no-url "$S?mode=addurl&cat=tv&apikey=$K&output=json"
for test in "not-xg http://indexer.example/getnzb/1.nzb" "bad-id $N?t=get&id=nope&apikey=$K" \
	"unknown-packet $N?t=get&id=$UNKNOWN&apikey=$K" "changed $N?t=get&id=$id&v=000000000000&apikey=$K"; do
	ask sabnzbd "addurl-${test%% *}" -G -d mode=addurl --data-urlencode "name=${test#* }" -d "cat=tv&apikey=$K&output=json" "$S"
done

for i in $(seq 1 90); do
	sab_history | grep -q '"status":"Completed"' && break
	sleep 1
done
sab_history | grep -q '"status":"Completed"' || fail "Compat.Show.S01E01.720p.mkv did not download: $(sab_history)"

# one completed, two queued at the silent bot
ask sabnzbd queue "$S?mode=queue&start=0&limit=0&apikey=$K&output=json"
ask sabnzbd queue-page "$S?mode=queue&start=1&limit=1&apikey=$K&output=json"
ask sabnzbd queue-category "$S?mode=queue&category=anime&apikey=$K&output=json"
ask sabnzbd history "$S?mode=history&start=0&limit=60&apikey=$K&output=json"
ask sabnzbd get_config-with-jobs "$S?mode=get_config&apikey=$K&output=json"
ask sabnzbd get_cats-with-jobs "$S?mode=get_cats&apikey=$K&output=json"

# the movie fails, as when it is stopped in XG
echo "disable LAB-COMPAT-SILENT 1" >>"$STATE/cmd"
for i in $(seq 1 30); do
	sab_history | grep -q '"status":"Failed"' && break
	sleep 1
done
sab_history | grep -q '"status":"Failed"' || fail "the job of Compat.Silent.Movie.2020.1080p.mkv did not fail: $(sab_history)"
ask sabnzbd history-failed "$S?mode=history&start=0&limit=60&apikey=$K&output=json"
ask sabnzbd history-page "$S?mode=history&start=1&limit=1&apikey=$K&output=json"
ask sabnzbd history-category "$S?mode=history&category=tv&apikey=$K&output=json"

ask sabnzbd retry-no-id "$S?mode=retry&apikey=$K&output=json"
ask sabnzbd retry-unknown "$S?mode=retry&value=XG_unknown&apikey=$K&output=json"
ask sabnzbd retry-completed "$S?mode=retry&value=$job_good&apikey=$K&output=json"
ask sabnzbd retry "$S?mode=retry&value=$job_movie&apikey=$K&output=json"
ask sabnzbd queue-retried "$S?mode=queue&start=0&limit=0&apikey=$K&output=json"

ask sabnzbd queue-delete "$S?mode=queue&name=delete&value=$job_show&del_files=1&apikey=$K&output=json"
ask sabnzbd queue-delete-with-unknown "$S?mode=queue&name=delete&value=$job_movie,XG_unknown&del_files=1&apikey=$K&output=json"
ask sabnzbd queue-delete-no-id "$S?mode=queue&name=delete&apikey=$K&output=json"
ask sabnzbd queue-deleted "$S?mode=queue&start=0&limit=0&apikey=$K&output=json"
ask sabnzbd history-delete "$S?mode=history&name=delete&value=$job_good&del_files=1&apikey=$K&output=json"
ask sabnzbd history-delete-no-id "$S?mode=history&name=delete&apikey=$K&output=json"
ask sabnzbd history-deleted "$S?mode=history&start=0&limit=60&apikey=$K&output=json"

# the answers without what changes from run to run
python3 - "$OUT/raw" "$OUT/answers" "$STATE" "$K" "$U" "$OUT/packets.json" <<'PY'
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
PY

if [[ -n $RECORD ]]; then
	rm -rf "$LAB/compat"
	cp -r "$OUT/answers" "$LAB/compat"
	echo "ok   recorded the $n answers in tools/lab/compat/"
	exit 0
fi
if diff -ru "$LAB/compat" "$OUT/answers"; then
	echo "ok   the $n answers of the Newznab and SABnzbd APIs are the recorded ones"
else
	echo "FAIL answers differ from tools/lab/compat/ (diff above); all of them are in $OUT/answers, --record writes them into tools/lab/compat/"
	exit 1
fi
