#!/usr/bin/env bash
# Start and stop: XG answers, connects to the fake network, knows what the bots
# announce, stops when it is told to, and still knows it at the next start.
#
#   tools/lab/check-start.sh <xg build dir>
set -euo pipefail
XG="$1"
LAB="$(cd "$(dirname "$0")" && pwd)"
STATE="$(mktemp -d)"
U="http://127.0.0.1:15556/api/v1"
export NO_PROXY=127.0.0.1 no_proxy=127.0.0.1
trap '"$LAB/stop.sh" "$STATE"' EXIT
fail() {
	echo "FAIL $*"
	tail -20 "$STATE/xg.log" || true
	exit 1
}
login() {
	curl -sS -m 5 -o /dev/null -c "$STATE/cookies" -H 'X-Requested-With: lab' -H 'Content-Type: application/json' \
		-d '{"username":"xdccgetarr","password":"xgisgreat"}' "$U/login" 2>/dev/null
}
# waits until the answer to $1 has the text $2
wait_for() {
	for i in $(seq 1 60); do
		ANSWER=$(curl -sS -m 5 -b "$STATE/cookies" -H 'X-Requested-With: lab' "$U/$1" 2>/dev/null) || true
		[[ $ANSWER == *"$2"* ]] && return 0
		sleep 0.5
	done
	fail "/$1 has no $2: $ANSWER"
}
start() {
	"$LAB/run.sh" "$XG" "$LAB/scenarios/bots.json" "$STATE" >/dev/null
	for i in $(seq 1 60); do login && break; sleep 0.5; done
	wait_for servers '"connected":true'
}

start
wait_for 'packets?offline=true' 'Passive.Show.S01E47.720p.mkv'
packets=$(grep -o '"guid":"[^"]*"' <<<"$ANSWER" | sort)
echo "ok   XG answers, is connected, and has the packets of the bots"

echo quit >>"$STATE/cmd"
for i in $(seq 1 60); do
	pgrep -f "XgLab\.(exe|dll|rust)" >/dev/null || break
	sleep 0.5
done
! pgrep -f "XgLab\.(exe|dll|rust)" >/dev/null || fail "XG did not stop"
echo "ok   XG stops"

LAB_XG_ONLY=1 start
wait_for 'packets?offline=true' 'Passive.Show.S01E47.720p.mkv'
[[ $(grep -o '"guid":"[^"]*"' <<<"$ANSWER" | sort) == "$packets" ]] || fail "other packets after the restart: $ANSWER"
echo "ok   the same packets after a restart"
