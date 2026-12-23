# Web API

XG has three APIs, all on port 5556:

| Path | For | Login |
| --- | --- | --- |
| `/newznab/api` | Prowlarr, Lidarr | API key |
| `/sabnzbd/api` | Sonarr, Radarr, Lidarr, Prowlarr | API key |
| `/api/v1` | the web page | the login of the page |

The rest of this page is about `/api/v1`; the routes below start with it. It is made for the web page and can change with it. The fields of every answer are in [types.ts](../ui/src/Api/types.ts).

## Basics

- Send the header `X-Requested-With` with any value. Without it the answer is 403.
- Log in with `POST /api/v1/login` and `{"username", "password", "rememberMe"}`, and send the cookie it sets with every request. API keys don't work here.
- Dates are ISO 8601 in UTC, sizes are bytes.
- An error has an HTTP status and `{"message": "..."}`: 400 for a wrong value, 401 without a login, 404 for something unknown.
- A list with `page` and `pageSize` (500 at most) answers `{page, pageSize, sortKey, sortDirection, totalRecords, records}`.
- Routes marked **P** also need the web password. A missing or wrong one is 401 with `"passwordRequired": true`.

```bash
curl -c jar -H 'X-Requested-With: curl' -H 'Content-Type: application/json' \
  -d '{"username":"xdccgetarr","password":"...","rememberMe":false}' http://localhost:5556/api/v1/login
curl -b jar -H 'X-Requested-With: curl' http://localhost:5556/api/v1/system/status
```

## Login

| Route | What it does |
| --- | --- |
| `GET /auth` | whether you are logged in, and need to be; no header or login needed |
| `POST /login`, `POST /logout` | |
| `PUT /password` | `{currentPassword, newPassword, username}` |
| `POST /reset-password/request` | writes a token to the log |
| `POST /reset-password` | `{token, username, password, passwordConfirmation}` |

## Networks and packets

| Route | What it does |
| --- | --- |
| `GET`, `POST /servers`; `PUT`, `DELETE /servers/{guid}` | `{name, port}` to add, `{enabled}` to change |
| `GET /channels?server=`, `POST /channels`; `PUT`, `DELETE /channels/{guid}` | `{serverGuid, name, messageAfterConnect}` to add |
| `GET /bots?channel=` | the bots of a channel |
| `GET /networks` | the [network files](networks.md) in use |
| `GET /packets?term=&bot=&size=&offline=&page=&pageSize=&sortKey=&sortDirection=` | search the known packets: `-word` leaves out, `**` stands for any text |
| `PUT /packets/{guid}` | `{enabled}`: start or cancel the download |
| `GET /release?term=&season=&ep=` | search as Prowlarr does; it asks xdcc.eu or the bots, and takes up to a minute |
| `POST /release` | `{guid}`: download a result |
| `GET`, `POST /searches`; `PUT`, `DELETE /searches/{guid}` | saved searches, `{name, size}` |

## Downloads and events

| Route | What it does |
| --- | --- |
| `GET /files`, `DELETE /files/{guid}` | running and unfinished downloads; `DELETE` cancels one |
| `GET`, `DELETE /history?page=&filter=` | every finished and failed download; `filter` is `all`, `completed`, `failed` or `manual`. `DELETE` clears them, not the jobs the *arr apps see |
| `GET`, `DELETE /notifications` | the events; `DELETE` clears them |
| `GET /stats?from=&to=` | the samples of the Stats page, 35 days at most |

## Settings

| Route | What it does |
| --- | --- |
| `GET`, `PUT /config` | the settings, without passwords. A field you leave out stays as it is. A change that weakens the security needs `"confirm": true` |
| `PUT /config/filehandlers` **P** | `{fileHandlers, password}` |
| `GET`, `POST /apikeys`; `PUT`, `DELETE /apikeys/{id}` | `{name}` to add, `{enabled}` to change |
| `GET /notification`, `GET /notification/schema` | the connections, and their fields |
| `POST /notification`; `PUT`, `DELETE /notification/{id}` **P** | with `password` in the body |
| `POST /notification/test` | sends a test; **P** for a saved connection |

## System

| Route | What it does |
| --- | --- |
| `GET /system/status`, `GET /health`, `GET /diskspace` | version, problems, free space |
| `GET /system/task`, `GET /system/task/{id}` | the tasks |
| `GET /command`, `GET /command/{id}`, `POST /command` | the runs; `{name}` starts a task |
| `GET /log/file`, `GET /log/file/{name}`, `DELETE /log/file` | the log files |
| `GET`, `POST /system/backup`, `DELETE /system/backup/{id}` | the backups; `POST` makes one |
| `GET /system/backup/{id}/file` **P** | the zip; password in the header `X-XG-Password`, percent-encoded |
| `POST /system/backup/restore/{id}` **P** | `{password}`; XG then stops |
| `POST /system/backup/restore/upload` **P** | the zip as the body, password in `X-XG-Password` |

## Live updates

The SignalR hub `/signalr/messages` sends `receiveMessage({name, body: {action, resource}})`: `name` is `server`, `channel`, `bot`, `packet`, `file`, `search`, `apikey` or `notification`, `action` is `added`, `updated` or `deleted`. It needs the same login.
