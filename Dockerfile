# Build XG (.NET 10) with the dotnet SDK: a framework-dependent publish, which
# the ASP.NET Core runtime image runs. The output is IL (every project is
# AnyCPU), so this stage runs on the builder's own platform and only the
# runtime stage, which builds nothing, is taken per target platform: arm64
# needs no emulation.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY . .

RUN dotnet publish XG.Application/XG.Application.csproj \
      -c Release \
      -o /out \
      -nologo

# SQLite's native library (SQLitePCLRaw's e_sqlite3) comes for every platform
# the package knows: keep the two of the image, and make sure they are there.
RUN find /out/runtimes -mindepth 1 -maxdepth 1 \
      ! -name linux-x64 ! -name linux-arm64 -exec rm -rf '{}' + \
 && test -f /out/runtimes/linux-x64/native/libe_sqlite3.so \
 && test -f /out/runtimes/linux-arm64/native/libe_sqlite3.so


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


# Runtime: .NET 10 with ASP.NET Core (Kestrel, SignalR)
FROM mcr.microsoft.com/dotnet/aspnet:10.0

# curl, as the Mono image had it: for a health check of the compose file or
# the Unraid template (curl -f http://localhost:5556/sabnzbd/api?mode=version)
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY --from=build /out/ /app/

COPY --from=ui /ui/dist/ /app/ui/

ENV HOME=/config

EXPOSE 5556

VOLUME ["/config"]

# XG deliberately refuses to run as root.
# 99:100 is nobody:users on Unraid.
USER 99:100

ENTRYPOINT ["dotnet", "XG.Application.dll"]
