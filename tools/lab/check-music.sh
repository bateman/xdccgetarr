#!/usr/bin/env bash
# Lidarr through the Newznab and SABnzbd APIs, as it asks, directly or through
# Prowlarr: an album in an archive, a song, a music video and an episode.
#
#   tools/lab/check-music.sh <xg build dir>
#
# Expected: the caps have audio-search and Audio (3000); t=music (the RSS feed
# and the artist and album) and t=search in 3000 return the album and the song
# as Audio, never a video; a TV search no song; get_config has the category
# music; the album added in music completes in a folder of its own, which is
# its storage, and an episode in tv stays a file; deleting the album's job with
# its files deletes the folder.
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(realpath "$(mktemp -d)")"
K="${XG_LAB_API_KEY:-0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b}"
U="http://127.0.0.1:15556"
N="$U/newznab/api"
S="$U/sabnzbd/api"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
# XG's own default: music gets job folders
unset XG_JOB_FOLDER_CATEGORIES XG_CATEGORY_FOLDERS
trap 'status=$?; [[ $status -ne 0 ]] && tail -n 80 "$STATE/xg.log"; "$LAB/stop.sh" "$STATE"' EXIT
fail() { echo "FAIL: $*"; exit 1; }
ok() { echo "ok   $*"; }

ready() {
	for i in $(seq 1 30); do
		curl -sS -m 2 -o /dev/null "$S?mode=version" 2>/dev/null && return 0
		sleep 1
	done
	return 1
}

# "title categories" per item of a Newznab request
items() {
	curl -sS -m 90 "$N?$1&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
ns = "{http://www.newznab.com/DTD/2010/feeds/attributes/}"
for item in ET.parse(sys.stdin).getroot().iter("item"):
    cats = [a.get("value") for a in item.iter(ns + "attr") if a.get("name") == "category"]
    print(item.findtext("title"), ",".join(cats))'
}

# the download link of the item titled $2 of the Newznab request $1
link() {
	curl -sS -m 90 "$N?$1&apikey=$K" | python3 -c '
import sys, xml.etree.ElementTree as ET
print(next((i.findtext("link") for i in ET.parse(sys.stdin).getroot().iter("item") if i.findtext("title") == sys.argv[1]), ""))' "$2"
}

# field $2 of the history slot of job $1
slot() {
	curl -sS -m 10 "$S?mode=history&apikey=$K&output=json" | python3 -c '
import sys, json
slots = [s for s in json.load(sys.stdin)["history"]["slots"] if s["nzo_id"] == sys.argv[1]]
print(slots[0][sys.argv[2]] if slots else "")' "$1" "$2"
}

# addfile of the item titled $1, in category $2; prints the job id
add() {
	local url
	url=$(link "t=search&q=lab" "$1")
	[[ -n $url ]] || fail "no download link for $1"
	curl -sS -m 10 -o "$STATE/$1.nzb" "$url"
	curl -sS -m 10 -F "name=@$STATE/$1.nzb;type=application/x-nzb;filename=$1.nzb" "$S?mode=addfile&cat=$2&priority=-100&apikey=$K&output=json" \
		| python3 -c 'import sys, json; print(json.load(sys.stdin)["nzo_ids"][0])'
}

completed() {
	for i in $(seq 1 90); do
		[[ $(slot "$1" status) == Completed ]] && return 0
		sleep 1
	done
	return 1
}

"$LAB/run.sh" "$XG" "$LAB/scenarios/music.json" "$STATE" >/dev/null
ready || fail "XG did not start"
for i in $(seq 1 60); do
	[[ $(items "t=search&q=lab" | wc -l) -eq 4 ]] && break
	sleep 1
done
[[ $(items "t=search&q=lab" | wc -l) -eq 4 ]] || fail "the bot did not announce its packets: $(items "t=search&q=lab")"

ALBUM="Lab.Band-Lab.Album-2021-WEB-FLAC.zip"
SONG="Lab.Band-Other.Song-2022.flac"
VIDEO="Lab.Band-Lab.Album.Live-2021-1080p.mkv"
EPISODE="Lab.Show.S01E01.720p.mkv"

