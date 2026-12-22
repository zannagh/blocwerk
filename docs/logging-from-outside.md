# Logging climbs from outside

A script of your own can log the climbs you did in a gym, for example to bring them over from another service. It uses a personal key and logs for the key's owner only.

## The key

Make one under *Settings → API keys* and tick **Allow this key to log climbs in gyms**. The tick can be set or taken away later in the list of keys. It is off on every key made before it existed.

With the tick a key can find gyms and log, list and delete its owner's climbs there. It cannot see other people's climbs, change a gym or start a session. A key without it is refused on these routes.

Send it as `Authorization: Bearer <token>`.

## The calls

| What | Call |
|---|---|
| Find the gym once and keep its `id` | `GET /api/v1/gyms/search?name=&town=` |
| Log a climb | `POST /api/v1/gyms/{gymId}/ascents` with `{ grade, type, loggedAt, clientRequestId }` |
| What is already there | `GET /api/v1/gyms/{gymId}/ascents?page=&limit=`, or `GET /api/v1/me/gym-ascents?page=&limit=` for all gyms |
| Take one back | `DELETE /api/v1/gyms/{gymId}/ascents/{id}`, or `DELETE /api/v1/me/gym-ascents/{id}` |

- `grade` is a Font or V grade (`6B+`, `V4+`). It is stored as Font. Colours or points of a gym have to be turned into a grade by the script.
- `type` is `Attempt`, `Send` or `Flash`.
- `loggedAt` is when you climbed, with its offset (`2026-12-20T18:05:00+01:00`). Without it the climb counts as done now. More than five minutes ahead of the server is refused.
- The fields and answers in full are in [companion-api.md](companion-api.md#logging-by-grade).

## Running it twice

Give every climb a `clientRequestId`: a UUID the script always computes the same way from the climb's id at the source, for example a version 5 UUID. A second send with the same id answers the climb that is already saved and changes nothing.

- To correct a climb, delete it and log it again. The id is free again after the delete.
- An id belongs to one gym. Using it in another one is a 400.
- The lists go back 1000 climbs. The ids make sure nothing is doubled, so a sync does not need to read them first.

## Limits

Writes: 60 at once, then one a second for each key. An empty bucket answers 429 with `Retry-After`; wait and send the same climb again. 400, 403 and 404 stay the same when repeated.

## An example

```sh
curl -X POST "https://<your server>/api/v1/gyms/<gymId>/ascents" \
  -H "Authorization: Bearer $BLOCWERK_KEY" \
  -H "Content-Type: application/json" \
  -d '{ "grade": "6B", "type": "Send", "loggedAt": "2026-12-20T18:05:00+01:00", "clientRequestId": "0b9f6c1e-6f0e-5d0a-9a53-3f1f3f0f7a11" }'
```
