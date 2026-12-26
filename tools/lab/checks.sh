#!/usr/bin/env bash
# Runs every check of the lab on a build, one after the other: they share their ports.
#
#   tools/lab/checks.sh <xg build dir>...
#
# A Rust build must fail exactly the checks that rust-pending.txt lists: a listed
# one that passes is an error too. Left out are check-upgrade.sh, which also
# needs a build of 3.4, and torture.py, which takes 15 minutes.
set -euo pipefail
LAB="$(cd "$(dirname "$0")" && pwd)"
LOG="$(mktemp)"
wrong=0
problem() {
	echo "FAIL $*"
	wrong=1
}

pending=$(sed 's/ *#.*//' "$LAB/rust-pending.txt" | grep '\.sh$' || true)
for name in $pending; do
	[[ -f "$LAB/$name" ]] || problem "rust-pending.txt lists $name, which does not exist"
done

for build in "$@"; do
	echo "--- $(cat "$build/REVISION")"
	for check in "$LAB"/check.sh "$LAB"/check-*.sh; do
		name=$(basename "$check")
		[[ $name == check-upgrade.sh ]] && continue
		listed=
		[[ -f "$build/XgLab.rust" ]] && grep -qxF "$name" <<<"$pending" && listed=1
		if "$check" "$build" >"$LOG" 2>&1; then
			if [[ -n $listed ]]; then problem "$name passes: take it out of rust-pending.txt"; else echo "ok   $name"; fi
		elif [[ -n $listed ]] && ! grep -q "fake IRC network did not start" "$LOG"; then
			echo "todo $name: $(grep -m 1 FAIL "$LOG" || tail -1 "$LOG")"
		else
			cat "$LOG"
			problem "$name"
		fi
	done
done
exit $wrong
