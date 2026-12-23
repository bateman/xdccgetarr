# Building from source

With Docker, from the root of the repository:

```bash
docker build -t xdccgetarr .
```

Then use `image: xdccgetarr` in the compose file.

Without Docker you need the .NET 10 SDK and Node.js:

```bash
(cd ui && npm ci && npm run build)
dotnet publish XG.Application/XG.Application.csproj -c Release -o xg
cp -r ui/dist xg/ui
dotnet xg/XG.Application.dll
```

The data goes to `~/.config/XG/`. To run a published build elsewhere, the ASP.NET Core 10 runtime is enough. XG doesn't run as root.

Tests: `dotnet test`, `npm test` in `ui/`, and the [Lab](../tools/lab/README.md), which runs XG against a fake IRC network.
