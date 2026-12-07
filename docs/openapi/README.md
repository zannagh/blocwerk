# OpenAPI description

`blocwerk-v1.json` describes Blocwerk's API-key surface: every route an API key may call (the companion app's device
key, a personal key, a wall key). That is `/api/v1` plus the other API-key prefixes (`/api/walls`, `/api/captures`,
`/api/refreshes`), minus the routes that reject API-key callers. The rule lives in
`src/Blocwerk.Web/OpenApiDescription.cs`.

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

## Known gaps

- Most responses carry no schema: the controllers return `IActionResult`. A typed return value
  (`ActionResult<T>`, `Results<Ok<T>, ...>`) or `[ProducesResponseType<T>]` fills them in.
- There are no `operationId`s and no security schemes yet.
