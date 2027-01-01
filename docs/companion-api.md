# Companion app: what a device key may read

The iPhone app links to an account through `/device-link` (or signs in with Apple, or with a username and password) and gets a **device key**: a personal `bwk_` key marked as a device (`ApiKeys.IsDevice`, claim `blocwerk:apikey_device`). It is listed as "iPhone: <device>" under *Settings → API keys* and can be revoked there.

With that key the app reads exactly what the offline web client (`/v/`) reads, as the key's owner. A personal key made by hand on the settings page still cannot read any of it.

## Routes

Send `Authorization: Bearer bwk_…`. No cookie and no antiforgery token. The routes in this table are `GET` (the image and document routes take `HEAD` too); the writes are listed under *Your marks* below.

| Route | Before | Now |
| --- | --- | --- |
| `/api/walls/{w}/docs` | human, share token, kiosk; every key 404 | the same, plus a device key |
| `/api/walls/{w}/d/{kind}/{sha}` | the same as above | plus a device key |
| `/api/walls/{w}/a/{sha}`, `/a/{sha}/{width}` | the same as above | plus a device key |
| `/api/walls/{w}/manifest` | the same as above | plus a device key |
| `/api/walls/{w}/changes` | the same as above, rate limited per address | plus a device key, same limit |
| `/api/walls/{w}/feed/stream` (SSE) | the same as above, rate limited per address | plus a device key, same limit |
| `/api/me/changes` | signed-in human only (outside the API-key surface) | unchanged |
| `/api/me/walls/{w}/mine` | signed-in human only (outside the API-key surface) | unchanged |
| `/api/v1/me/walls` | did not exist | **device key only**: the web My Walls list (the walls the owner is a member of, same order), with `id`, `name`, `memberCount`, `hasPhoto`, `photoSha`, `role` (Admin, Moderator or Member; the owner is Admin) and `isOwner` (read the card photo as `/a/{photoSha}/640`); rate limited |
| `/api/v1/me/changes` | did not exist | **device key only**, same handler as `/api/me/changes`, rate limited |
| `/api/v1/me/walls/{w}/mine` | did not exist | **device key only**, same handler as `/api/me/walls/{w}/mine`, rate limited |
| `/api/v1/walls/{w}/boulders/{b}/attempts` | did not exist | **device key only**: everyone's log on the boulder, newest first (see *Boulder reads*) |

**Removed photos.** `/api/walls/{w}/docs` can carry `removedPhotos: [sha]`: photos of this wall that an admin removed for good, usually because somebody can be seen on them. Delete every copy you keep of them (the original and all widths), also when the photo is not in any document any more. The list keeps its entries for good and never names a photo the wall has now; the field is left out while there are none.

`/api/me` stays cookie-only. The app uses the `/api/v1/me` aliases, because a key only authenticates on the API-key surface (`ApiKeySurface`).

## Boulder reads

- **Your rating.** `/api/v1/me/walls/{w}/mine` now carries `ratings: [{ boulderId, stars }]`, the caller's own star rating per boulder of the wall (absent from an older server's document). It lives there rather than behind a new `/api/v1/me/ratings?wallId=` read because the mine document is already the per-reader overlay the boulder list and page read, with one fetch per wall and the same gate (`MineAccessGate`). The feed already writes a `rating.mine` row to `/api/v1/me/changes` on every rating change, which tells the app to read the document again, exactly as for ticks and favourites.
- **Everyone's log.** `GET /api/v1/walls/{w}/boulders/{b}/attempts` answers `[{ id, userId, userName, type, timestamp, mine }]`, newest first, where `type` is `Attempt`, `Send` or `Flash` and `mine` marks the caller's own rows (the ones the web lets them delete). It calls the web page's own services (`IBoulderService.GetBoulderAsync`, then `IAttemptService.GetAttemptsForBoulderAsync`), so the visibility is the web's: members of the wall only, drafts included for them. A wall the owner is not a member of, an unknown boulder and a boulder of another wall all answer the same bare 404. Counted in the key's sync bucket (the one the documents and images share), `no-store`.

