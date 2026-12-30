# OpenAPI description

`blocwerk-v1.json` describes the API that clients call:

- every route an API key may call (the companion app's device key, a personal key, a wall key): `/api/v1` plus the
  other API-key prefixes (`/api/walls`, `/api/captures`, `/api/refreshes`), minus the routes that reject API-key
  callers;
- the app's other routes, marked `[OpenApiAppRoute]` in the code: signing in (`/api/device-link`), a gym's pages
  without an account, media (beta videos, avatars, hold product pictures) and the cache summary.

The list of public walls (`/api/v1/public-walls`) is mapped only while the instance switch for public walls is on. The
file is generated with it on; an instance with it off serves the same contract version without that route.

The rule lives in `src/Blocwerk.Web/OpenApiDescription.cs`. `info.version` is the contract version
(`src/Blocwerk.Web/AppApiContract.cs`), apart from the server's release number: raise it when the described API changes,
minor when it only adds, major otherwise.

The document is generated from the code by ASP.NET Core's built-in OpenAPI support (`Microsoft.AspNetCore.OpenApi`).
A running app also serves it at `/openapi/v1.json`.

## Regenerating

```sh
BLOCWERK_OPENAPI_PG_PORT=5432 build/update-openapi.sh
```

The script builds and starts the app, saves `/openapi/v1.json` here with sorted keys, and stops the app. The app
migrates its database on startup, so it needs a PostgreSQL (`BLOCWERK_OPENAPI_PG_HOST`, `_PORT`, `_USER`,
`_PASSWORD`); it creates the database `blocwerk_openapi`.

CI runs the script in the Postgres job and fails when the result differs from the checked-in file. After changing a
route, its request or response types or its doc comments, run the script and commit the file.

## Versions on the wire

- A client sends `X-Blocwerk-Client: ios/0.3.0 (contract 1.1.0)`: platform, app version, and the contract version it was
  built against.
- Every answer carries `X-Blocwerk-Contract` (the version implemented) and `X-Blocwerk-Contract-Oldest` (the oldest
  served); `GET /api/v1/info` says both too.
- An `/api` request from a client older than the oldest served is answered `426` with the code
  `client-update-required`, `minimumContract` and `permanent: false`. A newer client, one without the header and the
  runners are answered as usual. "Older" counts major and minor, not patch.
- `/api/v1/info` is never refused. A client that sends no header, the app up to 0.2 among them, is never refused either,
  whatever `OldestServed` says.
- The metric `blocwerk.api.client.requests` counts `/api` requests that carry the header, a key or the app's user agent,
  by platform and contract version. The app without the header shows as `ios-unversioned`.

## Breaking changes

`build/check-api-contract.sh` (run by CI) compares the file with every snapshot in
[blocwerk-contracts `openapi/app-api/`](https://github.com/zannagh/blocwerk-contracts/tree/main/openapi/app-api) from
`AppApiContract.OldestServed` up to the newest, and with the file on the base branch, which covers what is not published
yet: a client built against any of those must keep working. Nothing older than `OldestServed` is compared.

- Add the new shape next to the old one.
- A breaking change, once the old shape may go: raise `Version` to the next major **and** `OldestServed` to the same
  number. Clients that name an older version are then told to update.
- A change that reads as breaking but is not goes into `build/api-contract/ignore.txt`, with the reason in the PR.
- After a change to the described API is merged, its snapshot is added to blocwerk-contracts and
  `build/api-contract/contracts.ref` is raised.
- A full release needs the snapshot of the version it serves: `build/check-api-snapshot.sh` stops its run before anything
  is built or published. A prerelease goes ahead, with the warning that pull requests and `main` get.

The check only sees what the file says, so it misses changes to answers that are not described (below).

## Every operation says its answer

The controllers return `IActionResult`, so an answer is described only when the code declares it. The tests in
`test/Blocwerk.Core.Tests/ApiAnswers` hold that:

- A new operation declares each success answer: `[ProducesResponseType<T>(200)]` (an endpoint: `.Produces<T>()`),
  `[ProducesResponseType(204)]` for one without content, or `Stream` with a content type for a file.
  `application/octet-stream` stands for a file of any type.
- `DescribedAnswer.AssertAsync` compares a real answer over HTTP with the file: status, content type and every JSON field.
  Call it once for each operation you describe, because a declared type can be wrong.
- `operations-without-answer.txt` lists the operations that do not say their answer yet. It only gets shorter. The
  breaking-change check misses changes to these.
