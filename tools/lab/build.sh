#!/usr/bin/env bash
# Builds a git ref of XG into a runnable lab directory.
#
#   tools/lab/build.sh <git ref> <output dir>
#
# Needs mono (mono-devel), the dotnet SDK and NuGet access to api.nuget.org.
# Refs from before the SDK-style projects (3.3 and older) are not built any more.
set -euo pipefail

REF="$1"
OUT="$(realpath -m "$2")"
LAB="$(cd "$(dirname "$0")" && pwd)"
REPO="$(git -C "$LAB" rev-parse --show-toplevel)"
WORK="$(mktemp -d)"
trap 'git -C "$REPO" worktree remove --force "$WORK/src" >/dev/null 2>&1 || true; rm -rf "$WORK"' EXIT

git -C "$REPO" worktree add -q --detach "$WORK/src" "$REF"
cd "$WORK/src"
BIN="$WORK/src/XG.Application/bin/Build.Mono"

[[ -f Directory.Build.props ]] || { echo "$REF has no SDK-style projects (3.3 or older): not built" >&2; exit 1; }
# SDK-style projects (net48): dotnet builds them, Mono runs them
dotnet build XG.Application/XG.Application.csproj -c Build.Mono -nologo >"$WORK/build.log" 2>&1 || { tail -30 "$WORK/build.log"; exit 1; }

rm -rf "$OUT"
mkdir -p "$OUT"
cp -r "$BIN/." "$OUT/"

# the model of 3.4, the release check-upgrade.sh starts first, implements db4o's
# interfaces: XgLab needs the assembly to compile against it (it never opens a
# db4o file, so the library's Windows-only calls are never made)
old=()
[[ -f "$OUT/Db4objects.Db4o.dll" ]] && old+=(-r:"$OUT/Db4objects.Db4o.dll")
mcs "$LAB/XgLab.cs" -out:"$OUT/XgLab.exe" -nowarn:618 \
	-r:"$OUT/XG.Business.dll" -r:"$OUT/XG.Config.dll" -r:"$OUT/XG.DB.dll" -r:"$OUT/XG.Model.dll" -r:"$OUT/XG.Plugin.dll" \
	-r:"$OUT/XG.Plugin.Irc.dll" -r:"$OUT/XG.Plugin.Webserver.dll" -r:"$OUT/XG.Extensions.dll" \
	-r:"$OUT/log4net.dll" ${old[@]+"${old[@]}"} -r:System.Configuration.dll

echo "$REF $(git rev-parse --short HEAD)" >"$OUT/REVISION"
echo "built $REF ($(git rev-parse --short HEAD)) into $OUT"
