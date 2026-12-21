# XDCCGetarr web interface

The new web interface, a React + TypeScript single-page app built by Vite.
XG serves it at `/`, or below the URL base of Settings › General › Host (`/v2`,
where it was served next to the old interface, redirects there); it talks only
to XG's `/api/v1` and its messages hub (see the main README, "Web API v1"). It is
built with relative links: XG writes the URL base into the `<base href>` of
`index.html` and the instance name into its `<title>`, and the app reads both
from there (`src/Utilities/instance.ts`).

```bash
npm ci                     # exact versions from package-lock.json; install scripts are off (.npmrc)
npm run typecheck && npm test
npm run build              # dist/, which the Dockerfile copies to /app/ui in the image
npm run dev                # Vite on :5557, /api and /signalr proxied to XG_URL (default http://localhost:5556)
npm run mock               # after a build: dist/ against a fake XG on :5558 (password "test");
                           # XG_URL_BASE=/xg serves it below a URL base
```

The `UI` workflow runs the same checks and keeps screenshots of every page
(`mock/screenshots.mjs`) as an artifact of the run.

The logo is `public/favicon.svg`, `public/mask-icon.svg` its one-colour
version; `public/favicon-32.png` and `public/apple-touch-icon.png` (the X on a
full lime square) are renders of it, and `src/Components/Page/Logo.tsx` draws
the same for the header, the sidebar and the login page: change them together.

## Code from Sonarr

The components, styles and helpers under `src/Components`, `src/Content`,
`src/Filters`, `src/Helpers`, `src/Styles`, `src/typings` and `src/Utilities`
come from the frontend of [Sonarr](https://github.com/Sonarr/Sonarr)
(`frontend/src`, branch `develop`, commit
`5c6c271fdabaf3f6dda17511672f1f2ad7596ec5`), as do
the Activity files named as Sonarr's (`RemoveQueueItemModal`,
`HistoryEventTypeCell`, `HistoryDetails`, `HistoryDetailsModal`), the
Settings files named as Sonarr's (`Settings`, `SettingsPage`,
`SettingsSaveItems`, `useSettingsSave`, `AdvancedSettingsButton`,
`advancedSettingsStore`, `Settings.module.css`), `src/Settings/UI` (Sonarr's
`Settings/UI/UISettings.tsx` and `useUiSettings.ts`, with its `App/ApplyTheme.tsx` and
`Helpers/Hooks/useTheme.ts` in `UiSettingsProvider`), `src/Search/ReleaseActions`,
`src/Search/SearchFilterModal` and `src/Search/SavedSearchModalContent` (Sonarr's
`FilterModal` and `FilterBuilderModalContent`, a saved search for its custom filter),
`src/Settings/EditFileHandlerModal.module.css` (the rows of Sonarr's filter builder) and
`src/Search/SearchPage.module.css` (Sonarr's `AddNewSeries.module.css`), the login
page (`src/Login`, from Sonarr's `login.html`) and `postcss.config.cjs`.
`src/Utilities/Date/timeZones.json` is the list of Sonarr's
`Utilities/Date/timeZoneOptions.ts` (develop, 2026-12-21) as data, which XG checks the
time zone of a `PUT /config` against too.

> Copyright (C) 2014-2017 Mark McDowall, Keivan Beigi, Taloth Saldono and
> contributors; 2010-2014 Mark McDowall, Keivan Beigi and contributors.
> Licensed under the GNU General Public License, version 3 or later.

The files of `src/System/Status` come from Sonarr's `System/Status` too (its
`Health`, `DiskSpace`, `About` and `MoreInfo` folders in one), as do
`src/System/StatusPage.tsx` (Sonarr's `Status.tsx`) and `src/System/LogsTableDetailsModal`
(Sonarr's `System/Events`).

Files changed for XDCCGetarr say so in a comment at their top, with the date.
The rest is XDCCGetarr's own code. All of it is distributed under the
GNU General Public License, version 3 or later (`../LICENSE`). The Sonarr name
and logo are not used.

The fonts Sonarr uses, Inter, Fraunces and JetBrains Mono, are the woff2 files of
the `@fontsource` packages (`src/Content/Fonts/fonts.css`), under the SIL Open
Font License 1.1. XG serves them itself: the interface fetches nothing from
elsewhere.
