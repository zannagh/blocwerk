# TopLogger import

Pulls a member's gym ascents from TopLogger. It uses TopLogger's unofficial GraphQL API, and TopLogger could block accounts for that, so an instance has to switch it on.

## Setting

| Where | Mode | Listed users |
|---|---|---|
| Environment | `TOPLOGGER__MODE` | `TOPLOGGER__USERS` |
| `appsettings.json` | `TopLogger:Mode` | `TopLogger:Users` |
| Helm | `web.env.TOPLOGGER__MODE` | `web.env.TOPLOGGER__USERS` |
| `docker-compose.prod.yml` (`.env`) | `TOPLOGGER_MODE` | `TOPLOGGER_USERS` |

Modes:

- `off` (default): nobody.
- `on`: every account.
- `listed`: only the accounts in the user list.

The list is a comma-separated string of **user ids** (the last part of a profile address, `/profile/{id}`). An entry that is not a user id **stops the app from starting**, and so does an unknown mode. A change takes effect after a restart.

A stored connection can always be removed from the profile tab, also while it needs new tokens.

## What a refused account gets

- No TopLogger tab on the profile; `/profile?tab=toplogger` opens the default screen. Except with a stored connection: then the tab says the import is off on this instance and offers only **Disconnect**, with the option to delete the imported ascents.
- Nothing connects or syncs, including the catch-up sync on app open, and no "reset tokens" prompt.
- `topLoggerImport: false` in `GET /api/v1/me/account`.

Ascents imported earlier stay, still count and are still shown. A stored connection stays too and works again once the account is allowed, unless the member disconnects it; account deletion removes both.
