#!/usr/bin/env bash
# Builds a git ref of XG into a runnable lab directory.
#
#   tools/lab/build.sh <git ref> <output dir>
#
# Needs mono (mono-devel; mono-xbuild for refs before the SDK-style projects),
# the dotnet SDK (for refs with them), gcc and NuGet access to api.nuget.org.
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

if [[ -f Directory.Build.props ]]; then
	# SDK-style projects (net48): dotnet builds them, Mono runs them
	dotnet build XG.Application/XG.Application.csproj -c Build.Mono -nologo >"$WORK/build.log" 2>&1 || { tail -30 "$WORK/build.log"; exit 1; }
else
	# older refs: packages.config and xbuild
	NUGET="${NUGET:-$HOME/.cache/xg-lab/nuget.exe}"
	if [[ ! -f "$NUGET" ]]; then
		mkdir -p "$(dirname "$NUGET")"
		curl -sSfL -o "$WORK/nuget.nupkg" https://api.nuget.org/v3-flatcontainer/nuget.commandline/6.11.1/nuget.commandline.6.11.1.nupkg
		unzip -q -o "$WORK/nuget.nupkg" -d "$WORK/nuget"
		cp "$WORK/nuget/tools/NuGet.exe" "$NUGET"
	fi
	mono "$NUGET" restore XG.sln -PackagesDirectory packages -NonInteractive >/dev/null
	xbuild XG.Application/XG.Application.csproj /p:Configuration=Build.Mono >"$WORK/build.log" 2>&1 || { tail -30 "$WORK/build.log"; exit 1; }
	cp packages/Nowin.0.12.1.0/lib/net45/Nowin.dll "$BIN/"
fi

rm -rf "$OUT"
mkdir -p "$OUT"
cp -r "$BIN/." "$OUT/"

# the RRD statistics' SharpRobin.dll is only in older builds, like the db4o release of
# check-upgrade.sh: their App and web server have properties of its types
old=()
[[ -f "$OUT/SharpRobin.dll" ]] && old+=(-r:"$OUT/SharpRobin.dll")
mcs "$LAB/XgLab.cs" -out:"$OUT/XgLab.exe" -nowarn:618 \
	-r:"$OUT/XG.Business.dll" -r:"$OUT/XG.Config.dll" -r:"$OUT/XG.Model.dll" -r:"$OUT/XG.Plugin.dll" \
	-r:"$OUT/XG.Plugin.Irc.dll" -r:"$OUT/XG.Plugin.Webserver.dll" -r:"$OUT/XG.Extensions.dll" \
	-r:"$OUT/log4net.dll" -r:"$OUT/Db4objects.Db4o.dll" ${old[@]+"${old[@]}"} -r:System.Configuration.dll

gcc -shared -fPIC -o "$OUT/libkernel32shim.so" "$LAB/kernel32shim.c"
cat >"$OUT/Db4objects.Db4o.dll.config" <<EOF
<configuration>
  <dllmap dll="kernel32.dll" target="$OUT/libkernel32shim.so" />
</configuration>
EOF

echo "$REF $(git rev-parse --short HEAD)" >"$OUT/REVISION"
echo "built $REF ($(git rev-parse --short HEAD)) into $OUT"
