# Hidden accounts

For an account that belongs to a real wall without the climbers on it noticing, such as an app store review or demo account.

## Setting

| Where | Name |
|---|---|
| Environment | `BLOCWERK__HIDDENUSERIDS` |
| `appsettings.json` | `Blocwerk:HiddenUserIds` (wins over the environment, as for the other settings) |
| Helm | `web.env.BLOCWERK__HIDDENUSERIDS` |
| `docker-compose.prod.yml` | `HIDDEN_USER_IDS` in `.env` |

The value is a comma-separated list of **user ids**, for example `3f2b8c1e-5a47-4d0b-9c1a-2e6f7b8d9a10`. Ids never change and cannot be claimed, so renaming an account or taking a name hides or unhides nobody. An account's id is the last part of its profile address (`/profile/{id}`), and `userId` in `GET /api/v1/walls/{w}/members`.

Empty, the default, hides nobody. An entry that is not a user id **stops the app from starting**: ignoring it would show the account to everyone without anybody noticing. A change takes effect after a restart.

## What the listed account sees

It uses the app as anybody does and sees its own data, including its own row in the members list and the leaderboard. Two things read to it as to everyone else, because they are built once and shared: the offline client's cached wall documents (so its own comments and counts are missing offline) and bylines in the live feed.

## What everyone else sees

Nothing of it, on the web, in the device API, behind share and visitor links and on the kiosk:

- member lists and member counts
- the leaderboard
- activity feeds, the live feed's ticks, comments, clips and membership changes, and push notifications it caused
- setter pickers, setter credits and "added by" bylines
- who ticked, comments, beta videos
- its profile, and the kiosk's user picker (a hidden account cannot be picked on a tablet)

**Wall admins** still see the account in the members list, marked "hidden", so they can change its role or remove it.

A boulder the account created **stays** on the wall, credited to nobody: leaving it out would also leave it out of wall updates and hold bookkeeping. Delete it if it should not be there.

## Numbers

Its entries count in no number another person sees:

| Number | Counts a hidden account |
|---|---|
| Leaderboard (hardest send, score, volume) | no |
| Ascent and attempt counts on boulders, "who ticked" | no |
| Star-rating average and count | no |
| Grade votes and proposals, and the points they change | no |
| Comment and beta-video counts | no |
| "Already sent by others" | no |
| Member counts | no |
| The instance operator's own statistics and telemetry | accounts and memberships yes, its entries no |

The account's own view of these numbers includes its own entries.

## App Review account

Apple asks for a demo account when an app has account features. Use a hidden account for it, on a small wall of its own:

1. Create the account with a username and password (`/signup`), and leave its second factor off so the reviewer can sign in on the app's password sign-in.
2. Create a small review wall with it, with a few boulders. Never use the demo wall: that one has no members and can't be joined.
3. Put the account's id in `BLOCWERK__HIDDENUSERIDS` and restart. Nobody else sees it, its ticks or its wall's membership.
4. Enter the username and password only in App Store Connect.

The demo wall needs no account at all: see *Demo wall* in [companion-api.md](companion-api.md).

## For developers

A named EF query filter (`HiddenAccounts`) on attempts, comments, beta videos, ratings, grade proposals and votes, setter credits, sessions and activity entries leaves the rows out for every viewer but their author, so a new list or count over these tables is covered without doing anything. Two things need care:

- `WallMember` is not filtered, because authorization reads it. A new place that lists or counts people must use `db.WithoutHidden(...)`.
- A bare `IgnoreQueryFilters()` lifts this filter too.
