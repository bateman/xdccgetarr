# Build XG (.NET Framework 4.8) with the dotnet SDK; Mono runs it. The output
# is CIL (every project is AnyCPU), so this stage runs on the builder's own
# platform and only the runtime stage, which runs nothing, is taken per target
# platform: arm64 needs no emulation.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY . .

RUN dotnet build XG.Application/XG.Application.csproj \
      -c Build.Mono \
      -nologo

# SQLite's native library (SQLitePCLRaw's e_sqlite3) comes for every Linux the
# package knows: keep the two of the image, and make sure they are there.
RUN find XG.Application/bin/Build.Mono/runtimes -mindepth 1 -maxdepth 1 \
      ! -name linux-x64 ! -name linux-arm64 -exec rm -rf '{}' + \
 && test -f XG.Application/bin/Build.Mono/runtimes/linux-x64/native/libe_sqlite3.so \
 && test -f XG.Application/bin/Build.Mono/runtimes/linux-arm64/native/libe_sqlite3.so


# Build the web interface (ui/, served by XG at /). Its output is
# plain HTML, CSS and JavaScript, so this stage too runs on the builder's
# platform. npm ci installs exactly ui/package-lock.json, without the
# packages' install scripts (ui/.npmrc).
FROM --platform=$BUILDPLATFORM node:26.15.1-bookworm-slim AS ui

WORKDIR /ui

COPY ui/package.json ui/package-lock.json ui/.npmrc ./

RUN npm ci --no-audit --no-fund

COPY ui/ ./

RUN npm run build


# Runtime
FROM mono:6.12

WORKDIR /app

COPY --from=build /src/XG.Application/bin/Build.Mono/ /app/

COPY --from=ui /ui/dist/ /app/ui/

ENV HOME=/config

EXPOSE 5556

VOLUME ["/config"]

# XG deliberately refuses to run as root.
# 99:100 is nobody:users on Unraid.
USER 99:100

ENTRYPOINT ["mono", "XG.Application.exe"]
