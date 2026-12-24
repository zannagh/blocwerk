# Logging climbs from outside

A script of your own can log the climbs you did, in a gym or anywhere else, for example to bring them over from another service. It uses a personal key and logs for the key's owner only.

## The key

Make one under *Settings → API keys* and tick **Allow this key to log climbs by grade**. The tick can be set or taken away later in the list of keys. It is off on every key made before it existed.

With the tick a key can find gyms, log, list and delete its owner's climbs by grade, in a gym or without one, and add past sessions. It cannot see other people's climbs, change a gym or start a live session. A key without it is refused on these routes.

Send it as `Authorization: Bearer <token>`.

## The calls

| What | Call |
|---|---|
| Find the gym once and keep its `id` | `GET /api/v1/gyms/search?name=&town=` |
| Or take one of the gyms you climbed in last | `GET /api/v1/gyms/climbed-in?limit=` |
| Log a climb | `POST /api/v1/gyms/{gymId}/ascents` with `{ grade, type, loggedAt, clientRequestId }` |
| What is already there | `GET /api/v1/gyms/{gymId}/ascents?page=&limit=`, or `GET /api/v1/me/gym-ascents?page=&limit=` for all of them, those without a gym included |
| Take one back | `DELETE /api/v1/gyms/{gymId}/ascents/{id}`, or `DELETE /api/v1/me/gym-ascents/{id}` |
| Log a climb without a gym | `POST /api/v1/me/grade-ascents` with the same body; its list and delete are at the same address |
| Add a session that is over | `POST /api/v1/me/sessions/past` with `{ gymId, startedAt, minutes, clientRequestId }`; leave `gymId` out for one without a gym |

- `grade` is a Font or V grade (`6B+`, `V4+`). It is stored as Font. Colours or points of a gym have to be turned into a grade by the script.
- `type` is `Attempt`, `Send` or `Flash`.
- `loggedAt` is when you climbed, with its offset (`2026-12-20T18:05:00+01:00`). Without it the climb counts as done now. More than five minutes ahead of the server is refused.
- The fields and answers in full are in [companion-api.md](companion-api.md#logging-by-grade).

## Running it twice

Give every climb a `clientRequestId`: a UUID the script always computes the same way from the climb's id at the source, for example a version 5 UUID. A second send with the same id answers the climb that is already saved and changes nothing.

- To correct a climb, delete it and log it again. The id is free again after the delete.
- An id belongs to one gym, or to the climbs without one. Using it anywhere else is a 400.
- The lists go back 1000 climbs. The ids make sure nothing is doubled, so a sync does not need to read them first.

## Past sessions

You do not need them: climbs logged on their own are grouped into sessions by their time. Add one when you know how long it really was. It takes the start and length you give, 10 minutes to 12 hours, and joins what is already in your history at that time.

- Add the session first, then log its climbs with its `id` as `sessionId`. Climbs without a `loggedAt` get the session's start.
- Give it a `clientRequestId` of its own. A second send answers the session that is already there.
- A key cannot change or delete a session. Do that in the app.

## Limits

Writes: 60 at once, then one a second for each key. An empty bucket answers 429 with `Retry-After`; wait and send the same climb again. 400, 403 and 404 stay the same when repeated.

## An example

```sh
curl -X POST "https://<your server>/api/v1/gyms/<gymId>/ascents" \
  -H "Authorization: Bearer $BLOCWERK_KEY" \
  -H "Content-Type: application/json" \
  -d '{ "grade": "6B", "type": "Send", "loggedAt": "2026-12-20T18:05:00+01:00", "clientRequestId": "0b9f6c1e-6f0e-5d0a-9a53-3f1f3f0f7a11" }'
```