- **The wall as it was (Then / Now).** Two reads give the app the web boulder page's "Then" view and the revise page's "Hold to see original". **Device key only**, members of the wall (guests included), sync bucket, `no-store`. A wall the owner is not a member of, an unknown boulder, a boulder of another wall and a generation the wall never had (below 0 or above today's) all answer the same bare 404.
  - `GET /api/v1/walls/{w}/boulders/{b}/then` answers `{ generation, holds: [hold], boulderHolds: [{ holdId, type, usage }], missingHolds }`: the boulder's holds mapped onto an earlier generation through hold lineage (`IBoulderService.GetBoulderHoldsAtGenerationAsync`). `holds` are the hold rows of that generation, spelled as a hold of the `holds` document (without `product`); `boulderHolds` gives each one's role, as in the `boulders` document; both are ordered by hold id. `missingHolds` counts the boulder's holds that map to no hold of that generation (the web's "N holds have no match"). Without a query the generation is the one the web's Then view shows (`GetHistoricGenerationAsync`); a boulder with no older state answers `generation: null` and empty lists, and the app then offers no switch. `?generation=N` names the generation instead. When none of the boulder's holds maps to a hold of the generation, the answer is also `generation: null` with empty lists and `missingHolds: 0`, never a generation with every hold missing: as on the web, there is then no "Then" to draw. An archived boulder answers like any other.
  - `GET /api/v1/walls/{w}/generations/{g}/panels` answers `{ generation, panels: [{ id, col, row, generation, sha, type }] }`: per grid cell the newest promoted panel at or below `g`, by row then column, spelled as a panel of the `wall` document (`IWallPanelService.GetPanelsAsync(wall, generation)`). A staged capture is never in it. Read a photo as `/api/walls/{w}/a/{sha}`: the asset route resolves a superseded panel's photo by its hash like a live one. `sha` is null while a row is not hashed yet; that panel cannot be shown.
  - **Which panel a hold is drawn on** (the web's `RenderPanelId`). A hold whose `panelId` is one of `panels` is drawn on that panel. A hold with no `panelId` is drawn on the centre panel (0, 0) of `panels`. A hold may also name a panel that is not in `panels`: its row is of an older generation than the one asked for, and its cell was photographed again at or below that generation, so `panels` carries the newer row of that cell. Such a hold is not drawn, on the web and in the app: its coordinates belong to a photo the view does not show. It is not counted in `missingHolds`, which counts only holds without a row. When no hold at all lands on a panel, there is nothing to show and the app offers no switch.
- **Pull direction.** A hold of the `holds` document and of `GET /api/v1/walls/{w}/panels/{p}/holds` may carry `pull: { dx, dy }`: the direction a climber pulls on the hold, drawn in the web's hold editor (a jug's arrow points down, an undercling's up, a sidepull's sideways). It is the arrow's tip as an offset from the hold's centre, in the convention of `shape`/`shapePoints` (fractions of the panel photo's width and height), so it points the right way on the photo without knowing its pixel size; for an angle, take `atan2(dy * height, dx * width)` with the photo's pixel size. Only the direction means something, not the length. Left out when none is set. The panel hold batch keeps it unless an update sends `pull`.
- **Suggested pull direction** (from contract 1.20.0). A hold without a `pull` may carry `proposedPull: { dx, dy, certainty }` in the `holds` document and the panel hold read: what a model thinks, which nobody has confirmed. Draw it so that it does not look like a set one, and say that it is a suggestion. `certainty` runs from 0 to 20 and is a rank, no percentage: from 6 on a plain arrow, from 3 on a guess (dashed), below 3 show that the direction is not known. It appears a while after the hold: the wall's feed says so with a `wall.resync`. Only who may edit the wall's holds gets it (owner, admins, moderators): for members, guests, share links, kiosk tablets and public pages the field is absent, as it is without a suggestion. The app cannot write it. To keep a suggestion send its `dx` and `dy` as `pull` in the batch's update, from contract 1.21.0 with `pullWasSuggested: true`: it is then written only while the hold still has a suggestion. When somebody set or removed the direction meanwhile, the hold keeps what it has; that is no error, and the answer's `holds` show it. Send it always, because removing a suggestion does not raise the hold's `revision`, so `expectedRevision` does not notice. Any `pull` with a direction ends the suggestion for good, also when that `pull` is cleared later. `pull: null` on a hold that has only a suggestion changes nothing; `dropProposedPull: true` (from 1.21.0) removes it. An older server ignores both fields.
- **Squeeze axis.** A pinch may also carry `squeeze: { dx, dy }` (in the `holds` document and the panel hold read): the line along which thumb and fingers press towards each other, drawn in the web editor's Pull tool (Squeeze). It is stored like `pull` (an offset in photo fractions; only the line means something), but it has no direction: `a` and `-a` are the same axis, so it is stored pointing right, or straight down when vertical. Left out when none is set; read-only for the app, and the panel hold batch keeps it in both readings.
- **What the last update did.** A hold of `GET /api/v1/walls/{w}/panels/{p}/holds` (and of the batch's answers) has `change: { kind, text }`, or null when it stayed as it was: `kind` is `New`, `Moved`, `Changed` or `NotFound` (treat an unknown one as none), `text` a line to show, such as "Moved 6 cm". The rules are the web editor's highlight. On a panel no update has been through, no hold is `New`. A server without it leaves `change` out: offer no highlight then.
- **Marked as changed.** A hold of `GET /api/v1/walls/{w}/panels/{p}/holds` (and of the batch's answers) has `markedChanged`: somebody marked it as physically changed, itself or its linked hold on a more central photo. `needsReview` beside it is also set by detection, a wall update and a merge, so it does not say that. The batch's `markedChanged` list sets it and `markedUnchanged` takes it back; a second mark on a marked hold forgets nothing, the first one forgets pull, squeeze and product, and taking it back does not return them. It stays with its photo: after a wall update it is false. False too for a hold marked before the field existed; a server without it leaves it out.
- **Hold products.** A hold may name the shared hold product it is (`product` in the `holds` document, `productId` in the panel hold read): the manufacturer's model, shared by every wall, so a fixed link or picture shows everywhere. The `holds` document lists the products its holds are in `products: [{ id, manufacturer, name, buyUrl, imageSha }]` (left out when none). The picture is at `GET /api/hold-products/{id}/image` (public, no key needed: catalogue data, not personal; `ETag` is the hash, so send `If-None-Match`; 404 without a picture); `imageSha` changes when it does. A product edit, rename or merge writes a `wall.resync` to every wall where a live hold is that product, so the document is fetched again; an old id of a merged product still answers on the image route. Products are set in the web's hold editor; the panel hold batch keeps them in both readings. **Approval:** a product or manufacturer added by someone who is not an app admin waits for one. Until it is approved, the document lists it by its name only (`buyUrl` and `imageSha` left out) and the image route answers 404 to everyone but its creator and app admins. A change its creator makes to an approved product is only a proposal: the document keeps serving the approved version until an app admin approves the change. Approving or rejecting writes the same `wall.resync`.
- **Grade discussions, live.** The feed (`/changes`, `/feed/stream`) has the kind `discussion.changed`: a message of a boulder's grade discussion was written or removed, or a round opened or closed. Members of the wall only; `boulderId` is the boulder, `entityId` the message or round, no `data`, no content. Read the boulder's discussion again. A dispute that lapses (a vote or log taken back, a voter suspended) closes with one too.
- **A gym section's feed.** The same two routes answer for a section's id, to whoever may read the section, signed in or with a linked device key. Kinds: `comment.added`, `comment.deleted`, `discussion.changed`, `boulder.stats`, `boulder.changed`, `boulder.deleted`, `wall.resync`. Every envelope is a signal with no `actor`, `data` or content, because names in a section are made up per reader: read what changed again through the section's own routes. A draft's and a taken-down boulder's rows reach its author and the gym's people only (`boulder.changed` and `boulder.deleted` reach everybody who reads the section). Blocks do not thin this feed: a blocked person can stay listed there under a made-up name, and a missing signal would tell whose it is.
- **Deleting a hold that was added offline** (from contract 1.22.0). `deleted` of the hold batch also takes the `clientId` a hold was added with, for a hold whose new id never reached the app. One batch may not add and delete the same `clientId` (400). From the same version, settle all on the look-over also takes `kind: UnsureLink`.

## Your marks

The app writes the owner's marks on a boulder with the offline web client's bodies, service calls and answers (`/api/offline/*`), so a write from the app lands exactly as one from the browser. **Device key only**, `no-store`, and limited per key (not per address): a bucket of 60 writes, refilled 1 a second, shared by every device write; beyond it 429 with `Retry-After: 1`.

| Route | Body | Answer |
| --- | --- | --- |
| `POST /api/v1/me/ratings` | `{ boulderId, stars: 1-5 }` | `{ applied: true, clientRequestId, result: { stars } }` |
| `DELETE /api/v1/me/ratings/{boulderId}` | none | `result: { stars: null }`; no rating is a no-op |
| `POST /api/v1/me/favorites` | `{ boulderId, favorite: bool }` | `result: { favorite }` (absolute, never a toggle) |
| `DELETE /api/v1/me/favorites/{boulderId}` | none | `result: { favorite: false }` |
| `POST /api/v1/me/projects` | `{ boulderId, project: bool }` | `result: { project }` |
| `DELETE /api/v1/me/projects/{boulderId}` | none | `result: { project: false }` |
| `POST /api/v1/me/comments` | `{ boulderId, text, clientRequestId? }` | `result: { commentId }`; the same `clientRequestId` returns the stored comment |
| `DELETE /api/v1/me/comments/{commentId}` | none | `result: { commentId }`; the caller's own comments only |
| `POST /api/v1/me/attempts`, `DELETE /api/v1/me/attempts/{id}`, `PUT /api/v1/me/attempts/{id}/time` | unchanged (any personal key) | ticks and attempts, with `clientRequestId`, `timestamp`, optional `timeIsWallClock` for a picked date, optional `laps` for a circuit, and optional `pastSessionId` for a past session open for logging |

When logging a picked date, send `timeIsWallClock: true` and the selected local clock time as `timestamp` in ISO 8601 form. The offset is ignored, so `2026-12-02T00:15:00Z` and `2026-12-02T00:15:00+01:00` both mean December 2 at 00:15. Omit the flag for taps, including offline replays, and send the real instant.

**Circuits.** A boulder climbed in laps has `lapGrades` in the boulders document: the grades of two, three and more laps, in that order; `grade` is the one of one lap, and more laps than graded count at the last grade. A boulder without `lapGrades` is no circuit. Log a send or flash on one with `laps`, 1 to 99 (anything else is a 400); omitted counts as one lap. On an attempt, or on a boulder that is no circuit, `laps` is ignored. `/api/v1/me/walls/{w}/mine` gives the caller's most laps in a tick as `maxLaps`; it stays when the setter takes the lap grades away, so show it only together with `lapGrades`.

**Grades in between.** A wall can allow grades between two neighbours: `6B+/6C`, or `V4+/5` on the V scale. Its `wall` document then says `inBetweenGrades: true`. They count the mean of both grades, and a grade filter for either one should find the boulder. 5+ and 6A are both V2, so `5+/6A` reads `V2` there. Offer them in pickers only on such a wall, but show one wherever it comes: a boulder keeps its grade when the wall switches them off, and sending it back unchanged, in either scale, is accepted. A grade proposal with any other in-between grade is then a permanent refusal (`This wall uses whole grades only.`); a boulder is saved with the easier neighbour instead (see *Setting boulders*). A section of a gym always takes them, without a switch, for a boulder's grade and for votes on it; its boulders are added, changed and searched (`similar`) with them. Climbs logged in a gym by grade alone take whole grades only.

A refusal is `{ message, permanent }`. `permanent: true` means a retry can never succeed, so a queue drops the entry: 400 for a bad body (no boulder id, stars outside 1-5, empty text or more than 1024 characters), 404 for an unknown boulder, a boulder on a wall the owner is not a member of (the same answer, so it does not tell the boulder exists), or a comment that is not the owner's or is already gone, 403 for a draft (attempts). A `clientRequestId` is a replay key for its own sender only: another user's write with the same id is their own new write. The empty id is a 400, and so is a comment id reused on another boulder. `permanent: false` (401, 500) means keep it queued and retry.

## Profile

**Device key only**, rate limited like the feed, `no-store`. The fields are what the web profile page keeps on the account. Appearance, zoom lens and editor toolbar are stored in a browser cookie, so they are not here. Avatar changes and account security (e-mail, password, two-factor, linked accounts) stay on the web.

| Route | Body / query | Answer |
| --- | --- | --- |
| `GET /api/v1/me/profile` | none | `{ id, name, accountName, customDisplayName, role, memberSince, avatarUrl, homeWallId, homeGymId, gradeScale: "font"\|"v", gymGrades: "gym"\|"usual", notifications: { SessionStarted: true, … }, appleLinked, sharesInfoOnPublicWalls, sharesInfoInGyms, shownOnPublicWalls: "nothing"\|"madeUp"\|"name", shownInGyms: (the same), timeZone }` |
| `PATCH /api/v1/me/profile` | merge patch: `{ displayName?, homeWallId?, homeGymId?, gradeScale?, gymGrades?, sharesInfoOnPublicWalls?, sharesInfoInGyms?, shownOnPublicWalls?, shownInGyms?, timeZone?, notifications?: { BoulderAdded: false } }` | the whole profile, as `GET` |
| `GET /api/v1/users/{id}` | `?windowDays=90&groupBy=Week` | `{ id, name, role, memberSince, avatarUrl, progression }` (`progression` as `/api/v1/me/progression`) |

- **PATCH.** A field you leave out stays as it is. `displayName: null` (or blank) resets it to the account name, and `homeWallId: null` clears the home wall, `homeGymId: null` the home gym. The answer is 400 for an unknown field, a `gradeScale` other than `font` or `v`, a `gymGrades` other than `gym` or `usual`, an unknown notification type, a non-boolean value, a display name over 256 characters or with invisible or text-direction characters (bidi overrides and isolates, direction marks, zero-width characters; a zero-width joiner between two emoji, as in the woman climbing, is fine; the web's save follows the same rule), a home wall that is not public and that you are not a member of, a `homeGymId` of a gym you can't see, or a `homeWallId` and a `homeGymId` with a value in the same patch. At most one of the two is set: setting one clears the other. A hidden gym stops being the home of everybody who has no role in it. A public home wall is cleared when it is made private, or when its gym is hidden or deleted and it is not public by itself; members and the gym's maintainers keep it. While a wall is being updated it stays the home wall, and a visitor can't open it. A refused body changes nothing. The patch takes the per-key write limit (60, then 1 a second); the reads take the feed's.
- **gymGrades** (contract 1.4.0). What the person reads in gyms with grades of their own (*A gym's own grades*): `gym`, the default, the level's name; `usual` their `gradeScale`. With `usual` a boulder that has a level reads `~6B` while `exact` is false, `≥ 7B` when the level's `to` is null too, and plain `6C` with `exact` true; its page adds the level's range beside a rough one, and filters go by grade. It changes what is shown, never points, and no other answer depends on it: the app reads it here. An older server does not send it and refuses it in a `PATCH` (400, unknown field), so offer the setting only when `GET` has it.
- **timeZone.** The zone the person's days are counted in, as an IANA name ("Europe/Berlin"); `null` until a device reports one, and days are UTC days then. Send the phone's zone when it differs from the answer of `GET`. An unknown name or `null` is a 400. Only the person sees it.
- **sharesInfoOnPublicWalls.** The account's switch "allow sharing my info on public walls": `false` until the person turns it on, `true` or `false` only in a `PATCH` (anything else is a 400). Off, visitors of a public wall who are not members see the person under a made-up name that changes with every visit, without their picture, their videos or the text of their comments, and boulders they set credited to "a setter"; where the wall shows a leaderboard, their scores stay visible under that name. That is what the visit routes of this API give; the `visitor` routes and the website's guest pages show the text of their comments (without names, links, mail addresses and phone numbers), their climbs and the boulders they set under the made-up name too, so an app that explains the switch must say so. On, they see the person's name, picture, videos, comments, name on boulders they set and place on the leaderboard. A hidden, suspended or erased account is never shown to visitors, whatever the switch says. Somebody who shared before and switches it off gets no made-up name again: visitors knew their comments by the real name, so they see no comment, no activity and no score of theirs, and "a setter" on their boulders. Say so before the switch goes on. On the website and through the `visitor` routes visitors read the text of comments written after the person closed the notice below, under the made-up name.
- **sharesInfoInGyms.** The account's switch "allow sharing my info in gyms", apart from the one for public walls: `false` until the person turns it on, `true` or `false` only in a `PATCH` (anything else is a 400). It is about the sections of a gym, which everybody signed in reads. Off, the person's comments stand there under a made-up name and their beta videos are not shown to others; on, their name stands with both, also with everything they wrote and uploaded before: old videos, hidden until then, are shown to everybody signed in. Off after it was on, others see neither. Send `true` only from a screen that says this; a yes to `sharesInfoOnPublicWalls` is not one to gyms.
- **shownOnPublicWalls and shownInGyms.** The same two settings with all three answers: `nothing` (others see nothing the person did, on public walls also no placeholder of their comments; boulders they set stay, by "a setter"), `madeUp` or `name`. `GET` gives what holds: `nothing` also for who shared before and stopped. In a `PATCH`, `madeUp` is a 400 once the name was shown in that place, anything but the three names is a 400, and so is sending the answer together with the switch of the same place. The switches go on working: on is `name` and ends `nothing`, off leaves `nothing` as it is. Back from `nothing` to `madeUp`, visitors of public walls read only comments written from then on; in gyms the older ones show again. Two accounts joined: `nothing` on either one counts.
- **The notice about public walls.** `GET /api/v1/me/public-wall-notice` (device key) answers `{ walls, sharesInfo, leftOut, commentsSince, asOf }` when a wall of this person is public and they were not told, else 204. `POST /api/v1/me/public-wall-notice/seen` with `{ "asOf": <the value from the GET> }` once the person has closed it: 204, also when there was nothing to close; 400 without `asOf`. The first time is stored by the server's clock and moves only when the person goes back from `nothing` to `madeUp`: visitors read comments this person writes after it, and none before. So send it only when the person really saw the text, never on their behalf or in the background. It comes back when another wall of theirs is made public; `walls` then names the new ones. The text: with `sharesInfo`, visitors see name, comments, videos, boulders set and climbs logged. With `leftOut` (the answer `nothing`, or shared before and stopped), they see none of the comments, nothing the person did and "a setter" on their boulders. With neither, visitors can read comments "from now on" (`commentsSince` null) or since `commentsSince`, and see boulders set and climbs logged, under a made-up name. To both, sharing or not, the text also says that the owner can show visitors the wall's leaderboard, with the person's hardest send and score, under their name or the made-up one; with `leftOut` no scores are shown. Somebody who uses only the app stays unread until the app shows this.
- **Other members.** The web page's rule applies: you see a profile when you share a wall with that person (or it is your own). Anyone else, and an unknown id, gets 404. `windowDays` is clamped to 7–365. `avatarUrl` is the web's `/api/users/{id}/avatar`, which needs no key.

## Push notifications (APNs)

The app's push token, so the server can send the same notices as the web's push (comments, sends and beta videos on
your boulders, new boulders and sessions on your walls, 3D and scan notices, a wall update ready to review for the
wall's owner and admins, and reports for the wall's admins and the app admins). Which kinds arrive is the profile's `notifications` list (all on by default). **Device key only**, `no-store`, per-key write limit. The routes work whether or not the server has an APNs key; without one it
stores the token and sends nothing (see `docs/runbooks/apns.md`).

| Route | Body | Answer |
| --- | --- | --- |
| `PUT /api/v1/me/devices/apns` | `{ token, environment?: "production"\|"sandbox", instanceUrl? }` | 204; 400 `{ message }` for a token that is not 32-200 hex characters, an unknown environment, or an `instanceUrl` that is not an absolute http(s) address |
| `DELETE /api/v1/me/devices/apns` | none | 204 (also when none was stored) |

- **One token per device key.** `PUT` again whenever the token changes (Apple rotates it); the new one replaces the
  old one. A token another key holds moves to the caller. `DELETE` on sign-out, before the key is dropped. Revoking
  or deleting the key (web *Settings → API keys*) removes its token too.
- **Environment.** `sandbox` for builds run from Xcode (development signing), else `production` (the default).
- **Payload.** `aps.alert { title, body }`, `aps.sound: "default"`, `aps.thread-id` (the notice's tag), and the
  custom keys `url` (a path on the instance, as the web uses it: `/walls/{w}`, `/walls/{w}/boulders/{b}`,
  `/walls/{w}/update`, `/walls/{w}/3d`, `/`), `tag`, and `instance` (the `instanceUrl` the app sent, so a tap opens
  the right instance). No badge. `apns-collapse-id` is the tag: a newer notice of the same kind about the same
  boulder or wall replaces the older one.
- **Privacy.** The text names only what the web's push shows (the actor's display name, the wall and boulder names).
  A hidden account's actions are announced to nobody.

## Sign in with Apple

The app can sign in with the user's Apple ID instead of the browser device link, once the Apple ID is linked to the account. The app uses `ASAuthorizationAppleIDProvider`; the server checks the identity token against Apple's public keys (`https://appleid.apple.com/auth/keys`, cached, refetched for an unknown key id at most once a minute): RS256, issuer `https://appleid.apple.com`, an audience from `AppleSignIn:AllowedAudiences` (by default only the app's bundle id `me.zannagh.blocwerk.ios`; a configured list replaces it; the web flow's Services ID, `APPLE_SIGNIN_SERVICES_ID` (else `me.zannagh.blocwerk.web`), is in `AppleSignIn:WebAudiences` and never accepted here), unexpired with a minute of skew, and its `nonce` claim the SHA-256 of a nonce this server issued. Only `sub` is used; the token's e-mail never picks an account.

| Route | Auth | Body | Answer |
| --- | --- | --- | --- |
| `POST /api/device-link/apple/nonce` | none, 20 a minute per address | none | `{ nonce }`: 5 minutes, single use; signed by the server, nothing stored until it is spent; 429 past a server-wide cap |
| `POST /api/v1/me/apple` | device key, per-key write limit | `{ identityToken, nonce, authorizationCode? }` | 204; 400 `{ message }` bad token or nonce; 403 `{ message }` key older than 15 minutes; 409 `{ message }` Apple ID linked to another account, or the account already has one |
| `DELETE /api/v1/me/apple` | device key, per-key write limit | none | 204 (also when none was linked) |
| `POST /api/device-link/apple` | none, 10 a minute per address | `{ identityToken, nonce, device, authorizationCode? }` | 200 `{ token, keyId, name }` as `/api/device-link/token`; 400 `{ error: "invalid_grant" }`; 404 `{ message }` not linked; 429 |

- **Nonce.** Fetch one per Apple request, set `ASAuthorizationAppleIDRequest.nonce` to its lowercase hex SHA-256, and send the nonce itself with the token. Every use spends it, success or not.
- **Authorization code.** Optional: `authorizationCode` is `ASAuthorizationAppleIDCredential.authorizationCode` of the same request, as UTF-8 text. After the sign-in or link went through, the server trades it at Apple for a refresh token, keeps that encrypted, and withdraws it at Apple once the Apple ID is unlinked or the account is gone. It never changes the answer: without the field, with a code Apple refuses or with no Apple key on the server, everything works as before. The answer waits for Apple up to 5 seconds.
- **Linking.** Only from a device key minted within the last 15 minutes, so offer the Link button right after sign-in (or say "Sign in again on this iPhone to link your Apple ID" on 403). Only while the account has no Apple ID: a device never replaces one (409 "Unlink it on the web first"). One Apple ID opens one account per instance (409). Link and unlink write a `user.profile` row for the owner's devices, so `appleLinked` is read again. The web profile shows the link under Account with the device that made it and when, and can unlink it. A password reset or change and turning two-factor on or off unlink it too. On the web, an Apple ID linked in the app opens a session (or passes the account-deletion step-up) only after its owner confirmed it there once: the first web Sign in with Apple asks for one sign-in with the password or another sign-in method of the account, then shows the device and time of the link and asks to confirm or remove it, unless Apple is the account's only way in.
- **Signing in.** A linked Apple ID mints a device key exactly as the device link's code exchange: named `iPhone: <device>`, an older key of the same name revoked, at most 5 live device keys, idle expiry after 90 days, refused from a kiosk tablet (403). Not linked: 404 `{ "message": "No Blocwerk account is linked to this Apple ID on this instance. Sign in once and link it under Profile." }`.
- **Limits.** Both anonymous routes are limited per address. Nonce issuance also has a server-wide cap (1000 a minute) as a backstop; sign-in has no server-wide limit, so nobody can lock others out by spending it.
- **Account changes.** Erasing the account removes the link. Merging an account moves its Apple ID onto the surviving account unless that one already has its own.

## Sign in with a username and password

The app can also sign in with the account's login username (or its confirmed e-mail address) and password, as the web sign-in form does. It is meant for accounts without an Apple ID or a browser at hand, such as a demo account. The account must have set a password on the web; the route never creates an account and never sets a password.

| Route | Auth | Body | Answer |
| --- | --- | --- | --- |
| `POST /api/device-link/password` | none; 5 a minute per address, 10 per 15 minutes per account | `{ login, password, totpCode?, device }` | 200 `{ token, keyId, name }` as `/api/device-link/token`; 400 `{ error }`; 429 with `Retry-After`; 403 `{ message }` from a kiosk tablet; 404 when turned off |

- **The web's checks.** The route calls the web form's own checks (`PasswordCredentialCheck`, shared by `/account/password` and `/account/totp/verify`): the same lookup, password verify, lockout and code check. A login is looked up as the login username first and then, with an `@`, as a confirmed e-mail address, case ignored.
- **Errors.** `invalid_grant` for an unknown login, an account without a password, a wrong password and a locked account, all alike and each spending one password hash, so neither the answer nor its timing tells which accounts exist. `totp_required` only after a right password, when the account has two-factor on: send the same body again with `totpCode`, the six digits or a recovery code (16 characters, at most 64 with spaces and dashes; case does not matter). `invalid_totp` for a wrong code or one already used. `last_recovery_code`, with a `message` to show, for the last recovery code: it signs in only on the web, where two-factor can go off in the same step; the code stays and no wrong try is counted. `invalid_request` for a missing field, a login over 320 characters, a password over 1024 or a bad device name.
- **Lockout.** Wrong passwords and wrong codes count together (a code already used doesn't count, it answers `invalid_totp` until the next one): 5 lock the account for 15 minutes, on the web and here alike, and while it is locked even the right password answers `invalid_grant`. With two-factor on, only a right code clears the count; a right password alone does not.
- **The key.** It is minted exactly as by the device link's code exchange: a device key named `iPhone: <device>`, an older key of the same name revoked, at most 5 live device keys, idle expiry after 90 days. It is fresh, so the app can link an Apple ID (`POST /api/v1/me/apple`) within the next 15 minutes.
- **Limits.** 5 attempts a minute per client address and 10 per 15 minutes per account, successes included; both are far tighter than the per-key write bucket. An existing account is counted by its id, so its username and its e-mail share one budget; a login that names no account is counted by its text (trimmed, case ignored). The account lockout stays the cap per account.
- **Kiosk.** A kiosk tablet gets 403 before the credentials are looked at, so it never counts toward or clears the lockout and never uses up a code.
- **Responses** are `no-store`. JSON bodies only, so a cross-site form cannot post.
- **Turning it off.** `DeviceSignIn:PasswordEnabled` (env `DEVICESIGNIN__PASSWORDENABLED`), on by default. Off, the route answers a bare 404 whatever the body (checked before the body is read), and the app offers the browser link and Sign in with Apple only. The web form is not affected.
- **Account security stays on the web.** A key from this route is a device key like any other: it cannot change the password, two-factor, linked accounts or keys (*Sign-in and security* below).

## Demo wall (no account)

An app with no account, signed out or not yet on any wall, finds the instance's demo wall here and reads it like any share link: no key, no cookie.

| Route | Who | Answer |
| --- | --- | --- |
| `GET /api/v1/demo` | anyone, no credential | `{ wallId, name, readToken, updatedAt }`; 404 when the server has no demo |
| `GET /api/v1/public-walls?page=&limit=` | anyone, no credential | `{ walls: [{ id, name, photoSha }], nextPage }`, by name; `page` 0 to 19, `limit` 1 to 50 (default 20); `nextPage` is `null` on the last page. Nothing about people. The route does not exist (404) while the server has public walls switched off. 30 requests a minute per address, then 429; `public, no-cache` (revalidated on every use). A listed wall is read with no credential and no token on its `/docs`, `/d/`, `/a/`, `/changes` and `/feed/stream` routes. |
| `GET /api/walls/{w}/visitor` | anyone, no credential (no API key) | What the wall page shows a visitor about people: `{ activity: [{ type, on, name, madeUp, tick, boulder, grade }], members: [name], leaderboard: [{ name, madeUp, hardestSend, score }], view3D }`. At most 5 activity rows, newest first; `tick`, `grade` and `hardestSend` are missing when there is none; `on` is the day, never the time. `members` are those who share their info; nothing says how many do not. `leaderboard` is missing where the owner has not switched it on for visitors. Whoever does not share has a made-up name (`madeUp`), the same within one answer and new in the next, or is left out if they chose that. `view3D` is `Ok` when `/walls/{w}/3d?frame=app` (`&boulder={b}` for a boulder's holds) has something to show, which opens in a web view with no credential. 404 for a wall that is not public now; 401 while the server has public walls switched off. Counted together with the visits below; `no-store`, and not to be kept. |
| `GET /api/walls/{w}/boulders/{b}/visitor` | anyone, no credential (no API key) | The same for a boulder: `{ comments: [{ name, madeUp, text, on }], activity: [...] }`, as on the boulder's page: comments oldest first and at most 20, without the names of people who do not share. 404 for a boulder a visitor does not see. |
| `GET /api/walls/{w}/boulders/{b}/visit` | anyone, no credential (no API key) | `{ visit, expiresAt }`: a new visit to the public wall, for its comments, clips and avatars at `/api/walls/{w}/visits/{visit}/...` until `expiresAt` (4 hours). A comment's text comes without mail addresses, phone numbers and the names of people who do not share their info ("someone" stands for them); a comment or clip with an open report is left out; only people who share their info have an `avatarHandle`. 404 for a boulder that is not a published one of a wall that is public now; 401 while the server has public walls switched off. Counted per address as a page load is (120 at once, then 120 a minute); `no-store`. 404 too while a report about the boulder is open. |
| `GET /api/gyms/visitor?page=` | anyone, no credential (no API key) | `{ gyms: [{ id, name, address }], nextPage }`: the gyms that are not hidden, by name, 50 a page. The four gym routes answer 404 for everything that is not to be seen, the server's public walls being switched off included; they are `no-store` and counted per address with the visits below. |
| `GET /api/gyms/{g}/visitor` | anyone, no credential (no API key) | `{ id, name, address, sections, map, mapBoulders }`: the open sections in the shape of `GET /api/v1/gyms/{g}/sections` and the published `map` of `GET /api/v1/gyms/{g}/map`, null without one. `mapBoulders` are the dots of the map: `[{ id, sectionId, name, grade, holdColor, setOn, place: { x, y }, level }]`, the standing boulders of the open sections that have a place (2000 at most, the latest set first), nothing else of them; empty without a map. A boulder with an open report is left out. |
| `GET /api/gyms/{g}/sections/{s}/visitor` | anyone, no credential (no API key) | `{ id, gymId, name, boulders: [{ id, name, grade, holdColor, setOn, rule, place, styles, holdTypes, level }] }`: what stands there now (300 at most), the latest set first. No person, comment, video or count of climbs. A boulder with an open report is left out until it is decided: here, in the counts of the sections and by its id (404). |
| `GET /api/gyms/{g}/boulders/{b}/visitor` | anyone, no credential (no API key) | `{ gymId, sectionId, sectionName, boulder }`, `boulder` as above, for a link to a standing boulder of an open section. |

- **Reading it.** Send `readToken` as `?token=` on `/api/walls/{wallId}/docs`, `/d/{kind}/{sha}`, `/a/{sha}`, `/manifest`, `/changes` and `/feed/stream`. The reader is an outsider, as with any share link: published boulders only, no ticks, ratings or comments of anybody, no "mine" marks. On a public wall a share token opens no more than the wall itself: its holder reads the public documents (`wall`, `holds`, `boulders`), without `comments` and `gallery`. In those, `createdAt` and `publishedAt` of a boulder are the day (noon UTC, a second apart in the order of that day), not the time, and a boulder with an open report is left out.
- **Writing.** Nothing. The token opens no write route, and the demo wall can't be joined: it has no members, no invite link, no visitor links, no kiosk and no 3D runner. `invite-link`, `rotate` and `visit-links` answer 404 as on any wall one is not on, and an old invite token answers 404 on `join`; the server refuses the same actions on the web too.
- **Which wall.** The server's `BLOCWERK__DEMOWALLID` (Helm `web.env.BLOCWERK__DEMOWALLID`, compose `DEMO_WALL_ID`) names it, and the route answers only while that wall is marked as a demo wall and has no members. Empty means no demo.
- **What is in it.** An anonymised copy of a real wall: its live panels and holds and its published boulders, with every setter and climber replaced by a made-up name ("Mara K.") that has no account behind it. Comments, beta videos, gallery photos, drafts and history are never copied. Ticks and star ratings are copied under the made-up names; the outsider reader above does not get them yet.
- **Keeping it.** Ask again on each start and on a pull to refresh rather than storing `readToken` for good: the server may replace it. `updatedAt` is the wall's last change the feed knows of (else when it was made). Cache the documents and assets by their sha as usual; the demo then also works offline once opened.
- **Limits.** `GET /api/v1/demo` allows 30 requests a minute per address (an IPv6 caller per /64), then 429 with `Retry-After`; it is never cached (`no-store`). See *Rules* for the document and image reads.

## Walls: members, links, joining

**Device key only**, `no-store`. The two reads take the feed's rate limit and the four `POST` routes the per-key write limit. These are the web wall page's member list and buttons, through the same service calls and so under the same rules.

| Route | Who | Answer |
| --- | --- | --- |
| `GET /api/v1/walls/{w}/members` | members | `[ { userId, name, avatarUrl, role, isOwner, joinedAt, isHidden } ]` in join order; `role` is `Admin`, `Moderator`, `Member` or `Guest`. `isHidden` marks a [hidden account](hidden-accounts.md), which only admins get here: leave it out of setter pickers |
| `GET /api/v1/walls/{w}/hold-links` | members (the numbers: admins and moderators) | `{ panelCount, linkCount, linksFinalized, pairs: [[holdId, holdId]] }`. The web's "link holds across panels" reminder shows while `panelCount >= 2` and not `linksFinalized`; for a plain member the three numbers are `null`. See *Linked twin holds* below |
| `POST /api/v1/walls/{w}/invite-link` | members (the Invite button) | `{ token, url: ".../join/{token}", expiresAt: null }`; the same link each time, made on first use |
| `POST /api/v1/walls/{w}/invite-link/rotate` | admins (Generate Share Link) | a new `{ token, url }`; the old link stops working |
| `POST /api/v1/walls/{w}/visit-links` | members (the Visit button) | `{ token, url: ".../visit/{token}", expiresAt }`; one-time, read-only; at most 20 an hour, then 429 |
| `GET /api/v1/join/{token}` | anyone with an invite token | `{ wallId, name, memberCount }` without joining, for "Join <wall>?"; 404 for an unknown token, 403 on a kiosk |
| `DELETE /api/v1/walls/{w}/members/{userId}` | admins (not the owner, not themselves) | 204; 404 for someone not on the wall, 403 for the owner or oneself, 409 when the membership changed at the same moment |
| `POST /api/v1/walls/{w}/leave?deleteBetaVideos=true` | members but the owner | 204; 403 for the owner, 409 when the membership changed at the same moment; `deleteBetaVideos` (default `true`) also deletes the caller's beta videos on this wall |
| `POST /api/v1/join/{token}` | anyone with an invite token | `{ wallId, name }`; joins as Member, joining again is a no-op; 404 for an unknown or replaced token |

A wall the caller is not a member of answers 404 on every wall route, as an unknown wall does. Links start with the configured server address (`Blocwerk:Server:Url`, env `SERVER__URL`) when it is set to a public address, else with the request's origin, as the web pages' own links do. A plain member gets 403 on `rotate`. A visitor link is redeemed in a browser (`/visit/{token}`), not by the app.

### Linking holds across panels

The web's "link holds across panels" tool, its reminder's *Finalize links*, and the wall setting *Panel that wins for linked holds*, through the same service calls (`IWallPanelService`, `ILinkedHoldWinnerService`) and so under the same rules. **Device key only**, `no-store`; writes take the per-key write limit, the read the key's sync limit. A wall the caller is not a member of is a bare 404; a member without the role gets 403 `{ message }`.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `POST /api/v1/walls/{w}/hold-links` | hold editors (owner, admins, moderators) | `{ holdAId, holdBId }` | the editor's `GET …/hold-links` answer. A pair linked already changes nothing. 400 `{ message }`: a hold linked to itself, a hold not on this wall, two holds of one panel. 409 `{ message }`: either hold already has a link to the other one's panel ("Break that link first") |
| `DELETE /api/v1/walls/{w}/hold-links/{a}/{b}` | hold editors | none | the same answer; either order; no such link is done already |
| `PUT /api/v1/walls/{w}/hold-links/finalized` | hold editors | `{ finalized: true\|false }` | the same answer. True hides the reminder for the wall's current generation (the next wall update or a new panel photo shows it again); false is the tool's "Show the reminder again". Absolute, so a retry is harmless |
| `GET /api/v1/walls/{w}/linked-hold-winner` | admins (the owner included) | none | `{ panels: [{ col, row, number }], chosen: { col, row }\|null, default: { col, row }\|null, isStored }`: the live panels by row then column, numbered as the wall page names them ("Panel 2/3"); `chosen` null while the default (the centre panel) wins; `isStored` also when the stored panel is gone |
| `PUT /api/v1/walls/{w}/linked-hold-winner` | admins | `{ panel: { col, row } \| null }` | the setting as `GET`. Changes no hold: it applies the next time linked holds are brought in line (a link, a merge, a panel photo or wall update applied). 400 `{ message }` for a cell no live panel is at |

- **Drawing the tool.** The holds of each panel are `GET …/panels/{p}/holds`; the links are the `pairs` of `GET …/hold-links`. The web colours a hold by its links to the other shown photo: none (blue), one (green, with the count; an arrow when its link goes to a third photo), two or more to holds of the same other photo (red, dashed: one of them is wrong, break it).
- **Who sees the reminder.** The hold editors, while `panelCount >= 2` and not `linksFinalized`. *Finalize links* on the web is not offered on a kiosk tablet; a device key never is one.
- **Suggestions from the 3D model.** The web's hint "N holds seem to appear on two photos without a link" with *Review*, *Link* and *Not the same*, for wall admins (`IHoldLinkSuggestionService`): `GET /api/v1/walls/{w}/hold-link-suggestions` answers `{ suggestions: [{ a, b, distanceMm }] }`, each side `{ holdId, panelId, panelName, x, y, radius, color }` (photo fractions, closest first; empty without a 3D model). `POST …/hold-link-suggestions/link` and `…/reject` take `{ holdAId, holdBId }` and answer the suggestions still pending, or 204 when the write was done but the list could not be read after it (read it again); 400 for a body without two different holds, 409 `{ message }` when the suggestion went out of date. Link is the normal cross-panel link; a rejected pair is not suggested again. Moderators and members get 403, as on the web.

**Linked twin holds.** On a wall photographed in several panels, one physical hold can appear on two panels as two holds, linked by an editor. `pairs` lists every link row of the wall as `[holdAId, holdBId]`, ordered by the first id and then the second. Links of older generations are included, because the server's `BoulderHoldReconciler` uses them too. To count or list a boulder's holds as the web does, merge each connected group of linked ids into one hold. A boulder may name only one twin or both. `linkCount` counts only the links between live holds of live panels, so it can be smaller than the number of pairs.

### Virtual holds and the wall border

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `POST /api/v1/walls/{w}/holds/{h}/make-actual` | hold editors (owner, admins, moderators) | none, or `{ detectedHoldId }` | `{ holdId }`, the virtual hold, now actual. With `detectedHoldId` it takes over that hold's place, look and links to neighbouring photos, and its name, grip type, pull, squeeze and product where it has none itself, and the detected one goes. A resend whose work is done answers the same. 400 `{ message }`: a hold that is no live hold of this wall, one that is not virtual when `detectedHoldId` is still there, a virtual `detectedHoldId`, holds on different photos, or holds linked to different holds on the same neighbouring photo. Without `detectedHoldId` a hold that is actual already answers 200, as it cannot be told from a resend |
| `POST /api/v1/walls/{w}/holds/join-virtual` | hold editors | `{ firstId, secondId }` | `{ holdId }`, the first one, which stays virtual; the second goes into it. A `secondId` no hold has any more is done already. 400 `{ message }`: a hold that is no live hold of this wall, one that is not virtual, a hold joined into itself, holds of two generations, the wall busy |
| `GET /api/v1/walls/{w}/border` | members | none | `{ panelId, points: [{ dx, dy }], canEdit }`: the points are 0..1 of the live centre panel's photo (`panelId`, null without one); no border is `points: []` |
| `PUT /api/v1/walls/{w}/border` | admins (the owner included) | `{ points: [{ dx, dy }] }` | as `GET`. Empty `points` removes the border; otherwise 3 to 200 points from 0 to 1, else 400 `{ message }` |

### Hold products

The shared catalogue a hold's `productId` points into. A product is `{ id, manufacturerId, manufacturer, name, buyUrl, imageSha, approval }`: the `holds` document's `products` entry plus `manufacturerId` and `approval` (`Approved`, `Waiting` or `Rejected`). A product's name, link and picture cannot be changed here. The reads of the shared catalogue belong to no wall and take any device key; who sees what follows **Approval** above.

From contract 1.25.0 a product also says what the hold is like, here and in the `holds` document's `products`:

- `mounts`: how it can be mounted, `"Screw"` and `"Bolt"`; left out or null when nobody has said.
- `set`: `[{ id, name }]`, the holds of the set it is sold as (`1/12`, `A`, ...), in their order; left out or null for a single hold.
- `prices`: `[{ region, amount, currency }]`, what the whole set costs, at most one per region (`Eu`, `Switzerland`, `UnitedKingdom`, `Usa`); left out or null without one.
- `wallImageSha`: the hash of the picture the wall shows. When it is not `imageSha` (always the shared picture), fetch `GET /api/hold-products/{id}/image?wall={w}&v={wallImageSha}`.
- `changedForWall` (only on the routes here): true when the wall asked for shows its own version of some of it.

A hold says which one of the set it is and how it is mounted: `setMember` (a `set` id) and `mount` in the `holds` document, `setMemberId` and `mount` in the panel hold read; `mount` is a list like `mounts`, the product's way when it takes only one. The panel hold batch takes `setMemberId` and `mount` when adding and updating: left out they stay, null clears them. A set member the product does not have is refused with 400, and so is a way it cannot be mounted; a hold that gets another product loses both.

A wall's editors may change a product's name, link, picture, mounts, set and prices **for their wall** on the website; an app admin takes such a change over for every wall or declines it. The `holds` document's `products` already carry the wall's version, and `GET /api/v1/walls/{w}/hold-products/{id}` answers one product that way. The app cannot change a wall's version.

An app older than 1.25.0 ignores the new fields; its saves leave `setMemberId` and `mount` as they are.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/hold-products/manufacturers` | any device key | none | `[{ id, name }]` by name: the approved ones, the caller's own waiting ones and those the caller has a product of (all for an app admin) |
| `GET /api/v1/hold-products?manufacturerId=` | any device key | none | `[product]` by name: the approved ones and the caller's own waiting or rejected ones (all for an app admin). Without `manufacturerId` 400 `{ message }` |
| `GET /api/v1/hold-products/{id}` | any device key | none | `product`; a merged product's id answers with the one it became, 404 for none. Somebody else's unapproved product answers with its names and `approval` only |
| `GET /api/v1/walls/{w}/hold-products/{id}` | whoever may read the wall | none | from contract 1.25.0: `product` as the wall shows it, with the wall's own changes. 404 for none, and for a wall the caller may not read |
| `PUT /api/v1/walls/{w}/hold-products/{id}/model?setMember=` | hold editors; not the wall tablet | `model/gltf-binary`, at most 5 MB | from contract 1.27.0: the 3D shape of the product, or of one hold of its set (`setMember` for a set, left out otherwise), for this wall. The server writes a new file from geometry and one texture. `product` back. 413 too large, 422 `{ message }` not a model it takes, 409 `{ message }` the set changed, 403, 404. It waits for an app admin, who takes it over for every wall or declines it. A set without `setMember` is 409 `{ message }`. Limits: 100 MB of shapes per wall and 5 GB in all (422 `{ message }`), 60 uploads an hour per account and two files read at a time (429 `{ message }`) |
| `DELETE /api/v1/walls/{w}/hold-products/{id}/model?setMember=` | hold editors | none | takes the wall's own shape away; the shared one shows again, if there is one. Send the shape's `sha256` as `If-Match`: when the wall's own shape is another one or none, 409 and nothing is removed. At a merged product's old id it is required |
| `GET /api/v1/walls/{w}/hold-products/{id}/model?v={sha}` | whoever may see the wall (device key, cookie, share link's `token`) | none | the GLB at a `url` of the product's `models: [{ setMember, url, sha256, bytes, ownOfThisWall }]`; `ETag` is the hash. The same list stands on the `holds` document's `products` (left out without one) |
| `POST /api/v1/walls/{w}/hold-products` | hold editors (owner, admins, moderators) | `{ manufacturer, name }` | `product`, found or made: names match by their letters and digits. A new one by someone who is not an app admin is `Waiting`. 400 `{ message }`: a refused name |

## 3D view

The app shows the web's 3D wall page in a web view, with no Authorization header and no script bridge. It asks the server for a one-time URL; opening it turns the URL's token into a cookie that shows that wall's 3D page and nothing else.

| Route | Auth | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/walls/{w}/view3d` | device key, members (404 otherwise), feed limit | none | `{ status }`: `Ok`, `NoGeometry`, `InvalidGeometry` or `UnderMaintenance` |
| `POST /api/v1/walls/{w}/view3d/session` | device key, members (404 otherwise), per-key write limit | `{ boulderId? }` | `{ url, expiresAt }`; 409 `{ message }` unless the status is `Ok`; 404 for a boulder of another wall |

- **Status.** The web 3D page's own checks: the wall as you see it, update mode (the admin running the update gets `Ok`, as on the web), an active geometry model that parses.
- **URL.** Absolute https on the instance's origin: `/walls/{w}/3d?boulder={b}&vt={token}`. Open it within `expiresAt` (60 seconds); it works once. The token is signed with Data Protection under its own purpose, bound to you, the wall and the boulder, and stored only as a hash; it is never the device key and is not derived from it.
- **Opening it.** A GET with the token checks it, checks again that you are still on the wall and that the device key that asked still works, sets the 3D view's own cookie (`blocwerk-view3d`, HttpOnly, Secure, SameSite=Lax, at most an hour; a visitor link's `blocwerk-visit` is never touched) and redirects to the page without the token, on the bound boulder. A used, late, forged or other-wall token answers 403 and sets nothing.
- **What the cookie reaches.** It counts only, for that one wall, on: the 3D page `/walls/{w}/3d`, its view3d document `/api/walls/{w}/d/view3d/…`, its images `/api/walls/{w}/a/…` and geometry textures, masks and splats `/api/walls/{w}/geometry/…` (GET and HEAD), the Blazor circuit (`/_blazor`) and static files. On every other page, wall and API it is ignored: the browser is plain anonymous there. In the circuit only the 3D page (and the layout's own islands) can start; any other page refuses to. The session is anonymous: no writes, no correction mode, no hold-link review, no feed. The back link is hidden.
- **Ending.** After an hour; or when you leave the wall or the device key that asked is revoked or expires: checked on every request and every minute in an open page.
- **Limits.** At most 10 live 3D sessions per member (429 `{ message }`). They are visitor-link rows of a 3D scope and never count toward, or open as, visitor links. The token is redacted from request traces.

## Activity

**Device key only**, `no-store`. These are the Activity page's own edits and its day panel, through the same `IProgressionService` calls. The edits take the per-key write limit, the day read the feed's.

| Route | Body | Answer |
| --- | --- | --- |
| `PATCH /api/v1/me/progression` | `{ windowDays?: 7-365, groupBy?: "Day"\|"Week"\|"Month" }` | the progression under the saved preference, as `/api/v1/me/progression` |
| `PATCH /api/v1/me/activities/{id}` | `{ durationMinutes: 0-1440 }` | the activity, as `/api/v1/me/activities/{id}`; 404 for someone else's |
| `PUT /api/v1/me/activities/{id}/effort` | `{ effort: 1-10 \| null }` | the activity; `null` clears the rating; 400 outside 1-10 or without the field; 404 for someone else's |
| `PUT /api/v1/me/activities/{id}/rating` | `{ rating: 1-5 \| null }` | the activity; `null` clears the rating; 400 outside 1-5 or without the field; 404 for someone else's |
| `PUT /api/v1/me/sessions/{id}/project` | `{ boulderId: guid \| null }` | the session; `null` clears it; 409 `{ message }` when the session has ended, or the boulder is not on its wall, archived or not readable; 404 for someone else's session |
| `POST /api/v1/me/sessions/{id}/keep` | none | the session; inactivity counts from now; 409 `{ message }` when it has ended; 404 for someone else's |
| `POST /api/v1/me/sessions/{id}/finish` | none | `{ session, autoClosed, activity }`: ends that session; safe to repeat; `activity` (as `/activities/{id}`) is null when it did not enter the history; 404 for someone else's or an unknown id; a server without the route answers 404 too, so fall back to `POST /sessions/end` |
| `GET /api/v1/me/effort-statistics` | none | `{ windowDays, groupBy, averageEffort, load, rated, activities, healthRatingsLeftOut, periods: [{ start, end, label, averageEffort, load, rated, activities }] }` under the saved window and grouping. `load` is effort times minutes, summed. Unrated activities are left out of both numbers, which are null when nothing is rated; show "`rated` of `activities` rated" with them. `healthRatingsLeftOut` ratings from Apple Health wait for the yes below. A server without it answers 404 |
| `PUT /api/v1/me/health/ratings-count` | `{ enabled }` (required) | as `GET /me/health`: ratings from Apple Health count in the effort statistics, or not. Only after the climber said yes to exactly that; 409 `notEnabled` for a yes without the opt-in |
| `GET /api/v1/me/health` | none | `{ enabled, since, ratingsCountSince }`; a server without Apple Health support answers 404 |
| `PUT /api/v1/me/health` | `{ enabled }` (required) | `{ enabled, since, ratingsCountSince }`; opting out deletes the stored workout times and `Health` ratings, and takes `ratingsCountSince` back |
| `GET /api/v1/me/activities/sync?since=` | none | `{ activities: [{ id, revision, startedAt, lastEventAt, start, end, timeSource, durationMinutes, durationIsManual, gymImport, boulderCount, hangboardCount, pullupCount, effort, effortSource, attemptCount, sessionEnds }], complete }`, newest first, at most 1000. `attemptCount`: every logged try and lap, and one for each climb logged by grade or imported. `sessionEnds`: one entry for each session in the activity, by its start, `App` (ended or added in the app), `Web` (website or wall tablet) or `Unknown` (older sessions, API keys); starting a session ends the open one on the side that starts. Empty without a session. A server without these fields sends neither |
| `PUT /api/v1/me/activities/{id}/time` | `{ revision, start, end, effort? }`; times need `Z` or an offset | 204, also for a repeat of what is stored; 409 `{ message, reason: "notEnabled"\|"typed"\|"stale"\|"overlap" }`; 400 unless 1 minute to 24 hours, not in the future and within 24 hours of the logged items; 404 for someone else's. `effort` never replaces a rating given in Blocwerk, nor one cleared there. The `reason` codes are stable; the messages may change |
| `DELETE /api/v1/me/activities/{id}/time` | none | 204: removes the workout times and a `Health` rating; 404 for someone else's |
| `GET /api/v1/me/days/{yyyy-MM-dd}` | none | `{ date, boulders, hangboard, pullups, sessionDurationMinutes }` for any day, also outside the window |
| `PUT /api/v1/me/avatar` | the image bytes, `Content-Type: image/jpeg`, `image/png` or `image/webp`, at most 30 MB | the profile, as `GET /api/v1/me/profile`; stored scaled to 512 px as WebP, like the web |
| `DELETE /api/v1/me/avatar` | none | the profile without an avatar |

The place of an activity is `wallName`. For climbs in a gym's section it is the gym and the section ("Blockhaus, Cave") while the reader may read them, and `another wall` for a place they may not see.

`/api/v1/me/activities/{id}` also carries `sessions`: `[{ id, addedAfterwards, startedAt, endedAt }]`, the activity's sessions oldest first, live or added afterwards as past ones (`endedAt` null while open), and `offersTickClimbs`: true when the activity has nothing but a length (`durationMinutes` > 0, no boulders, climbs by grade, hangboard or pull-ups), the activities the website offers "Tick climbs" on. A list row answers the same with `durationMinutes > 0` and `boulderCount`, `hangboardCount` and `pullupCount` all 0. A server without them sends neither.

Activities (`/api/v1/me/activities` and `/activities/{id}`) carry `effort` (1-10 or null) and `effortSource` (`User`, `Health`, or null whenever `effort` is); the detail also `timeSource` (`Events`, `LiveSession` or `Health`). A server without these has no effort route (404).

**Sessions and the history.** A session the climber ends after 10 minutes or more is linked to the activity whose logged items it overlaps, or becomes an activity of its own. An activity's length is the typed one, else the ended session's start and end, else the span of its logged items; an item logged after the session ended can join the activity but adds nothing to a length taken from the session. A session is quiet once nothing was logged on its wall for more than 4 hours (since its start or the last item). A quiet session is forgotten: ending it, starting the next one, or any read that finds it quiet (the same UTC day too) closes it at its last logged item on that wall, or at its start, and changes no activity. A session still being logged to stays live across UTC midnight. The first climb logged on a day of the climber's own time zone (UTC while it is not known) starts a session, and so does a climb after that day's session was forgotten, but not within 4 hours after one ended on purpose (later that day the next climb starts a new one; one ended after less than 10 minutes with its climbs all deleted holds nothing back). Losing the wall closes a session the same way, quiet or not.

Session answers (`GET /sessions/active`, the start and `finish`) carry `project` (`{ boulderId, wallId, name, grade, lapGrades }` or null; `lapGrades` as in the boulders document, null when it is no circuit; `project` is null too once the boulder is archived or deleted) and `closesAt` (when inactivity would close the live session: 4 hours after the last sign of climbing; null once ended). `keep` moves the 4 hours. Activities carry `sessionRating` (1-5 or null), always sent.

The first attempt, send or flash of the climber's day starts a session on that wall (`GET /sessions/active` then returns it), unless one is live, or one was ended on purpose within the last 4 hours, also across midnight (later the same day the next climb starts a new session; a forgotten one does not count, nor one added afterwards, nor one ended after less than 10 minutes whose climbs were all deleted, such as a trial tick), the climb is more than 15 minutes old, or it was logged on a kiosk. The wall's members are not notified of it.

Added to existing routes (any personal key, as before): `wallName` on `/api/v1/me/sessions` answers, `gymName` (the TopLogger gym) on `/api/v1/me/activities` and `/activities/{id}`, and an optional `clientRequestId` on `POST /api/v1/me/training/hangboard`, `/training/pullups` and `/sessions`. The same key from the same user returns the row already saved; a replayed session start ends nothing; another user's key is their own new row; the empty id is a 400. Ending a session is idempotent already and takes no key.

**A session saved set by set.** `PUT /api/v1/me/training/hangboard/by-key/{key}` and `/training/pullups/by-key/{key}` take the session as it stands: the fields of the `POST` (without `notes`, and the key in the address), `revision`, and the optional times of its first and last set, `startedAt` and `lastSetAt` (at most 24 hours apart; omitted means now, and so does a time still to come). Send it after every set and after a change of edge or weight. The first creates the session, later ones write over it. `revision` counts up with every change, from 1; a state whose number is not higher than the saved one's changes nothing and answers the session as saved, so sending twice or out of order does no harm. The key alone says which session it is, also after midnight. It is the `clientRequestId` of the `POST`: a session posted whole under it can be gone on with here. `DELETE` on the same address throws the session away (204, also when there was none); a `PUT` that arrives within 30 days after it is a 410 and brings nothing back. The same holds after the session, or the activity it is in, was deleted by its id, on the website or by another client. Another user's key is a new session of one's own, and their session stays as it is. A server without these routes answers 404: post the whole session at the end.

`durationSeconds` (hangboard) and `repetitions` (pull-ups) are totals over all sets, when sent and when read: 5 sets of 7 seconds are `durationSeconds` 35 with `sets` 5. `trainingScore` counts the total and does not multiply it by the sets.

`DELETE /api/v1/me/training/hangboard/{id}` and `/training/pullups/{id}` also remove the activity the session was in when nothing else is in it and it was never timed or rated; reading that activity then answers 404.

### Removing and leaving

Removal and leaving end a membership the same way, following what account deletion does for a person who leaves every wall, narrowed to this wall:
- **Gone:** the membership (and with it the kiosk PIN and consent), the person's favourites and projects on this wall's boulders, their home-wall choice if it was this wall, and the visitor links they made for this wall (a visit already under way ends too). An open session on this wall is ended.
- **Beta videos** the person uploaded to this wall: deleted on a removal, as account deletion deletes them (they show the person, who can no longer reach the wall to take them down); on leaving, deleted unless `deleteBetaVideos=false`.
- **Moved:** wall keys (tablet, sensor) the person minted for this wall go to the owner under a neutral name.
- **Kept:** what other members see stays, with the person's name on it: boulders, setter credits, comments, ratings, attempts and ticks and the wall's history. Their training history is not wall data and is untouched.
- **Invite:** the invite token is replaced, so an old invite link no longer joins. The public share link (`/walls/{w}/shared/{token}`, a separate token) keeps working.
- **Activity:** the wall's log gets "removed X" or "X left".
- **Feed:** `member.changed` goes to the wall; `access.revoked` and `walls.changed` go to the person's own devices; `video.deleted` per deleted clip.

### Guests

A `Guest` is a read-only member, set and lifted by a wall admin. They read what a member reads. Every write to the wall is refused with 403 `{ message }`, their own ticks, ratings, favourites, projects, comments, sessions, beta clips and visitor links included; they also get no invite link. An offline queue gets `permanent: true`, so it drops the entry. A guest may still leave, open the 3D view, end a session that was open and keep their own training log.

Making someone a guest also takes them off the wall's kiosk tablet (consent and PIN), ends their open session on the wall and replaces the invite link, since whoever opens one joins as a full member. Lifting the role restores none of this. Leaving is no way out: a guest who leaves (or is removed) and joins again with an invite comes back as a guest, until an admin changes the role. The wall's activity gets the usual role-change entry.

## Gallery and beta videos

The app adds and removes media through the web's own upload code, as the key's owner. **Device key only**, `no-store`, and every write counts in the per-key write bucket above.

| Route | Who | What |
| --- | --- | --- |
| `POST /api/v1/walls/{w}/gallery?clientRequestId=` | wall admins (owner or Admin) | one photo, multipart with a `file` part or the raw image body, as the wall camera sends it |
| `DELETE /api/v1/walls/{w}/gallery/{imageId}` | wall admins | an uploaded photo of that wall (the wall photo and retired photos are not deletable) |
| `GET /api/v1/walls/{w}/boulders/{b}/beta-videos` | members | the boulder page's beta carousel, newest first, without somebody else's clip whose file could not be freed of what the camera wrote into it (its uploader still gets it; `thumbnailSha` is null then, use `thumbnailUrl`): `[{ id, uploadedByUserId, uploaderName, createdAt, contentType, sizeBytes, encodingStatus, thumbnailSha, videoUrl, hlsUrl, thumbnailUrl, mine }]` |
| `POST /api/v1/walls/{w}/boulders/{b}/beta-videos?clientRequestId=` | members | one clip, multipart with a `file` part (a video type) and an optional `thumbnail` part, as the boulder page sends it |
| `DELETE /api/v1/walls/{w}/boulders/{b}/beta-videos/{videoId}` | the uploader, or a wall admin | their own clip, or any clip on a wall they administer |
| `GET /api/v1/beta-videos/{id}`, `/thumbnail`, `/hls/{*path}` | members | the web's own playback handlers for `/api/beta-videos/{id}…`: the file with range requests, the poster frame, the HLS ladder |

- **The same pipeline.** A gallery photo goes through the camera's pipeline (`WallImageIntake`, shared with `/api/walls/{w}/images`):
  - at most 20 MB, JPEG, PNG or WebP only (415 otherwise);
  - the bytes must be the declared format: a HEIC or TIFF sent as `image/jpeg` is a 415 (`GalleryImageCheck`);
  - the header must name at most the app's pixel limit (400 otherwise), read without decoding, because the resized copies decode it whole;
  - location and every other piece of metadata are stripped before the file is stored (`StoredPhotoSanitizer`).
- **Beta clips** go through the browser's streamed upload (`BetaVideoUploadEndpoint.UploadAsync`, with its body read by `BetaVideoMultipart`):
  - exactly one `file` part of a `video/*` type (a second one is a 400);
  - a `thumbnail` part of at most 512 KB and a `fileName` of at most 1 KB, refused beyond that without reading further;
  - then the background normalizer and HLS ladder, as for a clip from the web.
  No exit leaves a temp file behind, and a scheduled sweep (`UploadHousekeepingWorker`, hourly) deletes upload temp files older than 12 hours.
- **Quota.** Each user may upload at most 10 GB of beta clips within 30 days, counted over all walls and the web too (`BetaVideo:QuotaBytes`, `BetaVideo:QuotaWindowDays`; 0 turns it off). It is checked before the body is read (with the declared length) and again with the real size. Over it, the answer is 409 with a message saying how much was used. On the app's route that 409 is `permanent: true`, because only time or a deleted clip frees space.
- **Who.** The web lets nobody but a wall key add gallery photos, and lets wall admins delete them. The app takes the admin rule for both (`IWallImageService.EnsureCanUploadAsync`, the same `WallAdminGuard` as the delete). Beta clips keep the web's rule: members upload, the uploader deletes. A wall the owner is not a member of, an unknown boulder and a boulder of another wall answer the same 404; a member who is not an admin gets 403 on the gallery.
- **Gallery per boulder.** The web has no photo gallery per boulder (a boulder's media are its beta clips), so there is none here either. The app reads the wall gallery through the `gallery` document; a new or deleted photo reaches it through the feed (`gallery.changed`, `gallery.deleted`), a clip through `video.added`, `video.status` and `video.deleted`.
- **Size and resumption.** Neither web upload is chunked or resumable: each is one streamed request. So the app's are too, with a cap: 20 MB a photo (the web's) and 1 GiB a clip (the web allows up to its configured 4 GB, which is not sane for one request over a phone connection). A clip needs a `Content-Length`, so it is refused before a byte is read: 411 without one, 413 over the cap.
- **Replay.** `clientRequestId` goes in the query string, so a retry is recognised before its body is read. The first request takes the id in a receipt (`DeviceWriteReceipts`, unique on user and id) before it writes. Then:
  - A retry after the write returns the stored photo or clip, with no second row.
  - A retry while the write is still running gets 409 `permanent: false`.
  - A write that failed frees the id again.
  - Every app upload runs under a 30-minute deadline. A receipt left unfinished for 35 minutes, past that deadline, belongs to a request that died, so the next retry takes it over.
  - Receipts are deleted after 30 days by the same hourly sweep.
  - The same id on another wall, boulder or kind of write is a permanent 400.
- **Playback.** `hlsUrl` is null until the clip has a ladder; play `videoUrl` then. Pending and Processing clips answer 404 until they are normalized, as on the web. The HLS playlists use relative URIs, so a player that sends the key on every request of the asset (AVURLAsset with HTTP header fields) follows them under `/api/v1/beta-videos/{id}/hls/`. Playback counts in the key's sync bucket.

## Setting boulders

The setter flow, through the web's own service calls (`IBoulderService.CreateBoulderAsync`, `ReviseBoulderAsync`). **Device key only**, `no-store`, per-key write limit. `clientRequestId` is **required** on both routes (400 without). Answers are `{ applied, clientRequestId, result: { boulderId, wallId, name, grade, isDraft, holdCount, notice } }` or `{ message, permanent }`.

A grade in between (`6B+/6C`) on a wall that does not take them is never refused here, because the app may send from its queue: the boulder is saved with the easier neighbour, and `notice` is the sentence to show the setter (null otherwise; a replay answers it again). A boulder that already has such a grade keeps it.

### Create: `POST /api/v1/walls/{w}/boulders`

Members only. The body is the offline client's create:

```json
{ "clientRequestId": "<guid>", "name": "Crimp line", "grade": "6B+",
  "holds": [ { "holdId": "<guid>", "type": "Start", "usage": "HandAndFoot" } ],
  "isDraft": false, "kickboardFootholdsOn": true, "handsFollowFeet": true, "footColorOnly": null,
  "noMatch": false, "customRule": null, "styles": 0, "setters": [], "variantOfBoulderId": null, "id": null }
```

- With `variantOfBoulderId` it makes a variant. An origin that is gone, a draft, or on a wall you are not a member of gives the same answer: the boulder is created without the link. An origin on another wall you can see is a 400.
- `lapGrades` makes the boulder a circuit: `[ "6A", "6B" ]` are the grades of two and three laps, `grade` is the one of one lap and must be set. Clearing `grade` removes the lap grades too, also when they are not sent. At most 19 grades, of either scale; anything else is a permanent refusal with a message for the setter.
- `id` is optional and client-minted, as in the offline queue. Your own boulder's id on another wall is a permanent 409 (`This boulder id is already used on another wall.`), not a replay.

### Revise: `PUT /api/v1/walls/{w}/boulders/{b}`

The creator, a setter of the boulder, or a wall admin. The body has its own shape, and **every field is optional: a field left out (or null) keeps the boulder's current value**.

```json
{ "clientRequestId": "<guid>",
  "name": "Crimp line", "grade": "6C", "kickboardFootholdsOn": true, "handsFollowFeet": true,
  "footColorOnly": "red", "noMatch": false, "customRule": "No dyno", "styles": 1,
  "holdTypes": [ "Crimp" ], "holds": [ { "holdId": "<guid>", "type": "Normal", "usage": "HandAndFoot" } ],
  "setters": [ "<user id>" ] }
```

- **Unchanged vs cleared:**

  | Field | Absent or `null` | Clears it |
  | --- | --- | --- |
  | `setters` | unchanged | `[]` |
  | `customRule` | unchanged | `""` |
  | `grade`, `footColorOnly` | unchanged | `""` |
  | `holdTypes` | unchanged | `[]` |
  | `lapGrades` | unchanged | `[]` (no circuit any more; logged laps stay and count at `grade`) |
  | `styles` | unchanged | `0` (but see below) |
  | `name`, `kickboardFootholdsOn`, `handsFollowFeet`, `noMatch` | unchanged | (a value only) |
- **Newer styles are kept.** `knownStyles` is every style flag your client can show and switch off. A stored style outside it survives the save, so a client that does not know a newer style cannot drop it. Left out, it means the first nine styles (flags 1 to 256). A client that offers Fingery (512) sends `"knownStyles": 1023`. Style names a client does not know (in the boulders document) can be ignored.
- **A wall's own styles.** Wall admins can add styles on the web (wall settings, Boulder styles). The boulders document then lists them in `wallStyles` (`{ name, flag, hidden }`, flags from 65536) and names them in each boulder's `styles`. Create and revise accept those flags on that wall (an unknown one is a 400). A hidden one cannot be newly added (400); a boulder that already has it keeps it, and a variant takes it over.
- **A wall's own hold types.** Wall admins can also add hold types (wall settings, Hold types). The boulders document lists them in `wallHoldTypes` (`{ name, flag, hidden }`, flags from 65536) and names them in each boulder's `holdTypes`, after the built-in ones. **Send a wall's own type as `custom-<bit>`** (`custom-16` for flag 65536, the bit is log2 of the flag): it still names the type after an admin renames it, and a renamed or reused name never points at the wrong type. Revise also reads the name, any case, but a queued revise may replay after a rename. A value the wall does not know is ignored, and the rest of the revise applies; while a request has one, no stored type of the wall's own is cleared. A hidden one cannot be newly added (400). A wall's own type is never inferred from the holds, so `holdType` (the single grip for 0.7.0) never names one.
- **Hold types you do not know are kept.** `knownHoldTypes` is every hold-type flag your client can show and switch off; a stored type outside it survives the save, and so does every type you name. Left out, it means the seven built-in types (flags 1 to 64), so a client that ignores `wallHoldTypes` cannot drop them. A client that offers them sends `127` plus their flags. Names it does not know (in the boulders document) can be ignored.
- **Holds:** `holds` replaces the holds and is never empty. Left out, a published boulder keeps its holds and its review state, and a draft keeps its own. A historic boulder (from an earlier wall generation) must be sent with holds; without them it is a 400, as on the web.

### Revise pre-selection

`GET /api/v1/walls/{w}/boulders/{b}/revise-prefill` returns `{ holds: [{ holdId, type, usage, guessed }], unmappedCount, splitCount, startPanelId }`: the holds the web revise page pre-selects on today's wall. It calls `IBoulderService.GetRevisePrefillAsync` with the same live holds and live panels as the page. Sync bucket, `no-store`.

- **Who.** The same right as revising: the creator, a setter or a wall admin. Other members get 403, and anyone else a bare 404.
- **`guessed`.** It marks a pick that is only a position guess, or whose lineage says the hold changed; the web asks the setter to confirm those.
- **`unmappedCount`.** The boulder's holds that map to no hold on today's wall.
- **`splitCount`.** Picks whose hold was later split; only one part is ticked.
- **`startPanelId`.** The panel to open on.
- **Fallback.** If the lineage read fails, it answers as the web does: the holds still on the wall unchanged, none guessed, counts 0.
- **Setters to pre-tick** are `setterIds` on `GET /api/v1/walls/{w}/boulder-meta`.

### Rules for both

- **The web's rules.** The service decides as for the browser:
  - any member may set;
  - only the creator, a setter or a wall admin may revise (403);
  - a hold the last update did not find again must be confirmed first (400);
  - a variant stays on its parent's wall (400).
- **Holds on the wall.** A hold that is not on the boulder's wall, or does not exist, is a 400 (`One of the holds is not on this wall.`). This is checked in the service, so it covers the web and the offline queue too.
- **Body checks.** Every check below is a permanent 400, made before the service runs, so a bad body is never a retryable 500:
  - a name, at most 256 characters;
  - a grade from the pickers (Font or V);
  - known style bits and hold-type names (at most one of each type);
  - a custom rule of at most 200 characters;
  - a foot colour of at most 32 characters;
  - 1 to 200 holds, each listed once;
  - at most 20 setters, each listed once;
  - a `wallId` in a create body must match the route.
- **Errors.** A wall the owner is not a member of, an unknown boulder and a boulder of another wall answer 404.
- **Replay.** A retry of a create returns the boulder it made. A retry of a revise returns the boulder as it is now, and never applies an old snapshot over a newer revision.
- **Feed.** The save writes the `boulder.changed` rows (and `activity.added` for a published boulder) that other devices and the web update from.

## Wall Training

The web's Wall Training pages (`/wall-training`, [wall-training.md](wall-training.md)) for the owner's own projects, through the same services (`ITrainingAccessService`, `ITrainingProjectService`, `ITrainingBundleService`) and so under the same rules: the owner only, uploads and changes only while an administrator has switched the account on, looking at, withdrawing and deleting always. **Device key only**, `no-store`; reads take the key's sync limit, writes its write limit. Another user's project, or one that is gone, is a bare 404.

| Route | Body | Answer |
| --- | --- | --- |
| `GET /api/v1/me/wall-training` | none | `{ visible, enabled, usage: { projects, maxProjects, bytes, maxBytes } \| null, projects: [{ id, title, state, detection, createdAt, storedBytes, stage, note, reason }], notice }`; not visible: `usage` null, no projects. `notice` is `{ version, title, sections: [{ heading, text }] }` until the user read it, then null: show it before the first upload |
| `POST …/notice` | `{ version }`, the notice's | 204. Until then uploads and changes are 403 `{ message }`. 400 `{ message }` for another version than the current one: read the overview again and show the new text |
| `POST …/projects` | `multipart/form-data`, the file in `photo` (as the web's form) | `{ id }`. 400 `{ message }`: type, size, pixels, a duplicate, the quota, or no room for new photos on the server. 403 `{ message }` while switched off. Detection starts in the background |
| `GET …/projects/{id}` | none | `{ id, title, state, detection, imageWidth, imageHeight, createdAt, blurry, similar: [{ id, title }], rights, rightsMissing, statement, openLicences, statementVersion }` |
| `PATCH …/projects/{id}` | `{ title }` | the project; 409 `{ message }` once it can no longer be changed |
| `PUT …/projects/{id}/rights` | `{ source, detail, licenceName, licenceText, authorCredit, accepted, statementVersion }` | the project, with `rightsMissing` (null when the statement is complete). `statementVersion` (from contract 1.12.0) is the project's own, of the `statement` the person was shown. Without it the photo counts as given under the first text, for finding holds alone. When `rights.statementVersion` is lower than the project's, show the statement and ask again |
| `DELETE …/projects/{id}` | none | 204; the photo and everything labelled on it go at once |
| `GET …/projects/{id}/preview` | none | the preview JPEG (people already grey), what the editors draw on |
| `GET …/projects/{id}/recognition?attempt=&since=` | none | From contract 1.19.0. What the detection has found so far, see *Watching a recognition*. 204 when none runs |
| `GET …/projects/{id}/versions` | none | `[{ id, version, confirmedAt, approved, rejected, withdrawn, reason }]` |
| `POST …/projects/{id}/edit-again` | none | the project, a new draft; 409 when there is nothing confirmed to edit |
| `POST …/projects/{id}/withdraw` | none | the project, withdrawn for good |
| `GET …/projects/{id}/draft` | none | `{ stamp, detection, detectionError, editable, canRetry, unchecked: [holdId], wholeImageChecked, holds: [{ id, x, y, radius, shape, color, category, material, handType, onKickboard, name, detected, volumeHint, saidRight, pull, squeeze }], areas: [{ id, kind, reason, points: [{ x, y }], needsCheck }] }` |
| `PUT …/projects/{id}/draft` | `{ stamp, added, updated, deleted }` | `{ stamp }`; 409 `{ message }` when saved meanwhile from another page (read the draft again); 400 `{ message }` for a shape that cannot be saved, a colour key over 32 characters, an unknown category, material or grip, or an added hold with the id of a stored one. A changed hold keeps what the app does not carry (holes, stacking); a changed outline drops the spline points it was drawn from |
| `PUT …/projects/{id}/areas` | `{ stamp, areas, wholeImageChecked }` | `{ stamp }`; replaces the areas; 409 when saved meanwhile |
| `PUT …/projects/{id}/holds/{holdId}/right` | `{ stamp, right }` | `{ stamp, unchecked: [holdId] }`; `right: true` says the hold needs no change, so it counts as checked, `false` takes that back. What the draft says already is answered without a save. `unchecked` is null when the labels were saved again in the same moment: read the draft. 409 when saved meanwhile, 400 `{ message }` for a hold that is gone |
| `POST …/projects/{id}/detect-again` | none | 204; 409 `{ message }` when it cannot start again (three tries in all) |
| `GET …/projects/{id}/confirm-check` | none; `?wholeImageChecked=` answers as if that were saved | `{ blocks, warnings, holds, checkedHolds, rejected, canConfirm, noRoom }`. `noRoom` is the one of the `blocks` no answer settles (the version does not fit into the person's quota), else null |
| `POST …/projects/{id}/confirm` | `{ stamp }` | `{ version }`; 400 `{ message }` with the first block, or when the version does not fit into the person's quota |

`state` is `Draft`, `Confirmed` or `Withdrawn`; `detection` `Pending`, `Running`, `Done` or `Failed`; `source` `NotStated`, `OwnPhoto`, `Permission`, `OpenLicence` or `Other`. `unchecked` lists the holds the detector was unsure of first.

From contract 1.7.0: `PUT …/holds/{holdId}/right`, `saidRight`, `stage`, `note`, `reason` (project and version), `noRoom` and `?wholeImageChecked=`. An older server leaves the fields out, ignores the query and has no such route.

- `stage` is what became of the photo: `NotFinished`, `Waiting` (for an administrator), `Approved`, `Used` (handed over in a download), `NotUsed` or `TakenBack`.
- `note` is what the stage leaves out, or null: `ChangesNotSent` (opened again), `NewerWaits`, `NewerNotTaken` (the approved version stays), `LeftOutNow` (no version is approved any more) or `LeftOutNowNewerWaits`.
- `reason` is why an administrator did not use the version (for a project, its newest), or null: `Blurred`, `OutlinesDoNotFit`, `PersonVisible`, `RightsUnclear` or `NoClimbingWall`.
- `pull` and `squeeze` (from contract 1.12.0) are the hold's pull direction and a pinch's axis, `{ dx, dy }` from the centre as on a wall's hold, or null while nobody said one. In a save, left out keeps what is stored and null clears it; one without a direction is a 400. They are no word on the outline: drawing one leaves `saidRight`, `unchecked`, the checked areas and `wholeImageChecked` as they are.
- `saidRight` is true when a person vouches for the hold: somebody said it is right, or, on a photo made from a wall, placed or edited it. `right: false` takes that back whichever it was, and the hold may be in `unchecked` again. So ask "Is this right?" only about the holds in `unchecked`.
- The app words them. A value it does not know may come later: then show the stage from `state`, and no note or reason.

### A wall's own photos

From contract 1.8.0, on the services of the website's card and offer (`ITrainingWallConsentService`, `ITrainingWallPhotoService`): what they do is in [wall-training.md](wall-training.md#photos-of-a-wall). The **wall's owner only**. Everybody else gets a bare 404, admins of the wall included; so does the owner of a gym section or the demo wall.

| Route | Body | Answer |
| --- | --- | --- |
| `GET /api/v1/walls/{w}/training` | none | `{ on, since, textChanged, canSwitchOn, photos, text: { version, paragraphs }, notice, facts }`. `photos` is how many training photos switching off takes back. `textChanged`: on, but photos are made again only once the owner agreed to this text. `notice` as in the overview: to be read (`POST /api/v1/me/wall-training/notice`) before the text. Also 404 while the switch is off and Wall Training is off for the account |
| `PUT /api/v1/walls/{w}/training` | `{ textVersion }`, of the text the owner was shown | the switch, on. Makes no photo; sending it again changes nothing. 409 `{ message }` for another version: read the switch again and show the new text. 403 `{ message }` while Wall Training is off for the account or its notice unread |
| `DELETE /api/v1/walls/{w}/training` | none | `{ photosTakenBack }`. Also while Wall Training is off for the account |
| `GET /api/v1/walls/{w}/training/offer` | none | `{ generation, panels: [{ panelId, col, row, holds, toCheck, projectId }] }`. `generation` is null when nothing is offered: switched off, a text to be read first, a look-over still waiting, or no panel photos. A panel with a `projectId` has its training photo already: offer nothing when all have one |
| `POST /api/v1/walls/{w}/training/photos` | `{ generation }`, the offer's | `{ made: [projectId], alreadyThere: [projectId], refused: [{ panelId, message }] }`. After a lost answer send it again: nothing is made twice. 409 `{ message }` when the wall was updated since (read the offer again), its look-over waits, the switch is off, or another upload of the person still runs |

The text and the notice always come from the server: the agreement is stored with their version.

**Watching a recognition** (from contract 1.19.0). The hold search of a new wall's first photo and the detection of a training photo can be watched: `{ attempt, version, stage, holdCount, volumeCount, tracedCount, directionCount, directedCount, directionsPending, holds: [{ id, x, y, width, height, volume, traced, shape, shapeHoles, color, proposedPull }] }`.

- Ask about once a second. Send the last answer's `attempt` and `version` back as `attempt` and `since`; `holds` then has only what changed, each complete, by its `id`. Without them, or when another attempt runs, every hold comes: forget the old ones.
- `stage`: `Detecting` (nothing to show yet), `Outlining` (all boxes came at once, outlines arrive in parts, large and central holds first), `Saving`, `Done` (read the wall or the draft now), `Failed` (no holds; the standing or the draft says what to do). Treat any other word as still working.
- `x`, `y`, `width` and `height` are the box, in shares of the photo. `shape` is offsets from the centre as elsewhere, `null` until traced; `traced` without a `shape` means that none was found. `color` is a palette key or `null`.
- `holdCount` leaves the volumes out. `tracedCount` counts both.
- From contract 1.20.0, on a new wall's first photo: after `Saving` the stage may be `Directing`. The holds are stored then, and pull directions arrive a few holds at a time as `proposedPull` (as on a stored hold), `directedCount` of `directionCount`. Without the model on the server `Done` follows `Saving` and `directionCount` stays 0; footholds and volumes are never asked about. When none came for 30 seconds it is `Done` even if some are missing (before 1.30.1: 30 seconds after the first was asked for): say so when `directedCount` is below `directionCount`. From contract 1.21.0 `directionsPending` tells what to say then: `true`, the server is still working on them, so do not call them missing but read the stored holds again a little later; `false`, they stay missing. It is `true` at `Directing` too, is not updated after `Done`, and promises nothing: the server gives up after two minutes without a new one, and does not ask again. An older server leaves it out. Who may not edit the holds never sees `Directing`, gets 0 for both counts, `false` and no `proposedPull`.
- It is a view, not data: ids are no hold ids, and stored outlines can differ a little, because overlaps are cleaned up at the end. 204 also after a restart of the server; the search goes on, so fall back to the sentence. Closing the screen stops nothing.

From contract 1.18.0 the switch also has `facts`: `{ used: { heading, items }, notUsed: { heading, items }, note }`, what the website shows beside it (`TrainingWallFacts`). Show it with the switch, on or off. It is always there; an older server leaves it out.

`GET /api/v1/walls/{w}/panels/{p}/crop` also has `takesTrainingPhotoBack` from 1.8.0: say before a crop is saved that it takes back the training photo made from this picture. Undoing a crop takes nothing back.

A browser signed in with an API key and every key that is not a device key still get nothing.

## Wall settings, photo and roles

The native wall settings pages call the web settings card's own service calls. **Device key only**, `no-store`; reads count in the key's sync bucket, writes in its write bucket. A refusal is `{ message }`: 400 for a bad body, 403 for a member without the role, 409 for a state that does not allow it. A wall the caller is not a member of is a bare 404, the same as an unknown wall.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/walls/{w}/settings` | members | none | `{ name, description, angle, underMaintenance, myRole: "Member"\|"Moderator"\|"Admin"\|"Guest", ownerId, photoSha, panelCount, allowAnonymousKiosk, allowKioskKeyboardShortcuts, showScanViewOnKiosk, underMaintenanceByMe, deploymentRunnerOptOut, inBetweenGrades, onlyOwnRunners, onlyOwnRunnersByGym, waitsForOwnRunner }` (`deploymentRunnerOptOut` is `null` unless the caller is an admin of the wall). From contract 1.26.0: `onlyOwnRunners` is the wall's own "only my own runners" switch, `onlyOwnRunnersByGym` its gym's, which the wall cannot turn off; `waitsForOwnRunner` is true while work on the wall's photos waits for one of its own runners to come online, so say that instead of a progress that does not move |
| `PATCH /api/v1/walls/{w}/settings` | admins (the owner included) | any of `{ name, description, angle, underMaintenance, allowAnonymousKiosk, allowKioskKeyboardShortcuts, showScanViewOnKiosk, deploymentRunnerOptOut, onlyOwnRunners }` | the settings, as `GET` |
| `GET /api/v1/walls/{w}/kiosk/me` | members, for themselves | none | `{ appears, hasPin }`: whether the wall's kiosk tablet lists the caller, and whether picking them takes a PIN. From contract 1.11.0, like the next two. 404 for anybody who is not on the member list, also with a role in the wall's gym. |
| `PUT /api/v1/walls/{w}/kiosk/me` | members, for themselves | `{ pin }` or `{ withoutPin: true }` | 204. The tablet lists the caller from now on, or their PIN changes. `pin` is 4 to 8 digits. A body with neither or both is a 400, so that a PIN never goes by mistake. Say before that anyone at the tablet can then pick them and act as them until the kiosk session ends, and that without a PIN an admin's or moderator's rights go along. |
| `DELETE /api/v1/walls/{w}/kiosk/me` | members, for themselves | none | 204. Off the tablet, and the PIN is forgotten. |
| `PUT /api/v1/walls/{w}/in-between-grades` | admins and moderators | `{ allowed }` | the settings, as `GET`. Whether boulders can have a grade between two neighbours ("6B+/6C"); the wall document's `inBetweenGrades` follows. Boulders keep the grades they have when it is switched off. A route of its own because `PATCH` is for admins only |
| `GET /api/v1/walls/{w}/start-again` | admins | none | `{ offer }`: `null` when it is not offered, else `{ scanId, panels, holds, angle, stopped }`. Offered only while the wall's first scan is all it has and nobody has set a boulder. `stopped` is a sentence why it is not possible now; `angle` is the wall's angle from before the scan, `null` when it stays as it is |
| `POST /api/v1/walls/{w}/start-again` | admins | `{ scanId }`, the offer's | 204. The wall loses its 3D model, photos and holds for good; the scan stays and can be used again. 409 with the reason when it is not possible (any more). Never send it again by itself after a lost answer: read the offer and ask again, because the same scan may have made the wall anew in between |
| `GET /api/v1/walls/{w}/boulder-styles`, `GET .../hold-types` | admins | none | `{ entries: [{ flag, name, hidden, own }], canAdd }`: the built-in ones, then the wall's own, hidden ones included. `flag` is the bit the boulders document uses. `canAdd` is how many more of its own the wall can have |
| `POST /api/v1/walls/{w}/boulder-styles`, `POST .../hold-types` | admins | `{ name }` | as `GET`. 400 for a name that is taken or not allowed and when the wall can have no more. A repeat after a lost answer is that 400, never a second one |
| `PUT /api/v1/walls/{w}/boulder-styles/{flag}`, `PUT .../hold-types/{flag}` | admins | any of `{ name, hidden }` | as `GET`; only what is sent changes, and a refused name changes nothing. 400 for a built-in one, 404 `{ message }` for a flag the wall does not have. Nothing is ever deleted |
| `GET /api/v1/walls/{w}/standing` | members | none | `{ photo, scan }`, the wall page's two lines; both `null` for a guest. `photo`: `null` or `{ text, busy, alert, canRetry }`. `scan`: `null` or `{ scanId, step, text, busy, alert, canStart, start, scanAgain, checkModel, openUpdate, reviewWaits }`. `text` is the page's sentence and `start` the button's word; the buttons are for admins and off on a kiosk. `scanAgain` (absent on an older server): another try cannot help, so `canStart` is false; offer another scan. With `reviewWaits` the update waits for the admin's review: show this line or the update's own notice, not both. A scan is started with `POST /api/walls/{w}/scans/{scanId}/process` |
| `GET /api/v1/walls/{w}/standing/recognition?attempt=&since=` | members | none | From contract 1.19.0. What the first photo's hold search has found so far, see *Watching a recognition*. 204 when none runs, and for a guest |
| `POST /api/v1/walls/{w}/standing/retry-photo` | admins, not from a kiosk | none | 204, the hold search of the first photo starts again. 409 when none is waiting |
| `GET /api/v1/walls/{w}/public` | members | none | `{ available, isPublic, switchedOn, leaderboardShown }`. `available` is true for the owner only (not other admins, never the demo wall); `isPublic` is false whenever `available` is. 404 while the server has public walls switched off (`BLOCWERK__PUBLICWALLS__ENABLED`), except for the owner of a wall still marked public: `switchedOn` is false then, and making it private is all that is left. |
| `PUT /api/v1/walls/{w}/public` | the owner only | `{ isPublic, visitorsSeeTheWall, photosLookedOver, settersAgreed }` | as `GET`. Going public needs the three checklist fields `true` (400 otherwise); `{ isPublic: false }` makes the wall private at once. 403 for anybody but the owner, 400 for the demo wall, 404 while public walls are switched off. |
| `PUT /api/v1/walls/{w}/public/leaderboard` | the owner only | `{ shown }` | as `GET .../public`. Whether visitors of the public wall see its leaderboard; off again once the wall is private. `shown: true` is a 400 for a wall that is not public, and a 404 while public walls are switched off; `shown: false` works in both cases. |
| `GET /api/v1/walls/{w}/access-requests` | any signed-in account | none | `{ phase, account: { name, email, emailConfirmed } }`, `no-store` (`account`: what the admins would see of the caller; `email` null without an address). `phase`: `canRequest`, `pending`, `notAccepted` (a decline in its 30-day cool-down and a block read the same), `alreadyMember` or `notTakingRequests`. 404 while public walls are switched off, for a wall that is not public now and for the demo. 20 calls a minute per address. |
| `POST /api/v1/walls/{w}/access-requests` | any signed-in account | `{ note?, showsAccount?, shownName? }` (280 and 40 characters at most; word filter). `showsAccount: true` says the client told the person that the admins see their name and e-mail address; `shownName` is then ignored. Without it, an account that shares nothing on public walls and sends no `shownName` is 400 | `{ phase }`. One open request per account and wall; 5 new a day per account (429); 50 open per wall (`notTakingRequests`). |
| `GET /api/v1/walls/{w}/access-requests/pending` | admins (the owner included) | none | `[{ id, name, nameIsTheirOwnChoice, email, emailConfirmed, accountAgeDays, note, createdAt }]`, `no-store`. `name` is the account's own name when the person was told or it shares its info on public walls; `email` only for a person who was told, else null; never a user id. 403 for a member who is no admin; 404 for the demo and while public walls are switched off. This and the three admin routes below also answer for a wall that is private again. |
| `POST /api/v1/walls/{w}/access-requests/{id}/decision` | admins | `{ action: "approve"\|"approveAsGuest"\|"decline"\|"declineAndBlock" }` | `{}`; 409 when the request was decided already. An approval makes the requester a member (or a guest) as an invite link does. A decline tells the requester only `notAccepted`. |
| `GET /api/v1/walls/{w}/access-requests/blocked` | admins | none | `[{ id, name, accountAgeDays, blockedAt }]`, last blocked first: who may not ask this wall again. `id` is the request, never the account. |
| `POST /api/v1/walls/{w}/access-requests/{id}/unblock` | admins | none | `{}`, also when it is not blocked any more. The account may ask again at once. |
| `PUT /api/v1/walls/{w}/photo?clientRequestId=&autoDetect=true` | admins | the raw photo: `image/jpeg`, `image/png` or `image/heic` | `{ photoSha }`, as soon as the photo is saved; the holds are searched for afterwards |
| `GET /api/v1/walls/{w}/earlier-photos` | admins | none | `[{ kind, id, position, replacedBy, until, sha, removedAt, removedBy, isTodays, endsUndoOf }]`, newest first, the removed ones included. `kind` is `panel` or `reset`; the list groups by `replacedBy`; the picture is the wall's asset of `sha`. `isTodays`: the same picture is on the wall today, so it cannot be removed. `endsUndoOf`: until when the last update can be undone, when removing this photo ends that |
| `DELETE /api/v1/walls/{w}/earlier-photos/{kind}/{id}` | admins | none | `{ scanOriginalStays }`. A photo that is removed already is no error; `scanOriginalStays` is `null` then, because only the removal itself knew. Every copy on the server goes for good and a grey picture takes its place; holds and boulders stay. 400 for today's photo and while an update or a capture is not finished, also when the photo is removed already: read the list again, `removedAt` says so. `scanOriginalStays` true: one of an iPhone scan's own photos may still show it |
| `PUT /api/v1/walls/{w}/members/{userId}/role` | admins | `{ role: "Member"\|"Moderator"\|"Admin"\|"Guest" }` | `{ userId, role }`; 403 for the owner's role and for taking your own admin role away. See [Guests](#guests) |
| `GET /api/v1/walls/{w}/update-undo` | admins | none | `{ offer, blocked }`, both `null` when there is nothing to undo. `blocked` is a sentence why the last update cannot be undone (now). `offer` is `{ recordId, version, appliedAt, until, panels, bouldersKept, bouldersEdited, holdsLeft, holdsBack, linksLost, model }`; the four lists are names, `model` is `unchanged`, `earlier` or `hidden` |
| `POST /api/v1/walls/{w}/update-undo` | admins | `{ recordId, version }`, the offer's | 204. 409 with the reason when the wall changed since or the undo is not possible any more: read the offer again and ask again |

- **PATCH.** It is a merge patch: a field that is absent (or `null`) stays as it is, and `description: ""` clears the description.
  - Each change runs through the web's own call: name, description and angle through `UpdateWallAsync`; update mode through `SetMaintenanceAsync`; the kiosk switches through `SetAnonymousKioskSettingAsync` and `SetKioskKeyboardShortcutsAsync`.
  - These values are refused with 400: an unknown field, a value of the wrong type, a blank name or one over 256 characters, a description over 1024, an angle outside 0–90.
  - Every value is absolute, so a retry is harmless and the route needs no `clientRequestId`.
  - The patch is applied in one save (`IWallService.UpdateSettingsAsync`), with the same admin and kiosk guards as the card's own calls. Only the fields that were sent are written, so a rename made meanwhile is never overwritten by a patch that only sets the angle.
- **Photo.** This is the web's upload for a wall that has **no photo and no panels yet** (`UploadFirstPhotoAsync`: it strips the metadata and makes the centre panel).
  - The photo is saved first and the holds are searched for afterwards, so the answer does not wait for them. `GET /api/v1/walls/{w}/standing` says how the search goes, and `POST /api/v1/walls/{w}/standing/retry-photo` starts it again.
  - A wall that already has a photo or panels answers 409; it is updated through the wall update.
  - The body goes through the gallery's checks:
    - at most 20 MB (413);
    - the bytes must be the declared type (415);
    - a HEIC is converted to an upright JPEG with no metadata, or refused (415) where the server has no converter;
    - the picture must stay under the pixel limit (400).
  - Every upload starts a new hold search, so it is not idempotent: `clientRequestId` is **required** (query string). A retry returns the stored photo's sha.
  - **Concurrency.** The route refuses a wall that already has a photo before it reads the body. The service (`UploadFirstPhotoAsync`) then checks again under a per-wall lock, so two concurrent uploads never both store a photo; the second gets 409.
  - **HEIC.** Before conversion, the sizes in the HEIC header (its `ispe` boxes) are checked against the pixel limit: over it, or unreadable, is a 400. At most two `heif-convert` runs happen at once in the whole server, and further uploads wait their turn.
  - **Damaged photos.** A JPEG or PNG the sanitizer finds damaged is a 400.
- **Update mode.** While `underMaintenance` is true, the web shows the wall only to the admin who turned it on (`underMaintenanceByMe: true`). Everyone else, other admins included, gets "This wall is currently being updated", as the 3D view does. The app hides the wall the same way when `underMaintenance && !underMaintenanceByMe`.
- **Role.** Admins set any member's role through `SetMemberRoleAsync`. The owner's role can never be changed (403, now refused in the service for the web too). An unknown member is a 404 `{ message: "Member not found" }`.

## 3D scan updates and deleting a wall

The former "3D scan updates" switch, the scan list and the danger zone call the web's own services. **Device key only**, `no-store`, and refusals are `{ message }`. A wall the caller is not a member of is a bare 404.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/walls/{w}/scan-mode` | admins | none | `{ mode: "Panels"\|"Scan", canSwitchToPanels, scans: [{ scanId, createdAt, receivedAt, stage, deviceModel, totalBytes, synthetic }], mayDeleteScans }` |
| `PUT /api/v1/walls/{w}/scan-mode` | admins | `{ mode: "Panels"\|"Scan" }` | as `GET` |
| `DELETE /api/v1/walls/{w}/scans/{scanId}` | administrators of the installation | none | 204 |
| `GET /api/v1/walls/{w}/scans/{scanId}/process` | the owner, admins, administrators of the installation | none | `{ scanId, photos: [{ file, col, row }], hasActiveModel, openUpdate, blocked, jobId, runner: { state, reason, message, lastSeenAt }, confirmBlocked }` |
| `GET /api/v1/walls/{w}/scans/{scanId}/proposed-model` | as `…/process` | none | `{ scanId, jobId, modelId, widthMm, heightMm, angleDeg, facets: [surface], unsure: [surface], edges: [{ facet, fromMm, toMm, kind, sure, neighbour }], warnings: [text], confirmBlocked, askedBecause: [name], checksModelId }` |
| `POST /api/v1/walls/{w}/scans/{scanId}/proposed-model/confirm` | the wall's own admins | optional `{ angleDeg, keepUnsure: [id], modelId }` | 202 (or 200) `{ scanId, jobId, status, stage, refreshId }` |
| `POST /api/v1/walls/{w}/scans/{scanId}/proposed-model/discard` | the wall's own admins | optional `{ modelId }` | 204 |
| `DELETE /api/v1/walls/{w}` | the wall's **owner** | `{ confirmName }` | 204 |

- **The former switch.** Every wall takes 3D scan packages now, so there is nothing to switch. `GET` always answers `mode: "Scan"` and `canSwitchToPanels: true`; `PUT` checks the caller as before, accepts `Panels` or `Scan`, changes nothing and answers the same. The routes stay for the released app (0.2). An unknown mode is still a 400. The scan list comes from `IWallScanService.ListAsync` (the ten most recent scans, newest first).
- **Removing a scan.** This calls `IWallScanService.DeleteAsync`, for administrators of the installation only (`mayDeleteScans`). A wall member who isn't one gets 403, and anyone else 404. A refusal that lands between the check and the delete (a demotion, a kiosk session) is also a 403. Only a received scan can be removed: an open upload is a 409, and an unknown scan is a 404 `{ message }`. The same delete under `/api/walls/{w}/scans/{id}` stays as it was; this route is its device-key alias.
- **Process this scan.** This calls `IWallScanProcessService.GetInfoAsync`, the web's "Process this scan" panel: the package's photos with the panel the manifest gives them (`col`/`row` null when not known yet), whether the wall has an active 3D model, whether another update is open, `blocked` (why processing cannot start now, or null), the scan's current `jobId` and `runner` (additive; null while the scan's own job is claimed or running: whether a scan computer can take the scan now: `state` is `Online` (no `message`), `Busy` (every able one has another job) or `None` with `reason` `NoRunner`, `Paused` or `NoCreateRunner` and a plain `message`; `WillWake` is reserved and not returned yet; a notice only, starting is never blocked). The start `POST` answers `{ jobId, runner }` the same way; `runner` is null when nothing was queued (a kept result is imported again) or the notice could not be read. Whoever the web shows the panel to may read it (`IWallScanProcessService.MayProcessAsync`): the owner, the wall's admins and administrators of the installation. A member without the role gets 403, anyone else 404, and a scan that is not a received scan of the wall a 404 `{ message }`. Note the difference to the POST: `POST …/process` answers an outsider 403, so the app must not read a 403 from the POST as "member"; only the GET's 403 means that. Starting it stays `POST /api/walls/{w}/scans/{scanId}/process`.
- **A wall's first model from a scan** ([scan-processing.md](scan-processing.md), "A wall's first model from a scan"). A scan in state 17 (Model proposed) has a proposed model. Its lengths are mm in a front view: `x` along the main wall from its left edge, `z` up from its bottom edge. A surface is `{ id, name, angleDeg, yawDeg, widthMm, heightMm, frontMm: [[x, z]], reason, areaM2 }`; `facets` are the kept surfaces (the main one first, then for example `Kickboard`), `unsure` the pieces the scan is not sure of (`reason`, `areaM2`; `name` repeats the reason). `edges` say what ends each kept surface's outline: `fold`, `plainSurface`, `depthJump`, or `coverageEnd` with `sure: false` ("the scan stops here"). `angleDeg` is what confirming without an angle keeps. A new wall's clear model is not proposed at all, the scan goes on by itself; `askedBecause` (additive) says why this one asks: `ReportIncomplete`, `UnsurePieces`, `ScanEnds`, `LeftOut`, `Warnings`, `Angle`, `ContentOnWall`, `OpenUpdate`, `AskedBefore`, `StartedAgain`, `NotWallAdmin`, `NotRecorded` (more may come; empty for an older proposal). Confirm takes only the angle (0 to 90) and the ids of the unsure pieces to keep; an angle out of range or an unknown id is a 400, nothing waiting a 409, and a wall that got another model meanwhile or has another update open a 409 with the reason. Only the wall's own admins confirm: `confirmBlocked` (here and in `GET …/process`, additive) is null for them and otherwise a sentence for the reader, an administrator of the installation; show it instead of the confirm button, and `…/process`'s before they start: on a wall that has a 3D model it says that an admin of the wall has to bring the result in. Their confirm and their discard are a 403 `{ message }` and change nothing. `modelId` (additive, in confirm and discard) is the `modelId` of the proposal the person looked at: when the scan has made another model since, the answer is a 409, "A new model was made from this scan meanwhile. Check that one."; read the proposal again and forget the answers, because the same piece ids may be other pieces. Send it only when the proposal says `checksModelId: true`: a server without it refuses the confirm (400) and ignores the id of a discard. After confirming, the scan imports as after any scan (`stage`, then the update review). Discard deletes the proposal; the scan is then failed with its result kept, and `POST /api/walls/{w}/scans/{scanId}/process` (Retry) proposes it again.
- **Deleting the wall.** This calls `IWallService.DeleteWallAsync`. The web shows the button to admins, but the service deletes only for the owner, so this route is for the owner only: another admin gets 403. `confirmName` must equal the wall's name, compared exactly (case included) after trimming surrounding spaces on both, as the web's confirmation field does; otherwise it is a 400 and nothing is deleted. The web now shows the danger card to the owner only; other admins leave the wall instead. Leaving a wall and removing a member are `POST /api/v1/walls/{w}/leave` and `DELETE /api/v1/walls/{w}/members/{userId}`, in their own PR.

### Uploading a 3D scan

The package format, limits and settings are in [scan-package.md](scan-package.md). A device key is a personal key, so
these routes take it when it may write. For the wall's owner, admins and moderators, and administrators of the installation.

| Route | Body | Answer |
| --- | --- | --- |
| `POST /api/walls/{w}/scans` | `manifest.json` (`application/json`, ≤ 64 MiB), stored as sent | `{ scanId, wallId, status, stage, missing[], totalFiles, totalBytes, receivedBytes }` |
| `PUT /api/walls/{w}/scans/{scanId}/files/{name}` | one file of `files` or `rawFiles` (photos with the scan included), raw; optional `X-Content-SHA256` | `{ scanId, name, bytes, status }`; 422 wrong bytes or hash |
| `PUT /api/walls/{w}/scans/{scanId}/files/{name}` with `Content-Range: bytes start-end/total` | one chunk (≤ 32 MiB) of a large file, starting at the server's `receivedBytes`; `X-Chunk-SHA256` required | `{ scanId, name, bytes, receivedBytes, status: partial\|received }`; 409 for a chunk that does not start there |
| `GET /api/walls/{w}/scans/{scanId}/files/{name}` | none | `{ scanId, name, bytes, receivedBytes, status: missing\|partial\|received }` |
| `PUT /api/walls/{w}/scans/{scanId}/packs` | a pack of small files: index length (8 bytes, big-endian), JSON index `[{name, offset, bytes, sha256}]`, the files back to back; ≤ 64 MiB (`maxPackBytes` in the state) | `{ scanId, received[] }`; 400 invalid index, 422 files that did not match |
| `POST /api/walls/{w}/scans/{scanId}/commit` | `{}` (`application/json`) | the state, `received`; 409 with the missing files |
| `GET /api/walls/{w}/scans/{scanId}` | none | the state |

Refusals here are `{ message, problems[] }`. Every wall takes scans; there is no switch to turn on first. A
package is at most 14 GiB by default (files and raw files together; the instance setting
`SCAN__MAXPACKAGEGB`).

## Wall activity, leaderboard, temperature and look-over

The web wall page's read-only cards, from the page's own services. **Device key only**, members of the wall only (anyone else gets a bare 404), counted in the key's sync bucket, `no-store`.

| Route | Answer |
| --- | --- |
| `GET /api/v1/walls/{w}/activity?page=0&pageSize=20` | `{ items: [{ id, type, userId, userName, avatarUrl, boulderId, details, timestamp, subjectUserId, subjectUserName }], totalCount, page, pageSize }`, newest first |
| `GET /api/v1/walls/{w}/boulders/{b}/activity?page=0&pageSize=5` | the same, for one boulder (404 for a boulder of another wall). Nullable `attemptId` identifies the reader’s own linked `AttemptLogged` rows only. Older unmatched rows and all other rows have null. For members an `AttemptLogged` row can carry the climb's own day: `climbedOn` (`yyyy-MM-dd`, a picked or legacy day, displayed as written) or `climbedAt` (the moment of a tap, displayed in the reader's time zone); never both. Both are null when the row's own `timestamp` already gives the day. Also for members, `laps` says how many laps of a circuit were climbed (null otherwise). |
| `GET /api/v1/walls/{w}/leaderboard` | `[{ userId, name, avatarUrl, hardestSendGrade, hardestSendScore, score, volumeMinutes }]` |
| `GET /api/v1/walls/{w}/temperature?range=24h` | `{ latestCelsius, latestAt, range, from, to, bucketSeconds, buckets: [{ bucketStart, averageCelsius, minCelsius, maxCelsius, sampleCount }] }` |
| `GET /api/v1/walls/{w}/look-over` | `{ pending, pendingSince, generation, openFindings, totalFindings, completedAt, completedBy, canLookOver, bouldersMarked, moreBoulders, missingHolds, leftOutDetections, uncheckedHolds, uncheckedModel }` (`uncheckedHolds`: the wall's holds while nobody has checked what its first scan put on it, else null; `uncheckedModel`, additive: `{ angleDeg, plainSurfaces, plainAreaM2, clampedSurfaces: [{ name, measuredDeg, setDeg }], canStartAgain }` beside it for the wall's admins when its 3D model was taken over without a confirmation, else null) |

- **Activity.** This is `IActivityLogService` (wall and boulder). `type` is the `ActivityType` name (`BoulderCreated`, `AttemptLogged`, `CommentAdded`, `BetaVideoUploaded`, `MemberJoined`, …). `CommentRemoved` and `BetaVideoRemoved` say that an admin removed somebody else's comment or clip; the entry names the admin and the boulder, not whose content it was, and a share-link viewer does not get it. Bylines follow the web's rule (`LeafAuthors`): an erased or system author reads as Ghost, with `userId` null. `subjectUserId` and `subjectUserName` name the person a member row is about (`MemberJoined`, `MemberRoleChanged`, `MemberRemoved`, `MemberLeft`), by the same rule. `pageSize` is clamped to 1–50 and `page` to 0–10000. A membership revoked during the read answers 404. The feed's `activity.added` rows say when to read again.
- **Leaderboard.** This is `IProgressionService.GetWallLeaderboardAsync`, the members card. Sort by `hardestSendScore`, `score` or `volumeMinutes`.
- **Temperature.** `range` is `24h`, `7d`, `30d`, `1y` or `all` (400 otherwise). The windows and bucket widths are the web chart's (`WallTemperatureWindow`, now shared with the web panel): 120 buckets for the day and 96 for wider windows. A bucket with no readings is absent and drawn as a gap. With `all` and no readings, `from` is null and `buckets` empty.
- **Look-over.** This is `IWallLookOverService.GetStateAsync`, the banner. While `pending` is true, admins and moderators (`canLookOver`) get the headline numbers; everyone else gets "This wall was updated recently." Update mode is `underMaintenance` in `GET /api/v1/walls/{w}/settings`, which members may read.

## Wall update: review, apply and look-over

The app runs the panel update's review and apply, and the look-over after it, on the same routes as a rollout script
([automation-api.md](automation-api.md): *Panel update*, *The one review*, *Answering the cards*, *After the apply*).
They are not `/api/v1` aliases: a device key is a personal key with write access (`IsWritablePersonalKey`), which is
exactly what these routes admit, so the rules, the audit (`api:` change-journal batches) and the answers are the
script's. The caller must be an admin of the wall (the look-over also admits moderators); anyone else gets 403.

| Route | Use in the app |
| --- | --- |
| `GET /api/walls/{w}/refresh`, `GET …/refresh/{r}`, `GET …/refresh/{r}/summary` | the current run, its status, the confirm screen's numbers, `canApply` and `decisionsVersion` |
| `GET …/refresh/{r}/review`, `POST …/review/answers`, `POST …/review/accept` | the one review: items by group and panel, answers (with `undo`), "answer all" per group |
| `GET /api/refreshes/{r}/review/{key}/{old\|new\|model}` | the item's pictures |
| `POST …/refresh/{r}/recheck`, `POST …/refresh/{r}/apply`, `DELETE …/refresh/{r}` | the 3D re-check, Apply with the `decisionsVersion` read, discarding the update |
| `GET /api/walls/{w}/look-over/findings`, `…/findings/{id}/{old\|new\|model}` | the findings and their pictures |
| `POST …/look-over/findings/{id}/answer`, `…/undo`, `POST …/look-over/finish`, the bulk routes | answering, taking back and finishing |

- **Writes and retries.** These routes take no `clientRequestId`. Review answers are idempotent per key (the same answer
  writes the same decision); Apply is guarded by `decisionsVersion` (409 with `currentDecisionsVersion` when it changed,
  and a transient 409 while the 3D re-check holds the wall). The app re-reads before it retries.
- **Apply is queued.** `POST …/refresh/{r}/apply` answers 202, not a finished update: the app polls `GET …/refresh/{r}` until its status is Done (or back at ReadyToApply, when the apply was refused).
- **Rate limits.** They are outside the device key's sync and write buckets, as for a script.
- **Still on the web.** The look-over's "It is this hold" (`Reassign`) and "It is here" (`Moved`) point at the photo;
  the app opens the web look-over for them. The step-by-step review and the per-boulder choice of "use the new hold"
  are web only too (the app moves every boulder, `newHoldBoulderIds` left out).
- The headline state stays `GET /api/v1/walls/{w}/look-over` (*Wall activity*, above), readable by every member.

## Update mode

While an admin has a wall in update mode, the web shows "This wall is currently being updated" instead of the wall, its boulders and its 3D view to everyone except that admin, including other admins, members and share links. The app and the offline client follow the same rule from their documents, so it holds offline too:

- The **wall document** carries `underMaintenance: bool` and `maintenanceByUserId: guid | null`. The id is the admin who turned update mode on, and it is set only while `underMaintenance` is true. It is the one user id a data document carries. Turning update mode on or off writes a `wall.updated` row, so the document is read again.
- The **mine document** (`/api/v1/me/walls/{w}/mine`) carries `viewerId: guid`, the reader's own id. It is absent from an older server's document. The offline client keeps it in its marks row because it cannot derive the id from its partition label. The app already knows its user's id.
- **Hide the wall when** `underMaintenance && maintenanceByUserId != <own user id>`. A missing own id counts as "not the admin", as on the web for a share link.

## Boulder actions: publish, archive, review sign-off, grade proposals, variants

The web boulder page's buttons, through `IBoulderService`. **Device key only**, `no-store`; writes count in the key's write bucket and the read in its sync bucket. A wall the caller is not a member of, an unknown boulder and a boulder of another wall answer 404. Refusals are `{ message }`. Publish, archive, the sign-off and the links are absolute, so a retry sets the same state again. A proposal may carry a `clientRequestId`: a queued proposal retried after a newer one then answers the current state instead of putting its older grade back. An accept names the grade the caller saw.

| Route | Body | Who | Answer |
| --- | --- | --- | --- |
| `POST /api/v1/walls/{w}/boulders/{b}/publish` | none | the creator, a setter or a wall admin | the boulder `{ boulderId, wallId, name, grade, isDraft, holdCount }`; publishing a published boulder is a no-op; a draft with no holds is a 409 |
| `POST …/{b}/archive`, `POST …/{b}/unarchive` | none | the same | `{ boulderId, isArchived }`; only a historic boulder, or a published one marked for review, can be archived (409 otherwise); restoring keeps the review mark, but a boulder that lost a hold while it was archived (a wall update, a deleted hold) comes back historic and without the mark, to be revised |
| `POST …/{b}/confirm-review` | none | the same | `{ boulderId, needsReview: false }`: the web's "Confirm, it still works" (`ConfirmReviewAsync`) clears the review mark and keeps the holds; a boulder not marked answers the same; a historic or archived boulder is a 409 (it is revised onto the current holds instead) |
| `GET …/{b}/grade-proposal` | none | members | `{ proposal: { id, proposedGrade, proposedByUserId, proposedByName, createdAt } \| null, canPropose, canResolve }` |
| `POST …/{b}/grade-proposal` | `{ grade, clientRequestId? }` | who has logged the boulder and did not set it (403 otherwise) | as `GET`; a Font or V grade (400 otherwise); sets the caller's grade vote; a setter who did not create the boulder changes the grade at once, and `proposal` is null |
| `POST …/{b}/grade-proposal/{id}/accept` | `{ expectedGrade }` (required) | a setter, the creator included; a wall admin only when no setter is left on the wall, and only for a grade somebody else voted for (403 otherwise) | as `GET`; sets the boulder's grade; another grade leading by now than `expectedGrade` is a 409 and applies nothing; an id of another boulder is a 404 |
| `POST …/{b}/grade-proposal/{id}/reject` | none | the same; anybody else takes their own vote back with it | as `GET` |
| `PUT …/{b}/parent` | `{ parentId }` (null: not a variant) | may edit both families | the links as stored: `{ boulderId, parentId, variantIds }` |
| `PUT …/{b}/variants` | `{ variantIds: [] }` (replaces the list; at most 100, distinct) | the same | the links as stored: `{ boulderId, parentId, variantIds }` |

- **Who may.** This is the service's one authority rule (`CanManageBoulderAsync`), as on the web: an unauthorised caller gets 403. `canPropose` and `canResolve` say beforehand which buttons to show, as the web page does.
- **Grade proposals are grade votes** (next section), for apps from before them. `proposal` is the grade most people voted for against the set one (on a tie the nearest to it, then the newest). `proposedByName` is "A climber" and `proposedByUserId` the empty id, unless the caller voted for that grade; without that, `createdAt` is the day only. `canPropose` is true for somebody who logged the boulder and did not set it, and for a setter who did not create it. Only the grade of one lap.
- **Variants.** These are the "Mark Variant" page's two modes (`SetParentAsync`, `SetVariantsAsync`). The service's refusals pass through as 400: a cycle, another wall, or a draft, archived or historic boulder. Its permission refusals are 403.
- **Per-boulder activity** is `GET /api/v1/walls/{w}/boulders/{b}/activity` (see *Wall activity*).

## Grade votes

What a boulder felt like to the people who climbed it, and the setters' decision. **Device key only**, `no-store`, members of the wall only (404 otherwise), refusals are `{ message }`. Votes carry no names.

| Route | Body | Who |
| --- | --- | --- |
| `GET /api/v1/walls/{w}/boulders/{b}/grade-vote` | none | members |
| `PUT …/grade-vote` | `{ grade?, levelId?, setGradeSeen, lap? }` | who has a log of that number of laps and did not set the boulder (403 otherwise); in a gym's section also who added the boulder and does not run the gym |
| `DELETE …/grade-vote?lap=1` | none | everybody, for their own vote |
| `POST …/grade-vote/decide` | `{ action: "keep" \| "move", grade?, setGradeSeen, votesSeen: [{ grade, count }], lap? }` | the setters; a wall admin only when none is left, and only when somebody else disagrees |

All answer `{ laps: [{ lap, setGrade, setLabel, disputed, votes: [{ grade, label, count }], leading, mine, below, above, canVote, canDecide, levels, countsAs }] }`: one block, or one per graded number of laps on a circuit. `leading`, `mine`, `below` and `above` are `{ grade, label }` or null; `grade` is Font, `label` is in the person's scale. `setGrade` is as stored, `setLabel` the same in the person's scale. `leading` is the other grade most people gave, until the setters decide; also on a boulder without a grade.

- **What was seen.** `setGradeSeen` is the block's `setGrade` as shown (null for none), `votesSeen` its `votes`. If either changed, the answer is a 409 and nothing is stored: read again.
- **"V2" is both 5+ and 6A.** A grade sent as a V label that reads like the set grade is a vote for the set grade. `below` and `above` skip grades that read the same.
- **Disputed** means that somebody disagrees and nobody has decided since. Until then the climb counts the average of all votes and the set grade, each vote at most two grades away from the set one. The set grade stays what lists, filters and colours show.
- **`levels`** is null except in a gym's section while the gym grades by levels of its own (*A gym's own grades*): vote with `levelId` there.
- **`countsAs`** is what an ascent counts as while the block is disputed: a Font grade by the server's own rule (the one `grade-disputes` gives), an open top included. Null while that is still `setGrade`, while nothing is disputed, and for a read-only guest. It is per block, so per graded number of laps. Show it instead of working out an average. It does not change `score` anywhere: points are computed as before. An older server sends no such field.
- A vote stays stored when its log is deleted, and does not count until there is one again.
- A change arrives in the feed as the boulder's statistics event.

### Marks on disputed grades

`GET /api/v1/walls/{w}/grade-disputes` (members, device key, `no-store`, the key's sync bucket) answers `{ disputes: [{ boulderId, lap, grade }] }`: only the disputed grades, drafts and archived boulders included. `grade` is the Font grade an ascent counts as now, the one nearest to the average (on a tie the one nearer to the set grade; in-between grades only on a wall that allows them or in a gym's section), or null while that is still the set grade: show "?" then.

A read-only guest gets `{ "disputes": [] }` and is to be shown no mark. An older server answers 404: show no mark.

This route is for walls: a gym's section answers 404 here to anybody who is no member of the gym. For a section use `GET /api/v1/gyms/{g}/sections/{s}/grade-disputes` (see *Gyms*).

## Grade discussion

While a grade is disputed it has a discussion of its own, apart from the boulder's comments. It opens with the first vote against the set grade and closes when the setters decide, the grade is changed in the form, or the last vote against is taken back. A later dispute starts an empty one, so the old messages never come back into view. **Device key only**, `no-store`, members of the wall only (404 otherwise), refusals are `{ message }`.

| Route | Body | Who |
| --- | --- | --- |
| `GET /api/v1/walls/{w}/boulders/{b}/grade-discussion?lap=1&includeClosed=false` | none | members |
| `POST …/grade-discussion` | `{ text, lap?, clientRequestId? }` | who voted on that grade (a vote for the set grade too) and the people who decide on it (403 otherwise); 409 when the grade is not disputed any more |
| `DELETE …/grade-discussion/messages/{messageId}?lap=1` | none | the author; any message for an admin of the wall |

All answer `{ discussion }`. It is null where the grade was never disputed, else `{ lap, isOpen, setGrade, openedAt, resolvedAt, resolvedGrade, messageCount, canPost, messages: [{ id, authorId, authorName, hasAvatar, isDecider, text, createdAt, canDelete }] }`, messages oldest first. While `isOpen` is false it is the last closed round: its `messages` are empty unless `includeClosed=true` (the history) and `canPost` is false. `isDecider` marks the people who decide on the grade. A message has up to 1024 characters; a person writes at most 30 a day. `clientRequestId` makes a replay from an offline queue answer with the message already stored. A push (`GradeDiscussion`, switchable in the profile's notice settings) goes to the people who decide and to those who voted, not to the author. A message is reported with `kind` `DisputeMessage` on the usual report route. Blocked people are left out, as in comments.

The same routes under `/api/v1/gyms/{g}/boulders/{b}/grade-discussion` serve a gym's sections, with the names the comments have there: who does not share their info stands under a made-up name and `authorId` is the empty id.

## Boulder people and flags

`GET /api/v1/walls/{w}/boulder-meta` returns one entry per boulder of the wall, ordered by id: `[{ boulderId, createdByUserId, setterIds, hasBetaVideo, needsReview, canEdit, movedHolds, canArchive }]`. This is what the web wall page uses for "Created by me", "Has beta video", "Needs review" (filter and badge) and the edit pencil. **Device key only**, members of the wall only (anyone else gets a bare 404), counted in the key's sync bucket, `no-store`.

- **Why not in the `boulders` document.** That document deliberately carries no user id, because share links read it too. These fields are one wall's people, so they are served to members here instead.
- **Fields.** `canEdit` is the web's rule: the creator, one of the setters, or a wall admin. `hasBetaVideo` counts the clips the beta list shows this person. `movedHolds` is how many holds of a boulder that needs review moved or were not found again at that update, by the same rule as the notice on the web's boulder page; 0 when none did, `null` for somebody who may not edit the boulder. The web offers "Confirm, it still works" only at 0. `canArchive` says whether `POST …/archive` would work for this person now; show the button only then. Every boulder a member sees is listed, drafts and the archive included.
- **Refresh.** Read it again on the feed's `boulder.changed`, `video.added` and `video.deleted` rows.

## Reports and moderation

Anyone with an account can report a comment, beta video, gallery photo, boulder or person they can see. Reports reach the wall's admins and the app admins at once. In a gym's section they reach the gym's admins and moderators instead of a wall's admins. Wall admins can remove any comment or beta video on their wall, and app admins can suspend an account. **Device key only**, `no-store`; writes take the per-key write bucket, reads the sync bucket.

| Route | Who | What |
| --- | --- | --- |
| `POST /api/v1/reports` | anyone who can see it (guests too) | `{ kind, targetId, wallId?, reason, note? }`, answered 201 `{ id, status }` |
| `GET /api/v1/walls/{w}/reports?status=open\|all` | wall admins (owner or Admin) | the wall's reports, newest first, as below, without the reporter |
| `POST /api/v1/walls/{w}/reports/{reportId}/dismiss` | wall admins | closes the report without action; answers the report |
| `POST /api/v1/walls/{w}/reports/{reportId}/remove` | wall admins | deletes the reported comment, clip or photo and closes every open report on it; answers the report |
| `DELETE /api/v1/walls/{w}/comments/{commentId}` | the author, or a wall admin | deletes a comment on the wall: 204 |
| `DELETE /api/v1/walls/{w}/boulders/{b}/beta-videos/{videoId}` | the uploader, or a wall admin | as under *Gallery and beta videos*; wall admins may now delete anyone's clip |
| `GET /api/v1/gyms/{g}/reports?status=open\|all` | the gym's admins and moderators | `[{ id, sectionName, kind, targetId, reason, note, text, status, createdAt, handledAt }]`, newest first, at most 200: what was reported in the gym's sections, as under *A gym's reports and bars* |
| `POST /api/v1/gyms/{g}/reports/{reportId}/dismiss` | the gym's admins and moderators | keeps it and closes the report: 204, also once more; 400 `{ message }` when it was closed by `remove` |
| `POST /api/v1/gyms/{g}/reports/{reportId}/remove` | the gym's admins and moderators | deletes the comment, message or clip, or takes the boulder down, and closes every open report on it: 204, also when it was gone already; 400 `{ message }` when the report was closed by `dismiss` |
| `POST /api/v1/gyms/{g}/reports/{reportId}/bar` | the gym's admins | bars whoever it is about, also once the report is closed: 204 |
| `GET /api/v1/gyms/{g}/bars` | the gym's admins | `[{ id, name, fromKind, since }]`: who is barred, the latest first |
| `POST /api/v1/gyms/{g}/bars` | the gym's admins | `{ kind, targetId }`: bars whoever left it: 204 |
| `DELETE /api/v1/gyms/{g}/bars/{barId}` | the gym's admins | lifts the bar: 204, also when it is lifted already |
| `POST /api/v1/gyms/{g}/bars/{barId}/take-down` | the gym's admins | `{ takenDown }`: deletes all their comments, clips, ratings and grade votes in the gym's sections and takes down the boulders they added |
| `GET /api/v1/admin/reports?status=open\|all` | app admins | every report except those about the caller, with `reporterId` and `reporterName` |
| `POST /api/v1/admin/reports/{reportId}/dismiss`, `/remove` | app admins | as the wall routes, on any wall (also one where they are a guest) |
| `POST /api/v1/admin/users/{userId}/suspend`, `/unsuspend` | app admins | 204 |

- **Filing.**
  - `kind` is `Comment`, `BetaVideo`, `GalleryImage`, `Boulder`, `Person`, `AccessRequest`, `Gym` or `DisputeMessage` (a message of a grade discussion, removed like a comment); `reason` is `Offensive`, `Sexual`, `Violence`, `Spam`, `PrivateData` or `Other` (names only, any case).
  - `AccessRequest` is a request to join a public wall that still waits, reported by the wall's admins; `targetId` is the request's id. Removing it (`…/remove`) declines the request.
  - `wallId` is required for a `Person` (a wall you share with them) and ignored otherwise. `note` is at most 500 characters.
  - The server keeps a snapshot of the text (comment, clip file name, photo caption, boulder name and rule, display name), so the report reads the same after an edit or a removal.
  - Reporting the same thing again while your report is open answers that report.
  - Refusals: 400 for a bad body or your own content; 404 for something you cannot see (another wall, the demo wall); 403 from a kiosk tablet; 429 after 20 reports in 24 hours.
- **A gym's reports and bars** (contract 1.11.0; an older server answers 404: offer neither).
  - Offer the reports where the gym's `myRole` is set, and everything about bars where it is `Admin`. Anybody else gets 403 `{ message }`, as for a gym that is not there.
  - `kind` is `Comment`, `BetaVideo`, `Boulder` or `DisputeMessage`. A report says neither who reported nor whose it is, and `text` has no names in it; it is null for a clip, a closed report and a comment that is gone.
  - Somebody barred reads the sections but does not log, rate, vote or write there. A bar starts from something they left, never from an account: from a report, or from a comment, clip or boulder with `POST .../bars`. Barring somebody twice is answered 204 like the first time, so that nobody learns that two things are by one person: say "barred" either way.
  - `name` in the list is null for somebody who does not show their name in gyms. `fromKind` says what the bar was set for, or null.
  - 400 with the reason: it is gone, or whoever it is by can't be barred (they help run the gym, or deleted their account; the answer does not say which).
  - `take-down` cannot be undone: ask first. Their own logs stay. It needs the bar, so offer it before lifting.
- **The demo.** The signed-out demo has no account, so it has no report route: the app offers a mail to info@blocwerk.app with the boulder's link instead.
- **Who is told.**
  - A push of the new type `ContentReported` goes to the wall's owner and admins and to the app admins. It can be switched off like the others (the profile's `notifications`). The reporter and the person reported are left out.
  - The push names only the wall. Its `url` is `/walls/{w}/reports` for wall admins and `/administration/reports` for app admins.
  - In a gym's section a comment, beta video or boulder can be reported by anyone who is shown it, a person cannot. The push goes to the gym's admins and moderators and to the app admins; it names the section, and its `url` for the gym's people is `/gyms/{g}`. A report about one of the gym's people goes to the app admins only.
  - When the server has mail, the operator also gets an e-mail.
  - A report about one of the wall's own admins (or its owner) goes to the app admins only and never shows in the wall's queue.
  - A report about a gym goes to the app admins only. In their queue it has `gymId`, a `wallId` of all zeros and the gym's name in `wallName`; removing it hides the gym.
  - A report about you never shows in your queue, the wall's or the installation's, even when you became an admin after it was filed. A report about the only app admin therefore waits in the installation queue until there is another app admin (or, if the report is not about one of the wall's admins, a wall admin handles it).
- **Anonymity.** Wall admins never see who reported. App admins do, to notice misuse of the button. A gym's admins and moderators see neither the reporter nor whose content it is, and the reported text without names; the note is shown as written. No route serves their queue yet, and the wall routes refuse a section.
- **The report.** `{ id, wallId, wallName, kind, targetId, targetUserId, targetUserName, reason, note, snapshot, status: "Open"|"Removed"|"Dismissed", createdAt, handledAt, reporterId, reporterName, gymId }`. `reporterId` and `reporterName` are null on the wall routes.
- **Remove.** For a comment, clip or photo, the content is deleted through its usual path (feed rows included); content already gone counts as removed. A boulder in a gym's section is archived. For a boulder on a wall or a person nothing is deleted: edit or delete the boulder, or remove the member (`DELETE /api/v1/walls/{w}/members/{userId}`, then rotate the invite link), then mark the report removed.
- **Refusals.** A wall the caller is not a member of is a 404. A member without the role gets 403 `{ message }`. A report the caller may not see (one about the caller, another wall's, or on the wall routes one about a wall admin) is a 404.
- **Account erasure.** Reports stay, as the wall's moderation history. The erased person's notes as a reporter are blanked, and so is the snapshot of a report about them as a person, about a clip of theirs, or about anything of theirs a report already removed.
- **Suspension.** A suspended account cannot sign in by any route (web, password, Apple, device link). Its open sessions end on their next request. Its device and API keys answer 401 until it is unsuspended, and its GPU and scan runners get no jobs; jobs they had already claimed go back to the queue at once. Kiosk tablets are the exception: a kiosk key belongs to its wall (it passes to the wall's owner when the account that minted it is erased), so a tablet registered with it keeps working and a new one can still register. Revoke the key to turn them off. Nothing is deleted. App admins cannot suspend themselves or another app admin (400).

### Blocking people

A block hides the blocked person's comments, beta videos and activity entries from the blocker, and the pushes they cause (comment, beta or send on your boulder, session started, member joined, new boulder) skip the blocker. Boulders they set, their setter credit, counts, stars, the leaderboard and their row in the members list stay. The blocked person is not told; they still see the blocker's content. **Device key only**, `no-store`; writes take the per-key write bucket, the list the sync bucket.

| Route | What |
| --- | --- |
| `GET /api/v1/me/blocks` | the people you blocked, newest first: `[{ userId, name, blockedAt }]` |
| `PUT /api/v1/me/blocks/{userId}` | blocks them; answers `{ userId, name, blockedAt }`. Blocking again keeps the first block |
| `DELETE /api/v1/me/blocks/{userId}` | lifts the block: 204, also when there was none |

- **Who can be blocked.** Anyone on a wall you are on: 404 otherwise, 400 for yourself, 403 from a kiosk tablet. Guests may block.
- **Where it applies.** The server leaves the blocked person's rows out of the blocker's own reads (comment lists, beta videos, activity) and out of the blocker's live feed and its catch-up (`comment.added`, `video.added`, `activity.added`, `activity.removed`, a new message's `discussion.changed`), for every delivery after a block or unblock is saved. The wall documents are built once per wall and shared, so the app also drops items by the blocked ids: a comment's `author.id`, a clip's `uploadedByUserId`. That is also what makes a block show at once. A kiosk tablet shows everything.
- **The operator is told.** A new block files a `Person` report with reason `Blocked` that only the app admins see (push, and mail when the server has it; at most one push and mail per person blocking per hour, while every block is listed). It never reaches the wall's queue. `Blocked` is not a reason a person may pick on `POST /api/v1/reports` (400).
- **Account erasure** removes the blocks the person made and the blocks of them. **Linking accounts** moves both to the surviving account.

### Community rules: posting needs the agreement

`POST /api/v1/me/comments`, `POST /api/offline/comments`, `POST /api/v1/walls/{w}/boulders/{b}/beta-videos` and `POST /api/v1/gyms/{g}/boulders/{b}/beta-videos` refuse an account that has not agreed to the community rules (`termsAcceptedAt` is null in `GET /api/v1/me/account`; agree with `POST /api/v1/me/terms`). The answer is **403** in the usual envelope with a stable `code`:

```json
{ "message": "Agree to the community rules to post.", "permanent": false, "code": "terms-not-accepted" }
```

The error body of the other machine routes (`ApiErrorResponse`) carries the same `code` when it applies. Branch on `code`, show `message`. It is **not** permanent: a queued entry is kept, because an offline launch can queue a comment before the app knows the account has not agreed. The app pauses the queue (no back-off), shows the rules, and sends the entry again once the person has agreed; posting works as soon as they have (a beta upload's `clientRequestId` is released, so the same id can be sent again).

- **Gated:** creating a comment, uploading a beta video. The check is in the services, so the web and the app answer alike; a web user who agreed through the notice is unaffected.
- **Not gated:** every read; admin and content-management writes (wall photos and gallery, panels, holds, settings, members); ratings, favourites, projects, attempts and sessions (no text others read); grade proposals; reports and blocks (the safety routes stay open); boulder names and custom rules, display name and avatar (checked by the word filter below; a candidate for the same rule later).
- **Kiosk tablets** keep posting as before: the person on a tablet cannot agree there (`POST /api/v1/me/terms` refuses a kiosk), so a gate would lock them out. Anonymous visitors cannot post anyway. A read-only wall guest is still refused (403); a guest who has not agreed sees `terms-not-accepted` on a comment first, the guest message once they have.

### Word filter

Comments, display names, boulder names and custom rules, gallery captions, wall names and descriptions, hold type and style names, and hold manufacturer and product names are checked against a short list of slurs and sexual terms in English and German. Words match whole, ignoring case, after compatibility normalisation (full-width or styled letters count as plain ones) and with zero-width and other format characters and combining marks taken out. A hit refuses the write with 400 and the message "This text contains words that aren't allowed on Blocwerk."; show it where the save error already appears. Nothing is rewritten, and text stored before is left alone: an edit that sends a stored value back unchanged is not refused, only a changed one is checked. Operators add words with `BLOCWERK__PROHIBITEDWORDS` (`Blocwerk:ProhibitedWords`), comma-separated, single words only (an entry with a space or punctuation never matches, and the server logs a warning naming it at start); a change takes effect after a restart.

## Sign-in and security

`GET /api/v1/me/security` returns `{ email, emailVerified, hasPassword, loginUsername, totpEnabled, recoveryCodesLeft, linkedProviders: ["github", "google", …], manageUrl: "/profile?tab=account" }`: the web profile's "Sign-in and security" section, read-only. **Device key only**, sync bucket, `no-store`. It never contains a secret (no password hash, no TOTP secret, no recovery code; `recoveryCodesLeft` is only their number, 0 without two-factor).

**Changes stay on the web, by design.** `ApiKeySessionGuard` refuses every account-security change in a session authenticated by an API key, device keys included. That covers:
- setting or changing the password;
- enrolling or disabling two-factor, making recovery codes;
- sending or verifying a recovery e-mail code;
- linking a provider;
- listing, creating or revoking API keys;
- the deletion preview and deleting the account.

The rule exists so that a leaked key can never become a permanent takeover: a new password, a second factor the owner does not hold, another recovery address, fresh keys, or an erased account. The app opens `manageUrl` in the browser (an in-app Safari sheet), where the person is signed in with their full login, including the second factor.

## Creating a wall

`POST /api/v1/walls` takes `{ clientRequestId, name, description?, angle? }` and returns `{ wallId, name, description, angle }`. This is the web's "+ New Wall" (`IWallService.CreateWallAsync`): the caller becomes the wall's owner and admin. **Device key only**, write bucket, `no-store`.

- **Replay.** A create is not idempotent, so `clientRequestId` is **required**. A retry answers the wall the first request made, never a second wall.
- **Body checks** (400): a name of 1–256 characters, a description of at most 1024, an angle of 0–90 (0 when left out).
- **Limits.**
  - **Walls of your own** (contract 1.23.0): an account may own 2 (`Walls:MaxOwnedPerUser`, env `WALLS__MAXOWNEDPERUSER`; 0 turns the limit off), or more where an app admin allowed it. A gym's walls do not count and app admins have no limit. Whoever has more keeps them and only cannot add one. The limit is in `CreateWallAsync`, so the web create page shares it. Over it is a 409 with a message; Walls inside gyms have a limit of their own: 20 per owner (`Walls:MaxInGymsPerUser`, env `WALLS__MAXINGYMSPERUSER`; 0 turns it off, app admins have none), answered by `POST /api/v1/gyms/{g}/walls` as a 409 with a message.
  - Each device key may also create at most 5 walls an hour, in a bucket of its own; over that is a 429 with `Retry-After`. A replay never spends from it.
- **After the wall exists.** Its receipt is kept even if the request is cancelled, so the retry can't make a second wall. A replay reads the wall through the membership filter: a wall deleted since, or one the caller no longer belongs to, is a 404.
- **Photo.** It follows as the web uploads it right after creating: `PUT /api/v1/walls/{wallId}/photo?clientRequestId=…&autoDetect=true`. With `autoDetect=false` the photo is stored without detecting holds, the web create page's "I'll mark the holds myself".
- **Markers.** The web form's "This wall has markers" switch is not part of this route: markers are no longer offered for new walls; a wall starts from photos or an iPhone scan.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/walls/allowance` | the caller, device key | none | `{ homeWalls, allowed, mayAdd, request }`: how many walls of their own the caller has and may have (`allowed` is null for no limit) and their newest request, or null. From contract 1.23.0, like the next. |
| `POST /api/v1/walls/requests` | the caller, device key | `{ reason }`, at most 300 characters | 201 `{ id, reason, status: "Pending"\|"Approved"\|"Declined", createdAt, answer }`. An app admin decides on the website; the answer comes by push. 400 with the reason while a wall can be added anyway, while a request waits, or after 3 in a day; 403 for a suspended account, and with code `terms_not_accepted` before the community rules are agreed to. |

## Gyms

A gym is a public place that contains walls: its spray walls are ordinary walls with a gym. Whoever adds a gym becomes its owner (any account up to 3 gyms it runs, `Gyms:MaxPerUser`, env `GYMS__MAXPERUSER`, 0 for app admins only; app admins without a limit); the owner names admins and moderators. Climbers do not join a gym. **Device key only**, except finding a gym (the first four routes) and the climbs and past sessions under *Logging by grade*, which also take a personal key its owner allowed to log climbs ([logging-from-outside.md](logging-from-outside.md)); `no-store`; reads count in the key's sync bucket, writes in its write bucket. A refusal is `{ message }`: 400 for a bad body, 403 without the role (also a suspended account), 404 for a gym that does not exist or is hidden.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/gyms?page=&limit=` | any signed-in account | none | `{ gyms: [gym], nextPage }`, by name; `limit` 1 to 50 (default 20), `page` 0 to 19; `nextPage` is null on the last page. Hidden gyms are never listed. |
| `GET /api/v1/gyms/search?name=&town=` | any signed-in account | none | `[gym]`, at most 50: the duplicate check before adding one. `name` (two characters or more) is looked for in the name, `town` (optional) in the address; case is ignored. |
| `GET /api/v1/gyms/{g}` | any signed-in account | none | `gym`: `{ id, name, kind: "Gym"\|"Crag", address, latitude, longitude, externalGymId, isHidden, isOwner, myRole: "Admin"\|"Moderator"\|null, syncedFromTopLogger, isFavourite, climbersAddBoulders }`. `isFavourite` is true when the caller starred the gym, and is in every `gym` of the routes above (absent from a server older than stars: read it as false). `climbersAddBoulders` says whether the gym lets climbers add boulders to its sections and mark any as gone (absent before contract 1.10.0: offer no switch). A hidden gym is read by its maintainers and app admins only. |
| `GET /api/v1/gyms/climbed-in?limit=` | any signed-in account | none | `{ gyms: [gym] }`: the gyms the caller climbs in, by their own climbs (by grade, on a boulder of a section or wall there, or imported from TopLogger), the latest first; `limit` 1 to 50 (default 5). Hidden gyms are left out; an empty list without any. A server older than this route answers 404. |
| `PUT /api/v1/gyms/{g}/favourite` | the caller's own account, device key | `{ favourite: true\|false }` | 200 `{ gymId, favourite }`. Stars the gym or takes the star back; saying what already is changes nothing. A gym the caller may not read (hidden, or not there) is a 404 when starring; taking a star back always works. A body without `favourite` is a 400; a tablet is refused (403). Stars are the caller's own, no one else sees them. A server older than stars answers 404. |
| `GET /api/v1/gyms/{g}/map-filter` | the caller's own account, device key | none | 200 `{ colors: [string], from, to, like }`: what the caller left filtered on the gym's map (colour keys, easiest and hardest grade, a style slug), or 204 when nothing is kept. In a gym with its own grades `from` and `to` can be a level, `level:<id>`; those are answered only when asked with `?levels=true`, else they are null (204 when nothing else is kept). A server older than this route answers 404. |
| `PUT /api/v1/gyms/{g}/map-filter` | the caller's own account, device key | `{ colors?, from?, to?, like? }` | Keeps the filter, replacing the one before; unknown colours are dropped, a colour named twice is kept once; answers as the `GET` (200 with what is kept, 204 for an empty filter, which keeps nothing). Without `?levels=true` and without a level in the body, a body without `from` and `to` leaves a kept range of levels as it is; one with a grade replaces it. An app that offers levels sends `?levels=true`, so that it can clear them. Too long a grade or style is a 400; a gym the caller may not read is a 404. |
| `DELETE /api/v1/gyms/{g}/map-filter` | the caller's own account, device key | none | 204. Takes the filter away, also where the gym is no longer readable to the caller. Without `?levels=true` a kept range of levels stays while the gym is readable. |
| `GET /api/v1/gyms/mine` | any signed-in account | none | `{ gyms: [gym] }`: the gyms whose admin or moderator the caller is, by name, hidden ones too (they are in no list and no search); an empty list without any. A server older than this route answers 404. |
| `POST /api/v1/gyms` | any signed-in account, up to the limit | `{ name, address, latitude?, longitude?, kind?, externalGymId?, addAnyway? }` | 201 `gym`. `name` at most 256 characters, `address` at most 512; coordinates only together; `kind` is `Gym` (a crag is refused for now); the word filter applies. 403 `terms_not_accepted` before the agreement to the community rules. At the limit: 403 with what to do (suggest it with `POST /api/v1/gyms/requests`). From contract 1.23.0, 409 `{ message }` when a gym of this name is listed in the town (the part of `address` after the last comma): show it, and send `addAnyway: true` to add it all the same (left out it means false, and true for an app admin). `externalGymId` is for app admins only: from anybody else it is a 400 on `POST`, and on `PUT` any value but the current one; left out on `PUT` it stays. The app admins are told by push. |
| `PUT /api/v1/gyms/{g}` | the gym's admins | as `POST`, the whole gym | `gym` |
| `PUT /api/v1/gyms/{g}/climbers-add-boulders` | the gym's own admins | `{ allowed: true\|false }` | 204, also when it was so already. From contract 1.10.0. Offer it where `myRole` is `Admin`: an app admin without a role in the gym is refused (403), as is a moderator. What it allows, and the limits a day, are the web's. |
| `GET /api/v1/gyms/{g}/members` | the gym's admins and moderators | none | `[{ userId, name, role, isOwner }]` |
| `PUT /api/v1/gyms/{g}/members/{userId}` | the gym's admins | `{ role: "Admin"\|"Moderator" }` | 204. Changes the role of somebody who maintains the gym already; anybody else is a 404 (somebody new accepts an invitation first, see the next routes). The owner's role cannot be changed (400). |
| `DELETE /api/v1/gyms/{g}/members/{userId}` | the gym's admins, or the person themselves | none | 204. The owner cannot be removed (400). |
| `GET /api/v1/gyms/{g}/invitations` | the gym's admins | none | `[{ id, role, createdAt, expiresAt }]`: the unanswered invitations to help run the gym, without their links. From contract 1.11.0, like the next four. |
| `POST /api/v1/gyms/{g}/invitations` | the gym's admins | `{ role: "Admin"\|"Moderator" }` | `{ token, url, expiresAt }`: a link for one person, answered **this once**; pass `url` on. It works for 7 days and only while whoever made it is an admin there. 400 in a hidden gym or with 10 open ones. |
| `DELETE /api/v1/gyms/{g}/invitations/{id}` | the gym's admins | none | 204, also when it is gone already. |
| `POST /api/v1/gyms/invitations/open` | any signed-in account | `{ token }` | `{ gymId, gymName, gymAddress, role, expiresAt, alreadyHeld }`. Changes nothing: show it and ask. `token` is what stands behind the `#` of the link; it goes in the body so that no log has it, so never put it in an address. 404 `{ message }` for a link that does not work, or not for this person. With `alreadyHeld` offer the gym instead of accepting. |
| `POST /api/v1/gyms/invitations/accept` | any signed-in account | `{ token }` | `{ gymId }`: the caller has the role, and the link is used up. 400 with the reason when it does not work any more or the role is held already, 403 `terms-not-accepted` before the community rules are agreed to. When the answer to it is lost, a second send is a 400 although the first one worked: read `GET /api/v1/gyms/mine` before saying that the link is dead. A dead link is thus a 404 on `open` and a 400 here. The others who run the gym see the caller's name: say so before. A tapped link still opens the website, because the page is not among the app's universal links yet. |
| `GET /api/v1/gyms/{g}/walls` | any signed-in account | none | `[{ id, name, photoSha256 }]`: every wall for the gym's maintainers; for anybody else the walls they are a member of and, while the server has public walls switched on, the others that are not being updated. |
| `POST /api/v1/gyms/{g}/walls` | the gym's admins and moderators | as `POST /api/v1/walls`, and `visitorsSeeTheWall`, `photosLookedOver`, `settersAgreed` | `{ wallId, name, description, angle }`. From contract 1.11.0. A new wall in the gym, owned by the caller and public from the start, so all three points must be `true` (the texts of the public wall's checklist; ask before the photo is sent). 400 with the reason: a point is missing, the gym is hidden, or public walls are switched off on the server. 403 without a role in the gym, 409 at the limit of owned walls. |
| `GET /api/v1/walls/{w}/gym` | the wall's owner and the gym's admins | none | `{ gymId, gymName, isOwner }`: the gym the caller may take the wall out of; 204 for everybody else and for a wall in no gym. From contract 1.11.0. |
| `DELETE /api/v1/walls/{w}/gym` | the wall's owner and the gym's admins | none | 204. The wall is a private home wall again; its members and all that was logged stay, visitors can't read it any more, and the gym's people lose their rights on it. It **cannot be put back**: ask first. With `isOwner` false the caller loses the wall, so go back to the gym afterwards. 403 for anybody else, also for a gym admin's second send when the first one worked and only its answer was lost: the wall is out of the gym then, so read the gym again before showing an error. From contract 1.23.0, 409 `{ message }` when the caller owns the wall and has as many walls of their own as their account allows (app admins have no limit): show it, the wall stays in the gym. A gym admin who is not the owner is not refused; the owner keeps the wall. |
| `GET /api/v1/gyms/{g}/sections` | any signed-in account | none | `[{ id, name, boulderCount, lastSet, holdColors }]`: the gym's open sections by name, an empty list when it has none. `boulderCount` is what the next route lists for the same caller, `lastSet` the latest day one of them was set (`2026-12-20`) or null, `holdColors` the keys of the colours there. |
| `GET /api/v1/gyms/{g}/map` | any signed-in account | none | `{ map: { floors: [{ id, name, width, height, outline, walls: [{ id, points, thickness? }], sections: [{ id, name, points }], labels: [{ id, text, x, y }], climbing?: [{ id, points }], mats?: [{ id, points }], stairs?: [{ id, x, y, width, height, turn }] }] }\|null, boulders: [{ id, sectionId, name, grade, holdColor, setOn, place, myBest, tags, level }] }`: the published map with its open sections, and what stands in them, the latest set first. `map` null: none is published, and `boulders` is empty. Units are the floor's own, x right, y down; `outline` and a section's `points` can be null (listed, not drawn). `thickness` is `thin` or `thick` and left out for a normal wall; `climbing` (climbing walls), `mats` and `stairs` (`x`, `y` the middle, `turn` in degrees clockwise) are left out where there are none. All four are only drawn: a tap on them is a tap on what lies below, and a `place` may lie on them. `place` is `{ x, y }` or null; it can lie outside its section after the map was drawn anew, then draw no dot. 404 as above. |
| `GET /api/v1/gyms/{g}/sections/{s}/boulders?archived=` | any signed-in account | none | `{ id, name, isClosed, hasArchive, levels, boulders, mayAdd, mayManage, lastReset: { at, boulders }\|null }`: the boulders there now, the latest set first and those without a day last; with `archived=true` those that stood there before. `boulders`: `[{ id, name, grade, holdColor, setOn, rule, isTakenDown, myBest, tags, level, place }]`; beside them `levels` (see *A gym's own grades*). `tags` is `{ styles, holdTypes, votedStyles: [{ name, count }], votedHoldTypes: [{ name, count }] }`: by name what the gym says, and what climbers voted beside it, the most named first, never who. |
| `GET /api/v1/gyms/{g}/sections/{s}/grade-disputes` | any signed-in account | none | `{ disputes: [{ boulderId, lap, grade }] }`, as under *Marks on disputed grades*, for the boulders the route above lists for the same caller, standing and archived. This is the route for a section; `GET /api/v1/walls/{w}/grade-disputes` is for walls. 404 as above. |
| `GET /api/v1/gyms/{g}/sections/closed` | the gym's admins and moderators | none | `[{ id, name }]`: the closed sections, by name. |
| `GET /api/v1/gyms/{g}/sections/{s}/boulders/similar?grade=&holdColor=&levelId=` | any signed-in account | none | `boulders` in the list's shape: those there now of that colour and at most one grade away (a grade in between counts from both its neighbours), to look at before adding the same one twice. Empty for a grade or colour that is not known. |
| `POST /api/v1/gyms/{g}/sections/{s}/boulders` | who may add (`mayAdd`) | `{ clientRequestId?, grade?, levelId?, holdColor, name?, setOn?, rule?, styles?, holdTypes?, place? }` | the boulder, in the list's shape |
| `POST /api/v1/gyms/{g}/sections` | the gym's admins and moderators | `{ name }` | `{ id, name }` |
| `PUT /api/v1/gyms/{g}/sections/{s}` | the gym's admins and moderators | `{ name }` | 204 |
| `POST /api/v1/gyms/{g}/sections/{s}/close`, `.../open` | the gym's admins and moderators | none | 204 |
| `POST /api/v1/gyms/{g}/sections/{s}/reset` | the gym's admins and moderators | none | `{ archived }`: every boulder there went to the archive. |
| `POST /api/v1/gyms/{g}/sections/{s}/undo-reset` | the gym's admins and moderators | `{ at }` | `{ broughtBack, left }`; `left` did not fit. `at` is `lastReset.at`, sent back exactly as it was answered. |
| `GET /api/v1/gyms/requests` | any signed-in account | none | `{ requests: [request] }`: the caller's own suggestions of a gym, newest first. A server older than these three routes answers 404. |
| `POST /api/v1/gyms/requests` | any signed-in account | `{ name, address, website?, relation: "Climber"\|"Staff"\|"Operator", reason }` | 201 `request`: `{ id, name, address, website, relation, reason, status: "Pending"\|"Approved"\|"Declined"\|"Withdrawn", createdAt, answer, gymId }`. At most 3 a day, those taken back included (400). 403 `terms_not_accepted` before the agreement to the community rules. |
| `DELETE /api/v1/gyms/requests/{id}` | the person who suggested it | none | 204. 400 for a request that is not there, not the caller's or no longer waiting. |
| `GET /api/v1/gyms/claims` | any signed-in account | none | `{ claims: [claim] }`: the caller's own claims on a gym (a request to maintain it), newest first. A server older than these three routes answers 404. |
| `POST /api/v1/gyms/{g}/claims` | any signed-in account | `{ relation: "Climber"\|"Staff"\|"Operator", reason }` | 201 `claim`: `{ id, gymId, gymName, relation, reason, status: "Pending"\|"Approved"\|"Declined"\|"Withdrawn", createdAt, answer }`. An app admin decides; an approval makes the person an admin of the gym (or hands it over). 400 for a missing or too long reason (1000), a gym the caller maintains already, a claim on this gym that waits, past 3 a day (taken back included); 400 "Gym not found." for a gym that is missing or hidden. 403 `terms_not_accepted` before the agreement to the community rules. |
| `DELETE /api/v1/gyms/claims/{id}` | the person who claimed | none | 204. 400 for a claim that is not there, not the caller's or no longer waiting. |

**Sections.** A section is a part of a gym with the boulders the gym set there; it is no wall and has no photo. Everybody signed in reads the sections of a gym that is not hidden, the gym's admins and moderators always; without an account their standing boulders are read through the `visitor` routes, with nobody's name.

- `holdColor` is a key of the hold palette or `several` for a boulder of more than one colour; `grade` is a Font grade, shown in the profile's scale. Both can be null.
- `myBest` is the caller's own best result there, `Attempt`, `Send` or `Flash`, or null. The routes name nobody: not who added a boulder and not who climbed it.
- A boulder that was taken down is answered (`isTakenDown` true) only to the gym's people and to whoever added it.
- Neither list has a limit today. A later server may answer only the newest boulders of an archive.
- A closed section is not in the list, and only the gym's admins and moderators read it and its boulders (`isClosed` true); an app admin may read them by id too, to judge reports, and finds them in no list. Everybody else gets the 404. The team finds it in `sections/closed`. One's own clips, votes, messages, comments and logs there can still be deleted. A caller's own climbs there stay, under the section's name.
- **What the app offers** comes from this answer: `mayAdd` for adding a boulder; `mayManage` for renaming, closing, opening, resetting and adding sections and for the closed ones; `lastReset` for undoing a reset (null when there is none, it is more than 7 days old, the section is closed or the caller does not run the gym). A server older than the write routes sends none of `mayAdd`, `mayManage` and `lastReset` and answers 404 on them: offer nothing.
- **Adding** takes `grade` (a Font or V grade) and `holdColor`; `name`, `setOn` (not in the future) and `rule` are optional. The same `clientRequestId` from the same user answers the boulder already added and adds none, also when two sends arrive at once (a 409 if the first is still running after a few seconds: retry). The empty id, or one used for another write, is a 400. A day's limit and a section's limit apply, as on the web (400).
- **The place on the map** (contract 1.10.0). `place` is `{ x, y }` in the units of the section's floor in `GET .../map`, or null, in the list, on the boulder's page and in what the writes answer. Adding and changing take it from whoever may add or change the boulder. It must lie inside the section as the published map draws it, else 400 `Please tap inside the section.`; so offer it only where the map has `points` for the section. One without both `x` and `y` is a 400 too. In a change, `place` left out or null stays as it is, and `clearPlace: true` takes the boulder off the map. So send `place` in a change only when the person moved it: the old one sent back is a 400 once a new map no longer holds it, also where only the name changes, and undoes a place somebody else set meanwhile. An answer without the field `place` is from an older server, which ignores it in a body: offer nothing.
- **Refusals of the writes** are `{ message }`: 400 with the reason, 403 without the role (with `code` `terms-not-accepted` before the agreement to the community rules), 404 as for reading.
- 404 for a gym that does not exist or is hidden (also for an app admin without a role there), and for a section that does not exist or is in another gym. A server older than these routes answers 404 too: for a gym that `GET /api/v1/gyms/{g}` knows, that means it has no such route.

**A gym's own grades** (contract 1.4.0). A gym can grade by levels of its own, each a name over a range of Font grades.

- While they are on, a boulder in every answer of its section (the list, its page, `similar`, the map, `day` and the `visitor` routes) has `level: { id, name, from, to, exact }`: show `name` instead of the grade. `to` is null for a top level that is open. With `exact` false nobody has said how hard it is within the level, and `grade` is only the grade the level counts as; show it nowhere as the boulder's own. While they are off, and for a boulder without a level, `level` is null.
- The section's list and a boulder's page have `levels: [{ id, name, from, to, countsAs }]`, the easiest first: the ones to offer. A page's also holds a retired one the boulder still has. Null while the gym's grades are off.
- Adding and editing take `levelId`; `grade` may then be left out. A `grade` beside it is the boulder's own and only for the people who run the gym; without it the boulder has only the level's rough grade, also where it had an exact one. So send `levelId` in a change only when the person picked a level. `similar` takes `levelId` too, with or without `grade`.
- Adding or changing with a `levelId` the gym no longer has, or one sent while its grades are off, is a 400 with `code` `grade-levels-changed`: read the section again and ask once more. Nothing is stored. `similar` ignores such a level.
- **Votes in levels.** `PUT .../grade-vote` takes `levelId`; `grade` beside it is not read. Each block of the answer has `levels: { set, votes: [{ id, name, count }], mine, below, above }`, where `set`, `mine`, `below` and `above` are `{ id, name }` or null: the block's votes once more, by level. `mine` is null for a vote given by `grade`, which stands in the block's own `mine`. The boulder's level, and one whose range holds its grade, says "felt right"; any other counts as its `countsAs`, at most two grades from the set grade or as far as the next level, whichever is further. At an open top `levels.votes` counts a vote by the level its grade fits, so a disagreement within the top level shows only in the block's own `votes`. When the gym changes its table, the open votes and `setGrade` follow.
- **An open top** (`to` null, `exact` false) says only "at least": there `setGrade` is no vote, and the climb counts the average of the climbers' votes alone. Only people with a send or a flash vote (403 otherwise) and count. No vote counts below `setGrade`; from three votes on each counts at most two grades from the middle one. So offer grades above `setGrade` there too, sent as `grade`: no level says them. `keep`, or an exact grade from the gym, ends it.
- **Hard and soft** are for the app to say: an `exact` boulder whose `grade` lies above its level's `to` is hard, below `from` soft. The same for the `grade` of `grade-disputes` is what climbers find; say that it is theirs. Never at an open top (`to` null).
- An app that knows none of this keeps working: it reads `grade`, which every boulder still has; what it adds by `grade` gets the level that fits; it votes by `grade`; an edit that sends the same grade back, or none, leaves a rough boulder rough.

### A section's boulder

The web's page of one boulder. **Device key only**, `no-store`; reads count in the key's sync bucket, writes in its write bucket. `{b}` is a boulder of one of the gym's sections. The answer is a 404 (`Boulder not found`) for one that is not there, is another gym's or a wall's, is in a hidden gym the caller has no role in, or was taken down and is neither the gym's to see nor the caller's own. A server older than these routes answers 404 too.

| Route | Body | Answer |
|---|---|---|
| `GET /api/v1/gyms/{g}/boulders/{b}` | none | `{ id, gymId, gymName, sectionId, sectionName, isSectionClosed, name, grade, holdColor, setOn, rule, isArchived, isTakenDown, addedBy, addedByMe, mayTakePart, mayModerate, shownAs, rating: { average, count, mine }, logs: [{ id, type, timestamp, timeIsWallClock, laps }], mayEdit, mayGrade, mayArchive, mayBringBack, goneBySamePerson, tags, myStyles: { styles, holdTypes }\|null, maySayStyles, level, levels, place, hiddenStyles: { styles, holdTypes }\|null }`, `tags` as in the section's list |
| `PUT /api/v1/gyms/{g}/boulders/{b}` | `{ grade?, levelId?, holdColor, name?, setOn?, rule?, styles?, holdTypes?, place?, clearPlace? }` | the boulder, in the shape of a section's list. The body is the whole boulder: `name`, `setOn` or `rule` left out is cleared, `styles` or `holdTypes` left out stays, and so does `grade` while no `levelId` is sent. The last two are for the people who run the gym. |
| `POST /api/v1/gyms/{g}/boulders/{b}/archive` | none | 204; it stands there no more |
| `POST /api/v1/gyms/{g}/boulders/{b}/bring-back` | none | 204 |
| `POST /api/v1/gyms/{g}/boulders/{b}/bring-back-all` | none | `{ broughtBack, left }` |
| `GET /api/v1/gyms/{g}/boulders/{b}/comments?limit=` | none | `{ comments: [{ id, boulderId, author: { id, name, hasAvatar, avatarSha }, text, createdAt }], total }`, newest first; `limit` 1 to 500, default 10 |
| `GET /api/v1/gyms/{g}/boulders/{b}/beta-videos` | none | the list of a wall's boulder (*Gallery and beta videos*), with `note` where others do not see the caller's own clip as expected |
| `POST /api/v1/gyms/{g}/boulders/{b}/beta-videos?clientRequestId=` | multipart, as for a wall | `{ applied, clientRequestId, result: { videoId } }` |
| `DELETE /api/v1/gyms/{g}/boulders/{b}/beta-videos/{videoId}` | none | `result: { videoId }`; own clips, any for who moderates there |
| `PUT /api/v1/gyms/{g}/boulders/{b}/styles` | `{ styles, holdTypes }`, names, at most three together | `{ tags, mine }`. The caller's whole vote, for whoever has `maySayStyles`. Empty lists take it back, also in a hidden gym, while barred or for a boulder taken down: always 200, with `tags` null where the caller does not read the boulder |
| `PUT /api/v1/gyms/{g}/boulders/{b}/styles/hidden` | `{ styles, holdTypes }`, names, both lists required | `{ tags, hidden }`. From contract 1.11.0, for the people who run the gym. What of the climbers' tags the gym does not show: the lists are **all** that is hidden from now on, so send `hiddenStyles` of the boulder's page with one more or one less; empty lists show everything again. Offer it where `hiddenStyles` is not null and `mayTakePart` is true. A hidden tag leaves `votedStyles` and `votedHoldTypes` for everybody; the votes stay. |
| `GET`, `PUT`, `DELETE /api/v1/gyms/{g}/boulders/{b}/grade-vote`, `POST .../grade-vote/decide` | as under *Grade votes* | `{ laps: [...] }`, as under *Grade votes* |

- **What the caller may do.** `mayTakePart`: log, rate, comment, add a video, vote. It is false for somebody barred from the gym, in a closed section, on a taken down boulder and before the community rules are agreed to. An archived boulder (`isArchived`) is still logged. `mayModerate`: delete anybody's comments and videos there. Reporting the boulder is offered unless it is the caller's own or taken down.
- **Changing it** is offered by this answer: `mayEdit` for `PUT`; `mayGrade` for the grade in it (another grade from anybody else is a 400 with the reason); `mayArchive` and `mayBringBack` for those two; `goneBySamePerson` above 0 for `bring-back-all`, the number it is about (the gym's people only, and it names nobody). A server older than these routes sends none of these fields and answers 404 on the routes: offer nothing. 403 `{ message }` without the role.
- **Who is named.** `addedBy` is only somebody who shares their info in gyms. `shownAs` says how others see the caller: `Named`, `MadeUp` or `LeftOut`. `logs` are the caller's own; nobody else's are in any answer. In comments and videos `author.id` and `uploadedByUserId` are set for the caller's own (and a deleted account's) only; who does not share stands under a made-up name, which may differ from one read to the next, and their videos are not listed. Blocked people are left out as on the web.
- **Playback** is `/api/v1/beta-videos/{id}`, `/thumbnail` and `/hls/`, as for a wall's clips; `thumbnailSha` is null here, use `thumbnailUrl`.
- **The same routes as for a wall's boulder** take the rest: `POST /api/v1/me/attempts` and `DELETE /api/v1/me/attempts/{id}`, `POST` and `DELETE /api/v1/me/ratings`, `POST /api/v1/me/comments` and `DELETE /api/v1/me/comments/{commentId}` (also anybody's comment for who moderates there), and `POST /api/v1/reports` (`kind` `Boulder`, `Comment` or `BetaVideo`, no `wallId`). The wall routes (`/api/v1/walls/...`) do not answer a section.
- **Limits** are the web's: 30 comments and 5 videos a person in 24 hours across all sections, unless they run the gym.
- There is no activity feed of a section's boulder, as on the web.

### Logging by grade

In a gym a climb is logged by its grade alone: no boulder, no wall. These climbs are the caller's own. Nobody else reads them; they reach other people only through what is shared today (the rating and progression a wall mate may see).

| Route | Who | Body | Answer |
|---|---|---|---|
| `GET /api/v1/gyms/{g}/ascents?page=&limit=` | the caller, their own | none | `{ ascents: [ascent], nextPage }`, newest first; paging as for the gyms. `ascent`: `{ id, gymId, grade, type: "Attempt"\|"Send"\|"Flash", loggedAt, clientRequestId, activityId, withoutGym }`. Also answered while the gym is hidden. |
| `POST /api/v1/gyms/{g}/ascents` | any signed-in account | `{ grade, type, loggedAt?, clientRequestId?, sessionId? }` | `ascent`. `grade` is a Font or V grade, stored and answered as Font (show it in the profile's scale, as a boulder's). `loggedAt` at most five minutes ahead of the server (400). The same `clientRequestId` from the same user answers the climb already saved, also when two sends arrive at once; the empty id, or one used in another gym, is a 400. |
| `DELETE /api/v1/gyms/{g}/ascents/{id}` | the caller, their own | none | 204; 404 for a climb that is not theirs or not in this gym. |
| `POST /api/v1/gyms/{g}/sessions` | any signed-in account | `{ clientRequestId? }` or none | the session, as `POST /api/v1/me/sessions` answers, with `gymId` and `gymName` set and `wallId` and `wallName` null. Ends any session still open. |
| `GET /api/v1/gyms/sessions/active` | the caller, their own | none | the live session when it is in a gym; 404 when none is open or it is on a wall. |
| `POST /api/v1/gyms/{g}/sessions/{id}/keep` | the caller, their own | none | the session; "still climbing", as `/api/v1/me/sessions/{id}/keep`. 409 once it has ended, 404 for a session that is not in this gym. |
| `POST /api/v1/gyms/{g}/sessions/{id}/finish` | the caller, their own | none | answers as `POST /api/v1/me/sessions/{id}/finish` does; 404 for a session that is not in this gym. |
| `GET /api/v1/me/gym-ascents?page=&limit=` | the caller, their own | none | `{ ascents: [ascent], nextPage }`: all their climbs, whichever gym, also those of a gym deleted since (`gymId` null) and those logged without a gym (`withoutGym` true). |
| `DELETE /api/v1/me/gym-ascents/{id}` | the caller, their own | none | 204; 404 for a climb that is not theirs. |
| `PUT /api/v1/me/gym-ascents/{id}/time` | the caller, their own | `{ at, timeIsWallClock }` | 200 with what moved (see "Moving a climb to another time" below); 400, 404 as there. |
| `GET /api/v1/me/grade-ascents?page=&limit=` | the caller, their own | none | `{ ascents: [ascent], nextPage }`: their climbs logged without a gym (`withoutGym` true), never those of a deleted gym. |
| `POST /api/v1/me/grade-ascents` | any signed-in account | `{ grade, type, loggedAt?, clientRequestId?, sessionId? }` | `ascent` with `gymId` null and `withoutGym` true; otherwise as the gym's `POST`. A `clientRequestId` used for a climb in a gym is a 400. |
| `DELETE /api/v1/me/grade-ascents/{id}` | the caller, their own | none | 204; 404 for a climb that is not theirs or was logged in a gym. |
| `POST /api/v1/me/sessions/grades` | any signed-in account | `{ clientRequestId? }` or none | the session with `place: "none"`, `wallId` and `gymId` null. Ends any session still open. |
| `GET /api/v1/gyms/{g}/day?day=2026-12-19` | any signed-in account | none | `{ day, sections: [{ id, name, boulders: [{ id, name, grade, holdColor, setOn, place, isGone, loggedThatDay, level }] }] }`: what hung in the open sections that day, for a past session. 400 for a day that is not `yyyy-MM-dd`, 404 for the same gyms as the map. |
| `POST /api/v1/me/sessions/past` | any signed-in account | `{ gymId?, startedAt, minutes, clientRequestId?, boulders?: [{ boulderId, type }] }` | `{ session, activity }`: a session that is over, in the gym or in none. `startedAt` with its offset (`Z` or `+01:00`; 400 without one), from the year 2000 on, `minutes` 10 to 720, the end at most five minutes ahead of the server (400). 404 for a gym that does not exist or is hidden. |
| `POST /api/v1/me/sessions/past/open` | any signed-in account | `{ gymId?, wallId?, startedAt, minutes, clientRequestId? }` | `{ session }` with `loggingOpenedAt` and `activityId` set: a past session as `past` makes it, on a home wall (`wallId`, one the caller is a member of), in a gym or in none, left open for logging. 400 for both `gymId` and `wallId`, for `boulders`, and while a session runs or another past session is open for logging (the message names its day); 404 for a wall the caller is no member of. |
| `GET /api/v1/me/sessions/logging` | the caller, their own | none | `{ session }`: their past session open for logging, with `activityId` (its activity: `GET /api/v1/me/activities/{id}` lists what was ticked; null while it has none); 404 when there is none. |
| `POST /api/v1/me/sessions/{id}/finish-logging` | the caller, their own | none | `{ session }` with `loggingOpenedAt` null; safe to repeat. 404 for a session that is not theirs or is still live. |
| `PUT /api/v1/me/sessions/{id}/time` | the caller, their own | `{ startedAt, minutes }` | 200 `{ session, from, held, canUndo, message }` (see "Changing the day or length of a past session" below); 400, 403, 404, 409 as there. |
| `GET /api/v1/sessions/active` | the caller, their own | none | the live session wherever it is, with `place: "wall"\|"gym"\|"none"`; 404 when none is open. |

- **One live session**, on a wall, in a gym or in no place, never in two. **The `/api/v1/me/sessions` routes always name a wall** and never answer a gym session: `active` is a 404 while the live session is in a gym or in no place, and `finish`, `keep` and `project` are a 404 for a gym session's id, so an older app build, which learns a session's id from `active` or its own start, never meets a null `wallId` and keeps working. A gym session is read, kept and finished on the gym routes above, where `wallId` and `wallName` are null. Starting a wall session, or `POST /api/v1/me/sessions/end`, still ends an open gym session. It closes by itself as a wall session does; what counts as climbing is a climb logged by grade in that gym or a tick on a boulder of one of the gym's walls. It takes no project.
- **Without a gym.** A climb logged at `/api/v1/me/grade-ascents` is in no gym: `gymId` is null and `withoutGym` true, which tells it from a climb whose gym was deleted (`gymId` null, `withoutGym` false). `/api/v1/me/gym-ascents` lists both. A session started at `/api/v1/me/sessions/grades` is in no place: it is the one live session, what counts as climbing is a climb logged without a gym, and it is kept and ended with `/api/v1/me/sessions/{id}/keep` and `/finish` (and by `POST /api/v1/me/sessions/end`). `GET /api/v1/me/sessions/active` never answers it (404), as it never answers a gym session; `GET /api/v1/sessions/active` answers any.
- **A past session** (`POST /api/v1/me/sessions/past`) is stored ended, from `startedAt` for `minutes`, and enters the history as a session the climber ended: it is linked to the activity it overlaps, or becomes one, and gives it its start and end (`timeSource: "LiveSession"`), so Apple Health matches it as a workout. Send the real instant with the phone's offset, never a local time as UTC. It may cross midnight. It ends nothing: a live session stays open. The same `clientRequestId` answers the session already added, also when two sends arrive at once; one used for another session is a 400. Its climbs are logged with `sessionId` on the gym's `POST …/ascents` (a session in that gym) or on `POST /api/v1/me/grade-ascents` (a session in no gym): each is stored at the session's start, or at a `loggedAt` inside the session (400 outside it), and belongs to the session's activity. `sessionId` is a 404 for a session that is not the caller's, is still live or is in another place.
- **Boulders of a past session.** `boulders` ticks boulders of the gym, `type` `Attempt`, `Send` or `Flash`. The day is the date of `startedAt` in the offset it was sent with, so send the phone's own offset. Offer what `GET …/day` answers for that day: a boulder hung then when it is no draft, not taken down, set on that day or before (or with no set day) and not archived before the day began (in the caller's zone). 400, and nothing stored, for boulders without `gymId`, the same boulder twice, more than 100, a missing `boulderId`, another `type`, or a boulder that did not hang in an open section of this gym that day. 403 for a caller who may not take part (barred, or the community rules not agreed to). Session and logs are saved together or not at all, each log at the session's start and in its activity. A boulder already sent or flashed that day is left out without an error, and so is an `Attempt` on one with any log of that day. A flash is taken also after an earlier try. A replay of `clientRequestId` answers the first session and logs nothing more.
- **A past session open for logging** (`past/open`). One per person at a time; it is stored ended, with its own day and length, and stays open until `finish-logging`, also for days: nothing closes it by itself. While it is open, no live session starts: `POST /api/v1/me/sessions` answers 409, the gym and no-place starts 400, each with "You are still logging Saturday 19 December. Finish it on the website or in the newest app first." A climb logged without its id is never refused for it: it is a climb of its own time (also from an offline queue), only no live session starts by itself. Climbs go into it when they name it: `pastSessionId` on `POST /api/v1/me/attempts` (a boulder of its wall, or of its gym that hung that day, archived since or not; 400 for another boulder, 400 together with `timestamp`, 404 for a session that is not one of the caller's ended sessions), `sessionId` on the gym's `POST …/ascents` and on `POST /api/v1/me/grade-ascents` as above. A tick gets the session's start plus the time since it was opened, held inside the session, and is always after the tick before it (a millisecond later once the time has run past the session's end), so two `Attempt`s are two and keep their order. A tick that names it after `finish-logging` is still taken, at its end. Opening one that overlaps an own session of the same place joins that session, also the one already open (a retry, or a second device opening the same day): one added afterwards grows to cover both, a recorded one keeps its times. Nobody is told about it: no push, no feed of "climbing now". An older server answers `past/open` and `logging` with 404 and ignores `pastSessionId` (the tick would be a climb of now): send `pastSessionId` only for a session `past/open` answered, and on its 404 fall back to `past` with `boulders`.
- **Stats.** A send or a flash counts in the rating, each one on its own (two sends of 6B are two climbs). Every climb is part of an activity, counted in `boulderCount` and listed in the activity's and the day's boulders as one row per grade. Apple Health times attach to that activity as to any other. There is no gym leaderboard.
- **Counting twice.** `syncedFromTopLogger` on a gym is true when it is linked to a TopLogger gym the caller has imported climbs from. Nothing removes the double: tell people that a climb they log here again by grade is counted beside the imported one.
- **Moving a climb to another time.** `PUT /api/v1/me/attempts/{id}/time` (any personal key) and `PUT /api/v1/me/gym-ascents/{id}/time` (a key that may log) move one of the caller's own climbs: `{ at, timeIsWallClock }`, `at` an instant, or with `timeIsWallClock` a picked clock time in the profile's zone whose offset is ignored (a tick keeps it as picked, as a climb added afterwards does; a climb by grade stores the instant). Refused with 400: a time more than a minute after now, before 2000, or a day on which the boulder did not hang (a gym's: as for a past session; a wall's: also not before it was made); 404 for a climb that is not the caller's or a boulder they can no longer see; 409 "The climb changed meanwhile. Please try again." when the move lost to another change of the same climb or entry three times in a row (nothing written). At its new time it joins, in this order: the caller's ended session at the same place whose window holds the time (`sessionId` in the answer), an entry whose span holds the time, the entry grouping finds (same day, within 4 h), or a new entry; no session is made up. The entry it left is removed with its sessions when nothing is left in it (climbs, by grade, hangboard, pull-ups, imports) and nobody put anything in by hand (a typed length, Health data, effort, a rating, a session added afterwards, one still running or open for logging); its times are not shrunk when climbs remain. Answer `{ logId, from, fromIsWallClock, to, toIsWallClock, activityId, sessionId, oldRemoved, message }`; Undo is the same `PUT` with `from` and `fromIsWallClock` as `at` and `timeIsWallClock`. `message` says what moved in its first sentence and, when `oldRemoved`, that the entry left empty is removed and Undo does not bring it back. No push is sent, also not "first send". An older server answers both routes with 404 or 405: hide the action there.
- **Changing the day or length of a past session.** `PUT /api/v1/me/sessions/{id}/time` (a key that may log) moves one of the caller's sessions added afterwards (`past`, `past/open`, also while it is open for logging) to `{ startedAt, minutes }`, `startedAt` with its offset and `minutes` 10 to 720 as for `past`. Its climbs move with it, each keeping its distance from the start; one that would fall after a shorter end is held at the end, in its order, a millisecond apart. The entry follows: its start, end and last climb, and its length when one was typed. Refused with 400, before anything moves: a session recorded live ("Only a session added afterwards can change its day or length."), an entry whose times come from Apple Health, an entry that holds more than this session (a second session, hangboard, pull-ups, imports, a climb at another place or outside the session's window: "This entry holds more than this session."), a time in the future or before 2000 (the messages of `past`), an own session at the same place that overlaps the new time ("You already have a session at <place> then."; one at another place is allowed), and a ticked boulder that did not hang on the new day (a gym's: as for a past session; a wall's: not before it was made; "2 of your climbs are on boulders that were not there on Fri 18 Dec."). 403 for a gym session with a tick in a section closed since ("A climb of this session is in Slab, which is closed now. Nothing was changed."), or in a gym the caller may not climb in now ("You can't add anything here right now."), nothing written; 404 for a session that is not the caller's or is still live; 409 "The session changed meanwhile. Please try again." when the change lost to another change of the same entry three times in a row (nothing written). Answer `{ session, from: { startedAt, minutes }, held, canUndo, message }`: `held` counts the climbs now at the end, `message` says where it moved ("Moved to Fri 18 Dec, 10:00 – 11:30.") and, when climbs were held, how many. Undo is the same `PUT` with `from`, offered only when `canUndo` (nothing held: otherwise it would not put them back). No push is sent. An older server answers 404 or 405: hide the action there.
- **A hidden gym** takes no climbs and no session (404), its maintainers included; what was logged before stays in the list and in the stats. A deleted gym is `Gym not found` everywhere, and its climbs stay with their people (names and grades, no links): `/api/v1/me/gym-ascents` lists and deletes them.
- Deleting the account deletes the climbs; merging two accounts moves them.

- **Roles reach the walls.** A gym admin is an admin of each of the gym's walls and a gym moderator a moderator, with no member row on the wall: the wall routes above answer them as they answer the wall's own admins and moderators. A role on a wall gives nothing in the gym.
- **A gym's wall is public** while the server has public walls switched on, whatever its own setting says, and cannot be made private while it belongs to the gym: `GET /api/v1/walls/{w}/public` answers `available: false` for it and `PUT` with `{ isPublic: false }` is a 400. A home wall (no gym) is as before.
- **App admins** hand a gym over to another account, hide it and delete it; these have no device route yet. Reporting a gym comes with the web pages.

### A gym's setting plan

From contract 1.6.0. Device key only; reads count in the key's sync bucket, writes in its write bucket. Every section card of the gym also carries `nextReset` (`YYYY-MM-DD` or null). Days are `YYYY-MM-DD`, times of day `HH:mm:ss`.

| Route | Who | Body | Answer |
| --- | --- | --- | --- |
| `GET /api/v1/gyms/{g}/setting-plan` | who reads the gym | none | `{ timeZoneId, usualFinishBy, runs, today, sections: [{ sectionId, name, day, ownFinishBy, finishBy, resetToday, boulders, suggestion }] }`, the open sections by name. `timeZoneId` is null while no date was ever set. `suggestion` is `{ day, weeks }` or null, and is only given to who runs the gym, for a section without a date. |
| `PUT /api/v1/gyms/{g}/setting-plan` | admin, moderator | `{ sectionIds, day, finishBy?, timeZone? }` | `{ needsNewDay }`: the ids of other sections whose date the new zone would have put in the past, and which was taken off. `timeZone` is an IANA name; send it only when somebody chose it or the gym has none. A first date without one is a 400. |
| `POST /api/v1/gyms/{g}/setting-plan/clear` | admin, moderator | `{ sectionIds }` | 204, the dates are taken off. |
| `PUT /api/v1/gyms/{g}/setting-plan/usual-finish` | admin, moderator | `{ finishBy }` (null for the default) | 204. |

A refusal is `{ message }`: 400 for a missing `sectionIds` or `day`, a day that is not allowed or a time zone the server does not know; 403 without the role, also for a section that is not the gym's; 404 for a gym the caller does not read (`GET`).

At 05:00 gym time on `day` the section is reset. `day` must be after today; today is only accepted before 05:00 for a section whose date is already today.

## Needs your attention

What waits for the signed-in person's answer (contract 1.24.0). Device key only, `no-store`, the key's sync limit. Entries are worked out from what is stored on every call: nothing is marked as read, and an entry goes away for everybody once somebody has dealt with it.

| Route | Answers |
| --- | --- |
| `GET /api/v1/me/attention` | `{ count, entries, moreReports }` |
| `GET /api/v1/me/attention/count` | `{ count }`, for a badge; cheaper than the list |

An entry is `{ kind, group, id, title, text, detail, time, path, wallId, gymId, grade, answers, website, email, emailConfirmed }`. At most 200 reports are listed, the oldest first; `moreReports` says how many more wait, and `count` includes them. A hold product has no answers: what it would become is only seen on its page.

The device key of an app administrator reads the administrator's entries too, because the app shows this page. Keys with a narrow scope are refused.

- `kind`: `Report`, `AccessRequest`, `GymSuggestion`, `WallRequest`, `GymClaim`, `WallUpdate`, `DisputedGrade`, `HoldProduct`, `TrainingPhotos`, `NewGym`. `group`: `Reports`, `PeopleAsking`, `WallsAndBoulders`, `Approvals`, `NewGyms`. The list comes in that order, the longest waiting first. Skip a kind you don't know.
- `email` and `emailConfirmed` (contract 1.28.0) are set only for an `AccessRequest` whose person was told that the admins see their address; otherwise `null` and `false`.
- `path` is the website page that shows the entry. `grade` (`{ lap, setGrade, moveTo }`, Font) is set for a disputed grade.
- `answers` names what the website offers on the entry. These two routes only read: answer a request to join and a disputed grade with their own routes where the app has them, and open `path` for the rest.

## Rules

- **Who gets in.** The `/api/v1/me` write routes use the `DeviceApiKey` policy and answer any other caller 404. The sync routes use the `WallSync` policy and the `DenyApiKeyPrincipalsExceptDevices()` filter. Both admit a device key and refuse every other key with the same bare 404 as before: a plain personal key, a wall key, a kiosk key or an installation key. The `/api/v1/me` routes (walls, changes, mine) use the `DeviceApiKey` policy, so a browser cookie does not work there either.
- **What it sees.** The grant is unchanged. `FeedAccessGate`, `DocumentAudienceGate`, `AssetAccessGate` and `MineAccessGate` decide for the key's owner exactly as for that owner's cookie: the walls they belong to, their role's audiences (drafts only for setters), a share token as in the browser. A wall they cannot see answers 403 on the document and feed routes and 404 on the image and manifest routes.
- **Kiosk and visitor links.** These are unchanged. Both are cookie sessions, and a request authenticated by a key is never a kiosk.
- **Rate limits.** The feed's per-address token bucket covers the wall catch-up, the stream and the three `/api/v1/me` routes, whoever the caller is. The boulder log counts in the device key's own sync bucket. A caller with no credential (a share-token reader, the demo's included) counts in a per-address bucket on `/docs`, `/d/` and `/a/` (2000 at once, then 10 a second; 429 with `Retry-After: 1` beyond it). A signed-in person, a kiosk tablet and a visitor are not counted there.
- **Revocation.** A revoked key is refused on its next request. An open stream ends within its 5-minute lifetime, and the reconnect is refused.
- **Never open to a device key.** `/api/offline/*`, Blazor pages, the browser's gallery byte route (`/media/…`; the app reads gallery images as `/a/{sha}`), the panel and photo routes (the panel update and look-over routes of *Wall update* above excepted), 3D geometry, `/api/beta-videos/*` (the app has its `/api/v1` aliases), and the other `/api/me/*` routes.
