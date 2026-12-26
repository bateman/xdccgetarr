#!/usr/bin/env bash
# Builds a git ref of XG into a runnable lab directory.
#
#   tools/lab/build.sh [--rust] <git ref> <output dir>
#
# --rust builds the Rust version of rust/, which needs cargo and a C compiler only.
# run.sh and the checks take either build the same way.
# Without it, the .NET version:
# Needs the dotnet SDK and NuGet access to api.nuget.org; refs of .NET Framework
# 4.8 (3.4 and 3.5, which Mono runs) also need mono (mono-devel). Refs from before
# the SDK-style projects (3.3 and older) are not built any more.
set -euo pipefail

RUST=
if [[ ${1:-} == --rust ]]; then
	RUST=1
	shift
fi
REF="$1"
OUT="$(realpath -m "$2")"
LAB="$(cd "$(dirname "$0")" && pwd)"
REPO="$(git -C "$LAB" rev-parse --show-toplevel)"
WORK="$(mktemp -d)"
trap 'cd /; git -C "$REPO" worktree remove --force "$WORK/src" >/dev/null 2>&1 || true; rm -rf "$WORK"' EXIT

git -C "$REPO" worktree add -q --detach "$WORK/src" "$REF"
cd "$WORK/src"

if [[ -n $RUST ]]; then
	# the target folder of the repository, so that only what changed is built again
	CARGO_TARGET_DIR="$REPO/rust/target" cargo build --release --locked --manifest-path rust/Cargo.toml --bin xg-lab
	rm -rf "$OUT"
	mkdir -p "$OUT"
	# named like the others, so that the scripts find its process
	cp "$REPO/rust/target/release/xg-lab" "$OUT/XgLab.rust"
	echo "$REF $(git rev-parse --short HEAD) (Rust)" >"$OUT/REVISION"
	echo "built $REF ($(git rev-parse --short HEAD), Rust) into $OUT"
	exit 0
fi

[[ -f Directory.Build.props ]] || { echo "$REF has no SDK-style projects (3.3 or older): not built" >&2; exit 1; }

if grep -q '<TargetFramework>net48</TargetFramework>' Directory.Build.props; then
	# .NET Framework 4.8 (3.4, 3.5): dotnet builds it, Mono runs it
	BIN="$WORK/src/XG.Application/bin/Build.Mono"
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
else
	# .NET (4.0 and later): published as the Dockerfile does, framework-dependent, and
	# XgLab.dll next to XG.Application.dll, built against the same projects; run.sh
	# starts it with dotnet
	mkdir -p "$WORK/lab"
	# the runtime settings of XG.Application (garbage collector), so that XgLab runs as XG does
	settings=$(grep -E '<(ServerGarbageCollection|ConcurrentGarbageCollection|TieredPGO|TieredCompilation|InvariantGlobalization)>' XG.Application/XG.Application.csproj | tr -d '\r' || true)
	cat >"$WORK/lab/XgLab.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$WORK/src/Directory.Build.props" />
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <NoWarn>\$(NoWarn);CS0618</NoWarn>
$settings
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$LAB/XgLab.cs" />
    <ProjectReference Include="$WORK/src/XG.Business/XG.Business.csproj" />
    <ProjectReference Include="$WORK/src/XG.Config/XG.Config.csproj" />
    <ProjectReference Include="$WORK/src/XG.Model/XG.Model.csproj" />
    <ProjectReference Include="$WORK/src/XG.Plugin.Irc/XG.Plugin.Irc.csproj" />
    <ProjectReference Include="$WORK/src/XG.Plugin.Webserver/XG.Plugin.Webserver.csproj" />
  </ItemGroup>
</Project>
EOF
	{
		dotnet publish XG.Application/XG.Application.csproj -c Release -nologo -o "$WORK/out" \
			&& dotnet publish "$WORK/lab/XgLab.csproj" -c Release -nologo -o "$WORK/out"
	} >"$WORK/build.log" 2>&1 || { tail -30 "$WORK/build.log"; exit 1; }

	rm -rf "$OUT"
	mkdir -p "$OUT"
	cp -r "$WORK/out/." "$OUT/"
fi

echo "$REF $(git rev-parse --short HEAD)" >"$OUT/REVISION"
echo "built $REF ($(git rev-parse --short HEAD)) into $OUT"