caps=$(curl -sS -m 10 "$N?t=caps&apikey=$K")
grep -q '<audio-search available="yes" supportedParams="q,artist,album" />' <<<"$caps" || fail "no audio-search in the caps: $caps"
grep -q '<category id="3000" name="Audio" />' <<<"$caps" || fail "no Audio category in the caps: $caps"
ok "caps: audio-search with q, artist and album, and Audio (3000)"

# Lidarr's RSS sync and test
got=$(items "t=music&cat=3000,3010,3030,3040&extended=1&offset=0&limit=100" | sort)
want=$(printf '%s 3000\n%s 3000\n' "$ALBUM" "$SONG" | sort)
[[ $got == "$want" ]] || fail "t=music RSS: $got"
ok "t=music RSS: the album and the song as Audio, no video"

got=$(items "t=music&cat=3000,3010,3030,3040&extended=1&offset=0&limit=100&q=&artist=Lab%20Band&album=Lab%20Album")
[[ $got == "$ALBUM 3000" ]] || fail "t=music with artist and album: $got"
ok "t=music with the artist and the album: the album"

# Lidarr's second tier, and Prowlarr's search in Audio
got=$(items "t=search&cat=3000,3010,3030,3040&extended=1&offset=0&limit=100&q=Lab%20Band%20Lab%20Album")
[[ $got == "$ALBUM 3000" ]] || fail "t=search in 3000: $got"
ok "t=search&cat=3000: the album as Audio"

got=$(items "t=tvsearch&cat=5000&q=Lab" | sort)
want=$(printf '%s 5000\n%s 5000\n%s 5000\n' "$ALBUM" "$VIDEO" "$EPISODE" | sort)
[[ $got == "$want" ]] || fail "t=tvsearch: $got"
ok "t=tvsearch: no song"

config=$(curl -sS -m 10 "$S?mode=get_config&apikey=$K&output=json")
python3 -c 'import sys, json; c = {x["name"]: x for x in json.load(sys.stdin)["config"]["categories"]}; sys.exit(0 if "music" in c and not c["music"]["dir"].endswith("*") else 1)' <<<"$config" \
	|| fail "get_config has no category music: $config"
ok "get_config: the category music, job folders on"

complete_dir=$(curl -sS -m 10 "$S?mode=fullstatus&apikey=$K&output=json" | python3 -c 'import sys, json; print(json.load(sys.stdin)["status"]["completedir"])')
album_job=$(add "$ALBUM" music)
episode_job=$(add "$EPISODE" tv)
completed "$album_job" || fail "the album did not complete: $(curl -sS "$S?mode=history&apikey=$K&output=json")"
completed "$episode_job" || fail "the episode did not complete: $(curl -sS "$S?mode=history&apikey=$K&output=json")"

folder="$complete_dir/Lab.Band-Lab.Album-2021-WEB-FLAC"
[[ $(slot "$album_job" storage) == "$folder" ]] || fail "the album's storage is $(slot "$album_job" storage), not $folder"
[[ $(stat -c %s "$folder/$ALBUM") == 1048576 ]] || fail "the album is not in its folder: $(ls -la "$folder" 2>&1)"
[[ $(slot "$album_job" category) == music ]] || fail "the album's category is $(slot "$album_job" category)"
ok "the album completed in its own folder, which is its storage"
[[ $(slot "$episode_job" storage) == "$complete_dir/$EPISODE" && -f "$complete_dir/$EPISODE" ]] || fail "the episode's storage is $(slot "$episode_job" storage)"
ok "the episode stays a file"

curl -sS -m 10 -o /dev/null "$S?mode=history&name=delete&value=$album_job&del_files=1&apikey=$K&output=json"
[[ ! -e $folder ]] || fail "the album's folder is still there: $(ls -la "$folder")"
[[ -d $complete_dir && -f "$complete_dir/$EPISODE" ]] || fail "more than the album's folder was deleted"
ok "deleting the album's job with its files deletes its folder, nothing else"
