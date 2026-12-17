# WeCom Message Service

A personal automation hub that lives inside WeCom (Enterprise WeChat).

The service registers itself as the callback endpoint of one or more WeCom apps. When a member
sends a message to one of those apps, WeCom forwards it here; the message is decrypted, matched to
a *processor* by agent ID, and the processor runs whatever the message means — subscribe to a stock
listing reminder, queue an anime episode in qBittorrent, put the NAS fan on quiet mode, and so on.
The reply is sent back through the WeCom API, either as the HTTP response to the callback or as a
follow-up message when the work takes longer than WeCom's five second window.

Everything is a single process with no external message broker: new features are new class
libraries that plug an `IProcessor` into the dependency injection container.

---

## Table of contents

- [Features](#features)
- [Architecture](#architecture)
- [Repository layout](#repository-layout)
- [How an inbound message is processed](#how-an-inbound-message-is-processed)
- [Configuration](#configuration)
- [HTTP endpoints](#http-endpoints)
- [Authentication for non-WeCom clients](#authentication-for-non-wecom-clients)
- [Web pages](#web-pages)
- [Integrations](#integrations)
- [Running locally](#running-locally)
- [Docker and CI](#docker-and-ci)
- [Adding a new integration](#adding-a-new-integration)
- [Notes and known limitations](#notes-and-known-limitations)

---

## Features

| Area | What it does |
| --- | --- |
| **Debt reminders** | Subscribes to A-share IPO listings and bond releases; pushes a message when a subscribed symbol is about to list or start trading. |
| **Mikan** | Watches a Mikan anime RSS feed, announces new episodes, and adds one to qBittorrent with a single tap. |
| **qBittorrent** | Lists, adds, pauses, resumes and deletes torrents across several qBittorrent instances. |
| **Qinglong** | Runs and inspects scheduled scripts on a Qinglong panel. |
| **Home Assistant** | Forwards free text to the Home Assistant conversation API and returns the answer. |
| **Synology** | Reports NAS status and switches the fan profile. |
| **Teams presence** | Shows and controls the presence watcher running on a desktop. |
| **Todo** | Keeps a small, three-flavour todo list and serves it to an e-ink device. |

---

## Architecture

```text
                       WeCom cloud
                           │
             encrypted XML │ callback (GET verify / POST message)
                           ▼
        ┌──────────────────────────────────────────────┐
        │ WeComMessageService (ASP.NET Core host)      │
        │                                              │
        │  HomeController ──► WeComService             │
        │                        │                     │
        │                        │ agent id            │
        │                        ▼                     │
        │                 IProcessor ────► integration │
        │                        │         services    │
        │                        ▼                     │
        │             WeCom API (reply / push)         │
        └──────────────────────────────────────────────┘
                           │
                           ▼
        Eastmoney · qBittorrent · Qinglong · Home Assistant
        Synology DSM · Teams presence API · Mikan RSS
```

Each integration is a separate project. It owns its configuration section, its HTTP client, its
command parsing (`IProcessor`) and, optionally, its own background timer. The host project only
wires them together.

---

## Repository layout

| Project | Kind | Purpose | Agent ID |
| --- | --- | --- | --- |
| `WeComMessageService` | web host | HTTP pipeline, configuration sources, DI, controllers that are not owned by an integration | — |
| `WeComCommon` | library | WeCom protocol: message models, token cache, message sending, `IProcessor` | — |
| `Utilities` | library | XML helpers, small value holders | — |
| `DebtReminder` | library | Cosmos-backed stock listing / bond release subscriptions | `1000003` |
| `Qinglong` | library | Qinglong panel commands | `1000006` |
| `Synology` | library | DSM status and fan control | `1000007` (configurable) |
| `Mikan` | library | Anime RSS watcher and episode downloader | `1000009` |
| `Qbittorrent` | library | Torrent management | `1000010` |
| `HomeAssistant` | library | Conversation API passthrough | `1000015` |
| `TeamsPresence` | library | Presence watcher control | `1000017` |
| `Todo` | library | Todo list API and device feed | `1000018` |
| `Eastmoney` | library | Market data client used by `DebtReminder` | — |

The agent ID is the WeCom app the message was addressed to. `WeComService` builds a map from agent
ID to `IProcessor` at startup, so **two processors cannot share an agent ID** and every processor
must be registered in `Program.cs`.

---

## How an inbound message is processed

1. WeCom calls `POST /` with `msg_signature`, `timestamp`, `nonce` and an encrypted body. The
   `X-App-Id` header selects which app configuration (and therefore which token / AES key) to use.
2. The signature, timestamp and nonce are used as a deduplication key with a one minute window,
   because WeCom retries callbacks that take longer than five seconds. Duplicates are acknowledged
   and dropped.
3. The body is decrypted with `WXBizMsgCrypt`, then deserialised into `WeComReceiveMessage`
   (`FromUserName`, `AgentID`, `Content`, …).
4. `WeComService.ReplyMessageAsync` looks up the processor registered for that agent ID.
5. The processor either returns a reply synchronously (short, static answers) or calls
   `RunInBackground`, which acknowledges the callback immediately and sends the real answer through
   the WeCom API when the work finishes. Long-running work — network calls, timers — must use the
   background path or WeCom will retry.
6. Replies are sent as `text`, `textcard` or `markdown` messages. Access tokens are cached per agent
   and refreshed one minute before expiry, behind a semaphore so a burst of messages produces a
   single token request.

Background jobs (Mikan refresh, debt checks) run as `IHostedService` timers inside the same
process. Their schedules come from configuration and are expressed in **UTC**.

---

## Configuration

### Where configuration comes from

The source is chosen at startup by the `WCM_CONFIG_SOURCE` environment variable:

| Value | Behaviour |
| --- | --- |
| `AZURE` (default) | Connects to Azure App Configuration using the connection string in `WCM_CONFIG_SOURCE_AZURE`. All keys are registered for refresh with a one day cache; `POST /api/AppConfigRefresh/refresh` (Event Grid) and `POST /api/AppConfigRefresh/forcerefresh` trigger an immediate reload. |
| `FILE` | Adds a JSON file whose path is in `WCM_CONFIG_SOURCE_FILE` on top of `appsettings.json`. Used for local development and self-hosting. |

`appsettings.json` in this repository contains only empty placeholders. Real values live in Azure
App Configuration, or in the JSON file you mount when using `FILE`.

### Sections

| Section | Consumed by | Key fields |
| --- | --- | --- |
| `WeComServices` | `WeComCommon` | `AdminPushId`, `AppConfigurations[]` (`CorpId`, `CorpSecret`, `AgentId`, `AppId`, `Message.Token`, `Message.EncodingAESKey`) |
| `DebtService` | `DebtReminder` | `NewListingCheckHour/Minute`, `NewReleaseCheckHour/Minute` (UTC), `SendByAgentId` |
| `QinglongService` | `Qinglong` | `SiteUrl`, `ClientId`, `ClientSecret`, `Commands` (name → command id) |
| `MikanService` | `Mikan` | `MikanToken`, `ClearAfterHours`, `SendByAgentId`, `PublicHost` |
| `QbittorrentService` | `Qbittorrent` | `Sites[]` (`Name`, `QbUrl`, `QbUsername`, `QbPassword`, `Default`), `HiddenWords[]` |
| `HomeAssistant` | `HomeAssistant` | `IsEnabled`, `BaseUrl`, `AccessToken` |
| `Synology` | `Synology` | `IsEnabled`, `BaseUrl`, `Username`, `Password`, `OtpSecret`, `IgnoreCertificateErrors`, `DeviceName`, `AgentId` |
| `TeamsPresence` | `TeamsPresence` | `IsEnabled`, `BaseUrl`, `Token` |
| `TodoService` | `Todo` | `AgentId` |
| `Api` | host | `Key` — the shared secret for non-WeCom callers, see below |
| `ConnectionStrings:DebtReminderContext` | `DebtReminder` | Cosmos DB connection string |
| `ConnectionStrings:TodoContext` | `Todo` | Cosmos DB connection string (may be the same account) |

### Minimal example (FILE mode)

```json
{
  "WeComServices": {
    "AdminPushId": "@all",
    "AppConfigurations": [
      {
        "CorpId": "ww…",
        "CorpSecret": "…",
        "AgentId": 1000009,
        "AppId": "Mikan",
        "Message": { "Token": "…", "EncodingAESKey": "…" }
      }
    ]
  },
  "MikanService": {
    "MikanToken": "…",
    "ClearAfterHours": 72,
    "SendByAgentId": 1000009,
    "PublicHost": "https://bot.example.com"
  },
  "Api": { "Key": "a-long-random-string" },
  "ConnectionStrings": {
    "DebtReminderContext": "AccountEndpoint=https://…;AccountKey=…;",
    "TodoContext": "AccountEndpoint=https://…;AccountKey=…;"
  }
}
```

`AppId` in `WeComServices:AppConfigurations` must match the `X-App-Id` header WeCom sends, which is
the same value you configure in the WeCom admin console as the app's identifier.

`MikanService:PublicHost` is an **origin, not a path**: scheme, host and (optionally) port, with no
trailing slash and no sub directory. The notification link is built as
`{PublicHost}/pages/mikan/?episodeId=…&key=…`, so `https://bot.example.com` produces
`https://bot.example.com/pages/mikan/?episodeId=…`. Setting it to `https://bot.example.com/mikan`
would produce `https://bot.example.com/mikan/pages/mikan/…` and 404.

---

## HTTP endpoints

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/` | WeCom signature | Callback URL verification |
| `POST` | `/` | WeCom signature | Inbound message callback |
| `POST` | `/plain` | `X-API-Key` — **DEBUG builds only** | Inject a plaintext message without encryption |
| `POST` | `/api/AppConfigRefresh/refresh` | none (Event Grid) | Azure App Configuration change notification |
| `POST` | `/api/AppConfigRefresh/forcerefresh` | `X-API-Key` | Force a configuration reload |
| `POST` | `/api/mikan/addEpisode` | `X-API-Key` | Add an episode to qBittorrent (`{"episodeId":"…"}`) |
| `GET` | `/api/todo` | `X-API-Key` | List todo items, nearest date first |
| `POST` | `/api/todo` | `X-API-Key` | Create a todo item |
| `PUT` | `/api/todo/{id}` | `X-API-Key` | Update a todo item |
| `DELETE` | `/api/todo/{id}` | `X-API-Key` | Delete a todo item |
| `POST` | `/api/todo/{id}/complete` | `X-API-Key` | Complete one date of an item |
| `GET` | `/api/todo.json` | `X-API-Key` | Compact feed consumed by the e-ink device |
| `GET` | `/pages/todo/` | none | Todo management page |
| `GET` | `/pages/mikan/` | none | Mikan add-episode page |

---

## Authentication for non-WeCom clients

The WeCom callback authenticates itself with WeCom's own signature scheme. Everything else that is
called by a machine or by a browser page uses a single shared secret:

```text
X-API-Key: <Api:Key>
```

- The key is **static**. It is stored in `Api:Key` (Azure App Configuration or the mounted JSON
  file), never generated at runtime and never returned by any endpoint.
- Rotating it means changing the value and restarting the service. The e-ink device carries the key
  in its firmware configuration, so it has to be reflashed (or its configuration page used) at the
  same time.
- Comparison is constant time, and an empty `Api:Key` fails closed: protected endpoints answer `401`
  with `{"success":false,"message":"Missing or invalid API key."}`.
- It is a normal ASP.NET Core authentication scheme (`ApiKeyAuthenticationHandler`), so protection is
  opt-in per controller or action with `[Authorize]`. The two library controllers
  (`TodoController`, `MikanController`) carry it at class level and the debug `/plain` action carries
  it on its own.
- `AddAuthorization` installs a **fallback policy** of `RequireAuthenticatedUser()`, which makes the
  key the default rather than the exception: a new controller is protected even if it forgets
  `[Authorize]`, and a new public endpoint has to say `[AllowAnonymous]` out loud. Public endpoints
  are the two `/` callbacks (WeCom's own signature), `/api/AppConfigRefresh/refresh` (Event Grid
  cannot send a custom header) and the static pages, which are served by `UseStaticFiles` before the
  authorization middleware runs.
- One consequence of the fallback policy: a path that matches no endpoint also answers `401` without
  a key (with a key it is the usual `404`).

---

## Web pages

Both pages are plain HTML, CSS and JavaScript served by the host. No build step, no CDN, no
framework — they work on a LAN with no internet access.

| Page | URL | Fields to fill in |
| --- | --- | --- |
| Todo | `/pages/todo/` | **Base URL**: the origin of this service, for example `https://bot.example.com` or `http://192.168.2.26:5170`. It is prefilled with the origin the page was loaded from, so normally you only have to fill in **X-API-Key**. Both are kept in `localStorage` of that browser, so the next visit goes straight to the list. |
| Mikan | `/pages/mikan/?episodeId=…&key=…` | Nothing: the notification link carries both values and the page adds the episode on load. Opening `/pages/mikan/` directly asks for an **Episode ID** (the id from the Mikan page, the long hex string in `/Home/Episode/<id>`) and the **X-API-Key**. |

If the reverse proxy adds a `Content-Security-Policy`, keep the Todo page's base URL on the page's
own origin (the prefilled value) unless `connect-src` allows the other one; a request to a different
origin is refused by the browser before it leaves the page.

The Mikan notification embeds the API key in the link so the page can act on its own. The page
removes the key from the address bar as soon as it has been read and sends `Referrer-Policy:
no-referrer`, but the link still exists in the WeCom conversation history — treat that chat as a
place where the key is visible.

---

## Integrations

### DebtReminder — agent `1000003`

Subscriptions are stored in Cosmos DB (`DebtReminder` database, `Reminders` container). Two timers
check Eastmoney for new listings and new releases at the configured UTC hours and push a message to
every subscriber.

| Command | Effect |
| --- | --- |
| `订阅 <code>` | Subscribe to a symbol |
| `取消订阅 <code>` | Unsubscribe |
| `查询 <code>` | Show subscription status |
| `查询` | List all subscriptions |
| `订阅申购` / `取消订阅申购` | Toggle "new bond issues" notifications |
| `查询订阅申购` | Show that setting |
| `今日申购` / `今日上市` | Today's new issues / listings |

### Mikan — agent `1000009`

A timer polls the Mikan RSS feed every hour. New episodes produce a message with the title and a
link to `/pages/mikan/?episodeId=…&key=…`. Opening the link runs the whole job: the page reads the two
parameters, posts to the API, and shows whether qBittorrent accepted the torrent. It falls back to
a small form when the parameters are missing, so the same page can be used by hand.

The API answers with `{ "success": bool, "message": string, "title": string }` and a matching
status code: `400` for a malformed episode id, `401` for a bad key, `404` when the episode or its
torrent link is gone, `502` when qBittorrent cannot be reached.

| Command | Effect |
| --- | --- |
| `ALL` | List the cached episodes, each with a link |
| `<number>` | Download the cached episode with that number |
| `REFRESH` | Poll the feed now |
| `FORCEREFRESH` | Drop the cache and poll again |
| `CLEAR` | Remove entries older than `ClearAfterHours` |
| `CLEARALL` | Remove every cached entry |

### Qbittorrent — agent `1000010`

Manages several qBittorrent instances (`Sites`), switching the active one when required.

| Command | Effect |
| --- | --- |
| `L` | List torrents |
| `T` | Show the active site |
| `S` | List sites |
| `S <name>` | Switch the active site |
| `A <url>` | Add a torrent from a URL or magnet |
| `P <n>` / `R <n>` | Pause / resume torrent `n` |
| `D <n>` / `DF <n>` | Delete torrent `n` (with data for `DF`) |

### Qinglong — agent `1000006`

| Command | Effect |
| --- | --- |
| `RRT` | Show the task list |
| any key of `QinglongService:Commands` | Run that command |

### Home Assistant — agent `1000015`

Every message is forwarded to the Home Assistant conversation API and the answer is returned as
text. There is no command grammar; the text is the command.

### Synology — configurable agent (default `1000007`)

| Command | Effect |
| --- | --- |
| `stat` / `status` / `状态` | CPU, memory, disk and temperature |
| `fan` / `风扇` | Show the current fan profile |
| `fan quiet` / `cool` / `full` / `stop` | Set the profile (`安静` / `凉爽` / `全速` / `停转` also work) |

The agent ID must match the Synology app's `AgentId` in `WeComServices:AppConfigurations`.

### Teams presence — agent `1000017`

Controls the presence watcher running on a desktop.

| Command | Effect |
| --- | --- |
| `help` / `帮助` | Show the command list |
| `status` / `状态` | Current presence and watcher state |
| `watch` | Show the sender and keyword watch lists |
| `watch senders add <name>` / `remove <name>` | Edit the sender list |
| `watch keywords add <word>` / `remove <word>` | Edit the keyword list |
| `available` / `busy` / `away` (`空闲` / `忙碌` / `离开`) | Set presence manually |
| `pause` / `resume` (`暂停` / `恢复`) | Pause or resume automatic switching for today |

### Todo — agent `1000018`

An item is exactly one of three kinds, and the kind is implied by which fields are set:

| Kind | Field | Meaning |
| --- | --- | --- |
| One-off | `dates` with a single entry | Happens once and then disappears |
| Several | `dates` with several entries | Independent occurrences of the same task |
| Recurring | `repeat` with 1–4 rules | `weekly:tue`, `monthly:15`, `yearly:11-02` |

`dates` and `repeat` are mutually exclusive. Recurring items cannot be completed — they are
templates, not tasks. Completing a one-off or several item removes that date, and the item itself
when no date is left.

Rule resolution matches the firmware: the next occurrence is the first one on or after today.
`weekly` is anchored on a weekday, `monthly` and `yearly` clamp to the last day of the month when the
requested day does not exist (`monthly:31` in February means the 28th or 29th).

| Command | Effect |
| --- | --- |
| `待办` | List the items, nearest date first |
| `完成 <n>` | Complete the next date of item `n` |
| `0120 0122 [提前天数] 内容` | Add a one-off (`0120`) or several-date (`0120 0122`) item |
| `RW25 [提前天数] 内容` | Add a weekly recurring item: `1`=Mon … `7`=Sun, so `RW25` is Tuesday/Friday |
| `RM1 5 20 [提前天数] 内容` | Add a monthly recurring item on the listed days |
| `RY 0130 0220 [提前天数] 内容` | Add a yearly recurring item on the listed month/day pairs |

Chat add commands use MMDD dates. Each date resolves to the nearest occurrence on or after
today: `0120` sent in October becomes January 20 of the next year, and `0229` goes to the next
leap year. `RW`, `RM` and `RY` may have a space after the prefix (`RW25` and `RW 25` are
equivalent; `RM1 5 20` and `RM 1 5 20` are equivalent; `RY 0130 0220` and `RY0130 0220` are
equivalent). The optional lead is one digit (`0`-`9`; omitted or `0` means the firmware's
default of 3 days). Content is required and may contain spaces. For `RM`, a final single-digit
number before the content is the lead; write a final one-digit day with a leading zero
(for example `03`) when it is a day rather than the lead. At most 4 repeat rules are allowed
by the existing validator (for example, `RW` can list at most four weekdays).

Items are stored in Cosmos DB (`Todo` database, `Todos` container). The Todo service is always
registered — there is no enable switch — so `ConnectionStrings:TodoContext` has to be present in App
Configuration, like the `DebtReminder` one.

The e-ink device consumes a compact feed that must not change shape:

```json
{
  "items": [
    {
      "id": "3f4b2a1c9d8e4f60a1b2c3d4e5f60718",
      "category": "家务",
      "name": "交房租",
      "dates": [],
      "repeat": ["monthly:15"],
      "lead_days": 3
    }
  ]
}
```

`repeat` is always an array (the device also accepts a single string). The device completes a task
by posting `{"date":"2026-11-15"}` to `/api/todo/{id}/complete` and then fetching
`/api/todo.json` again.
Both requests must carry the `X-API-Key` header — the firmware keeps it in `API_KEY` in
`main/app_config.h` next to `SERVER_BASE`.

---

## Running locally

Requirements: .NET 10 SDK.

```bash
export WCM_CONFIG_SOURCE=FILE
export WCM_CONFIG_SOURCE_FILE=$PWD/local.settings.json
dotnet run --project WeComMessageService
```

In the `Development` environment the host listens on `http://*:5170`, so the pages are at
`http://localhost:5170/pages/todo/` and `http://localhost:5170/pages/mikan/`.

For a quick manual test of the API:

```bash
curl -s -H "X-API-Key: $KEY" http://localhost:5170/api/todo
```

`EnsureCreated` runs at startup for both `DebtReminder` and `Todo`, so both
`ConnectionStrings:DebtReminderContext` and `ConnectionStrings:TodoContext` have to be present — the
service does not start without them.

Run the smoke test against a running instance:

```bash
BASE=http://localhost:5170 KEY=$KEY ./tools/smoke.sh
```

`tools/smoke.sh` checks routing, the key gate and the static pages. It expects
`GET /api/todo` and `GET /api/todo.json` to return `200`; pass `EXPECT_TODO=skip` to leave the
storage-backed checks out, for example when no Cosmos DB account is configured.

---

## Behind a reverse proxy

The three kinds of URL are kept apart so a path based proxy can route them without seeing the
service internals:

| URL | Meaning |
| --- | --- |
| `/{AppId}/` — for example `/Mikan/` | WeCom message callback. The path is only used to carry the app id, the backend always receives `/` plus an `X-App-Id` header. |
| `/api/…`, `/pages/…` | Our own endpoints and pages, forwarded unchanged. |

An nginx server that terminates HTTPS and routes both shapes:

```nginx
server {
    listen 443 ssl;
    server_name bot.example.com;

    # Our own endpoints and pages: forwarded as they are. Both rules are anchored
    # regular expressions and must stay ABOVE the app id rule below, because a regular
    # expression location only wins by being checked first.
    location ~ ^/api/ {
        proxy_pass http://backend;
    }

    location ~ ^/pages/ {
        proxy_pass http://backend;
    }

    # WeCom callbacks: /Mikan/ becomes / with X-App-Id: Mikan.
    location ~ ^/(?<app_id>[\w-]+)/ {
        rewrite ^/[^/]+/(.*) /$1 break;
        proxy_pass http://backend;
        proxy_set_header X-App-Id $app_id;
    }
}
```

nginx checks regular expression locations in the order they appear and stops at the first match, so
`^/api/` and `^/pages/` have to be written before the app id rule — otherwise `/api/todo` would match
`^(?<app_id>[\w-]+)/` with `app_id = api` and be rewritten to `/Todo`. The `^` anchor keeps the two
rules from matching paths that merely contain `/api/` or `/pages/`.

If you would rather not depend on line order, use `location ^~ /api/` and `location ^~ /pages/`
instead: a prefix location with `^~` skips regular expression matching entirely.

---

## Docker and CI

```bash
docker build -f WeComMessageService/Dockerfile -t wecommessageservice .
docker run --rm -p 8080:8080 \
  -e WCM_CONFIG_SOURCE=AZURE \
  -e WCM_CONFIG_SOURCE_AZURE="…" \
  wecommessageservice
```

The GitHub Actions workflow in `.github/workflows/docker-publish.yml` builds the image on every push
to `master` and on `v*.*.*` tags, and pushes it to `ghcr.io/eraserking/wecommessageservice`.

The ASP.NET Core base image listens on **8080** (`ASPNETCORE_HTTP_PORTS`); the `EXPOSE 80` in the
Dockerfile is historical and does not change the listening port.

---

## Adding a new integration

1. Create a class library named after the integration.
2. Add a configuration class and bind it in `Program.cs`:
   `builder.Services.Configure<MyConfiguration>(builder.Configuration.GetSection("My"))`.
3. Add the service that talks to the outside world, registered as scoped or singleton.
4. Implement `IProcessor`:
   - `GetProcessorAgentId()` returns the agent ID of the WeCom app;
   - `ReplyMessageAsync` parses `receiveMessage.Content` and either returns a `WeComInstanceReply`
     or calls `weComService.RunInBackground(...)` for anything slower than a second.
5. Register both `IProcessor` and the concrete processor type, then add a `ProjectReference` from
   the host.
6. If the integration exposes HTTP endpoints, put them in the library's `Controllers` folder,
   register the assembly as an application part, and protect them with `X-API-Key`.
7. Add the section to `appsettings.json` as an empty placeholder and document it in this file.

`Todo` is a good template: model, validation, storage, controller, processor and a static page.

---

## Notes and known limitations

- **`/api/AppConfigRefresh/refresh` is unauthenticated on purpose.** It is called by Azure Event
  Grid, which cannot add a custom header unless the subscription is configured to do so. Move it
  behind `X-API-Key` after adding the static header to the Event Grid subscription.
- **`/plain` is only compiled in `DEBUG`.** Never publish a debug build of this service.
- **CORS is fully open** (`AllowAnyOrigin`, `AllowAnyHeader`, `AllowAnyMethod`). Authentication is
  the API key, not the origin.
- **API keys travel in clear text** when the service is reached over plain HTTP on a LAN. Terminate
  TLS in front of the service if the network is not trusted.
- **Mikan links carry the API key**, so the key is visible in the WeCom conversation history and
  would be recorded by any proxy that logs full URLs. Application Insights telemetry scrubs the
  value before it is sent to Azure.
- **Background timers use UTC.** `DebtService` hours and `MikanService` intervals are UTC, while the
  Todo "today" is computed in `Asia/Shanghai`.
- **The Todo and Mikan pages share no code by design.** They are two independent single-page files
  so that either can be changed without touching the other.
