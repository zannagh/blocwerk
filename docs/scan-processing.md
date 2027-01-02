# Processing a received 3D scan: job, runner files, result

What happens after a scan package arrived (`docs/scan-package.md`): a wall admin presses **Process this scan**, the
server queues a job of kind `process-scan` in the 3D runner queue, a runner on a machine of the wall's owner runs the
scan pipeline, and one result zip comes back. The server checks the zip and opens the wall's normal update review with
it. This page is the contract between the server and the runner / pipeline. Version 1; anything not described here is
refused.

The same result zip can also be uploaded by a wall admin by hand (see "Admin routes"): it is checked the same way.

## Who may do what

| Who | May |
|---|---|
| Wall owner, wall admin, site admin | Start processing, download the job bundle, upload a result by hand, retry |
| Wall moderator | Upload scans only (not start, not upload results) |
| Runner | See "Which runner processes a scan". It reads only the files of the scan its current claim holds, can only deliver a result, and never applies an update |

### Which runner processes a scan

A scan shows the inside of a home or a gym, so only two kinds of runner ever get a wall's `process-scan` job, and only
when they advertise `process-scan` in their hello:

| Runner | Gets the wall's scans |
|---|---|
| The wall's own runner: assigned to the wall by one of its admins | Yes, first |
| An installation runner: owned by a site admin AND shared with other walls by a site admin | Only as the fallback: when no own runner of the wall that processes scans is online, not paused and idle |
| A runner shared by a user who is no site admin, even if the wall approved it | Never |
| Another user's private runner | Never |
| The deployment's own 3D runner (`RUNNERS__DEPLOYMENT__*`) | Only as the fallback, like an installation runner, and never for a wall whose admins opted out of it |
| The deployment's recognition runner (`RECOGNITION__INSTANCEKEY`) | Never |

The fallback is decided at each claim: an installation runner may claim a queued scan job only while no own runner of
that wall could take it right now. A wall's approval of a shared runner (for photo-real views) counts for nothing here.
The rule is `ScanRunnerRule` in the server.

**Self-hosting with one runner for every wall** (for example one PC with a GPU): sign in as a site admin, create a runner
under your own account (Runners page) and put its `bwr_` key only on that machine; share it with other walls (a site
admin's action); assign it to your own walls. It then processes your walls' scans as their own runner and every other
wall's scans as the fallback. Its runner client must advertise `process-scan`, and `process-scan-create` as well to take
create jobs (below).

While a scan job waits with no runner that may take it online, its line says so ("none online"), the server logs
`Scan job … waits: no runner that may process it is online` at every sweep, and after 15 minutes the scan's uploader is
told once.

**Waking the scan computer (optional, off by default).** With `RUNNERS__WAKE__ENABLED=true` and `RUNNERS__WAKE__URL` set
(token in `RUNNERS__WAKE__TOKEN`, from a secret; the URL must be https unless `RUNNERS__WAKE__ALLOWHTTP=true`, else waking
stays off and the server logs why), a waiting scan job that no runner online may take, whose wall's own
runners cannot take it either, and while no installation runner is online at all (the deployment's own runner does not
count: it keeps a scan from waking only when it serves the wall and can take the scan now), makes the server post one wake for the installation (not per job) to that URL:
`{ "action": "wake", "instance", "requestId", "reason": "process-scan", "jobs" }` with a bearer token. A 2xx accepts it;
a network error or 5xx is tried again after 30 s and 2 min (`RETRIES`, default 3 tries, `TIMEOUTSECONDS` 10 each); a
4xx is not. Only an installation runner seen within the last 30 days is woken. The job's line says "Starting the scan
computer…"; if no runner calls within `BOOTMINUTES` (10), the wake failed: a cool-down of `COOLDOWNMINUTES` (30), the
line "The scan computer did not start; trying again in … minutes.", one push to the uploader of each scan that waited
through it, a warning in the log, and
from the second failure in a row a warning for site admins on the runner overview. Once a wake this server made brought
a runner up and it has had nothing queued, claimed or running for `IDLEMINUTES` (10), the server posts
`{ "action": "release", "instance", "requestId" }` (a release that must be tried again is dropped once the runner has work
again); "nothing" counts every job and recognition job an installation runner may take or holds. It never releases a computer that was on already or a wake it did not store.
The URL appears in the server's log and traces, so a secret belongs in the token, never in the URL.
The receiver decides about power. `KINDS` (default `process-scan`) lists the waking job kinds; only scan jobs wake so far.

A wall with an active 3D model gets an **update job**: the job carries that model, and the result is placed on it. A wall
without one is refused ("The wall has no 3D model yet") unless the instance setting `Blocwerk:Scan:CreateEnabled` (`SCAN__CREATEENABLED`,
default `false`) is `true`; switch it on once a runner advertises `process-scan-create` and the import takes a create job's
result. With it on, such a wall gets a **create job** (`mode: "create"`): the job carries no model and no holds, and the runner makes the
wall's first model from the scan. A create job is a `process-scan` job, but it is offered only to a runner that also
advertises `process-scan-create`; a runner from before create jobs (only `process-scan`) never gets one, and still takes
update jobs. The queue knows a create job by its empty model id. A create job's result becomes the wall's **proposed**
model, which a person confirms before anything else is imported unless it is clear (below, "A wall's first model from a scan").

## Scan states

Stored on the scan's capture (`WallCaptureStatus`), with a line of text in its `Stage`.

| Value | State | Meaning |
|---|---|---|
| 11 | Received | The package is complete and checked; it may be processed |
| 12 | Processing queued | A job waits for a runner (or for a result uploaded by hand) |
| 13 | Processing | A runner holds the job; `Stage` says the pipeline stage |
| 14 | Importing | A result was accepted; the update is being prepared |
| 15 | Imported | The update review is open on the wall (`/walls/{wallId}/update`); a new wall's first scan goes live without it |
| 16 | Processing failed | `Stage` says why; the scan (and a result that passed the check) is kept; Retry starts again |
| 17 | Model proposed | A create job's model that needs a person waits as the wall's proposed model; confirm or discard it |

Received, queued, processing and importing scans, and a scan whose proposed model waits, count against the wall's limit
of waiting scans (`MaxWaitingPerWall`); imported and failed ones do not. While a proposal waits, no other scan of the wall
starts processing.

## The job bundle (server to runner)

The claim answers as for every kind (`kind: "process-scan"`, `bundleBytes`, `bundleSha256`); the runner downloads the
bundle with the existing `GET /api/runners/jobs/{jobId}/bundle`. It is a small zip:

```
job.json
model.json      the wall's active 3D model (the WallGeometryDocument JSON, as stored), for --wall-model; not in a create job
```

### job.json

```json
{
  "schema": "blocwerk-scan-job/1",
  "jobId": "1b0c…",
  "scanId": "6f1e…",
  "wallId": "a3d2…",
  "model": { "id": "9c4a…", "file": "model.json", "sha256": "<sha256 of model.json, lowercase hex>" },
  "photos": [ { "file": "photos/p01.heic", "name": "p01", "col": 0, "row": 0 } ],
  "requestedBy": "00000000-0000-0000-0000-000000000000",
  "requestedAt": "2026-12-05T14:03:00+00:00",
  "options": { "placement": "auto", "wallMarkers": true, "placeByMarkers": true },
  "holds": { "generation": 8, "items": [
    { "id": "5d2e…", "facet": "0", "aMm": 1234.5, "bMm": 812.0, "widthMm": 61.0, "heightMm": 44.0 } ] }
}
```

| Field | Meaning |
|---|---|
| `schema` | `blocwerk-scan-job/1` |
| `jobId`, `scanId`, `wallId` | ids (uuid strings). `scanId` is the package's `scanId` |
| `mode` | absent in an update job; `create` in a create job, which has no `model`, `options` or `holds` |
| `model` | the active model at the time of the start; the result must name the same `id` and `sha256`. Absent in a create job |
| `photos[]` | the package's panel photos chosen for the update: `file` the photo's numbered name (see "Photo names"), `name` the same without folder and extension (unique), `col`/`row` the panel ((0, 0) the centre panel, columns right, rows down). May be empty |
| `requestedBy` | always the empty id: who started the job stays on the server, where the import acts as this person. The field stays because older runners refuse a job without it; a runner must not need it |
| `options.placement` | `markers`, `holds` or `auto`; the server writes `auto`: by markers when `wallMarkers` is true and the model has sheets, by holds otherwise |
| `options.wallMarkers` | the wall's printed-markers setting |
| `options.placeByMarkers` | true when `auto` comes out as markers. For runners that do not read `placement`; they cannot place a scan by holds |
| `holds` | the wall's current `generation` and its live holds that have a position on the model (to-be-reviewed ones too, virtual ones not): `facet`, `aMm`/`bMm` in model millimetres along the facet's u/v from its origin, `widthMm`/`heightMm` or null |

Start is refused when the scan would be placed by holds and fewer than 12 of them sit on a facet of the model, or
fewer than 8 on the main wall (the reference facet and those in its plane), as the runner counts.

The photos are checked against the wall's panels when processing starts: each must be on one of the wall's live panels,
and every live panel needs a photo (the update replaces every panel's picture). A package photo may be HEIC or JPEG;
the server does not convert it. The pipeline writes each photo of the job as JPEG, `photos/<name>.jpg`, into the result.

`photos/<name>.dist` is optional: how far the scan's surface is from the photo's camera. With it a hold found in the photo goes
straight onto the wall face nearest to the surface it shows. Without it, it goes onto the first face its ray meets, which is
the wrong one where a face stands in front of the real surface. The file is `BWD1`, the columns and rows (uint16), then one
distance per cell, row by row from the top left (uint16, wall-model millimetres along the ray, 0 for no surface), all
little-endian. A file that does not have this form fails the import.

Fields not listed here may appear later; a runner ignores them.

### Photo names

The name a photo was uploaded with can say more than the picture (`Annas_room.HEIC`), so it stays on the server. The runner
knows a scan's photos by number, in the order of the manifest's `files[]` (other files not counted) and with the extension
in lower case: the first is `photos/p01.heic`. `job.json`, the file listing, the file route and the manifest the runner gets
all use these names. The stored files, the stored manifest and the server's own copy of `job.json` (`original` per photo)
keep the uploaded ones, and messages to people name those. A job started before the numbered names keeps the uploaded names
in all of these places until it ends.

To run the pipeline by hand on the package as it was uploaded, give its photos the numbered names first.

## Scan files (runner routes)

The package is not zipped again (a scan is several GB). A runner fetches the files of the scan its claim holds:

| Route | Answer |
|---|---|
| `GET /api/runners/jobs/{jobId}/scan` | JSON: `{ "scanId", "manifestBytes", "manifestSha256", "files": [ { "name", "bytes", "sha256" } ] }`, every package file (`files[]` and `rawFiles[]` of the manifest) |
| `GET /api/runners/jobs/{jobId}/scan/manifest` | `manifest.json` as uploaded, except that the photos have their numbered names (`application/json`) |
| `GET /api/runners/jobs/{jobId}/scan/files/{name}` | one file by its name in the listing (`video/seg0-000.mov`, `photos/p01.heic`, …), `application/octet-stream`. `Range: bytes=N-` and `bytes=N-M` answer `206` with `Content-Range`, so a stopped download goes on; `Accept-Ranges: bytes`; `X-Content-SHA256` carries the file's hash as the listing has it (check it over the whole file) |

The server erases where a photo (`photos/`) was taken: its GPS block and XMP, in a JPEG also comments, other text and
everything behind the picture (a motion photo's video, a gain map). Of the EXIF only the
camera, lens, exposure, time, orientation, size and colour fields stay (`ExifKeptTags`); all other fields are cleared, such
as names, free text, the program's and the computer's name, the maker's private block and the preview picture. A runner must
not count on them. Of the colour profile the texts, a screen's make and serial number and the checksum go; everything the
colours are computed with stays, so the pixels are the same. In a HEIC also go: data items that are no picture (an iPhone's
photo style data, which says how much of the picture is people), the items' names, descriptions, and boxes the picture does
not need (a motion photo's video, a maker's own), which become empty `free` boxes. Depth and gain maps in a HEIC stay, and so
do bytes in its picture data that its index names nowhere: clearing them could cost a damaged file its picture.
The file's size stays, its hash does not. The server writes only where the file's own structure says such data is, and only
when everything in it fits. Any other photo, or one that is neither JPEG nor HEIC inside,
is kept as uploaded but does not leave the server: the job fails (`410`, over) and the scan says which photo it is. For photos the listing's `sha256` therefore differs from the manifest's, and the listing counts.
Videos and raw streams go out as uploaded.

The same rules as the other job routes: `Authorization: Bearer bwr_…`, the claim token in `X-Blocwerk-Claim`; `404`
for a job that is not this runner's claim, `410` once the claim was taken away. A name that is not in the listing is
`404`. The routes answer only while the job is claimed or running. A scan has tens of thousands of small files, so these
three routes have their own rate limits (about 200 calls a second per runner and per address), far above the other job
routes'; fetch in parallel with a few connections. A listed file missing on the server fails the job (`410`, over).

A claim may run 14 hours (`RUNNERS__SCANMAXHOURS`, 1-168), plus the upload window; progress reports extend the lease as
for every kind. The scan's line follows the job ("Processing: the 3D runner is processing the scan (dense)"); a runner
that gives the job back puts the scan back to "waiting". A delivered result is imported in the background; if that is
lost in a restart, the sweep offers it again.

`POST /api/runners/scans/waiting` with `{ "scanIds": [ … ] }` (at most 100) answers `{ "waiting": [ … ] }`: those of the
scans that a job is waiting or running for, on any runner. A runner asks before it removes what an earlier job left on
its machine; when it cannot ask, it removes nothing.

The runner routes refuse an address that sent 20 unknown or revoked keys within a minute with 429 before they look a key up,
so the high limits of these routes cannot be used to drive database lookups. The file list of a running job's scan is
kept in memory for at most four scans at a time and dropped when the job ends, fails or is given back.

## The result zip (runner to server)

One zip through the existing `PUT /api/runners/jobs/{jobId}/result` (or the admin upload below). At most 2 GiB as
uploaded and 6 GiB unpacked, at most 20 000 entries. Entry names use `/`, no leading `/`, no `..`, no backslash, no
drive letter, no links. Only these names are taken:

```
result.json
poses.json                    when present, its "scanId" must be the job's scanId
job.json, model.json          optional copies of the job's bundle (a result packed by hand); checked, not stored
ortho/…                       facet-<id>.jpg per facet, facets-world.json
photos/…                      photos.json (cameras by photo name) and <name>.jpg for every photo of job.json,
                              <name> exactly as job.json's "name" (photos/p01.heic gives
                              photos/p01.jpg)
place/…                       model.json (the model as placed)
web/… or mesh/…               mesh.gltf.json, mesh-texture.jpg
viewer/…                      viewer.json, tiles, cameras, mesh
cloud/…                       point-cloud.ply (cleaned cloud, model frame, metres)
```

Folders (entries ending in `/`) are allowed and ignored. Anything else refuses the whole zip.

### result.json

```json
{
  "schema": "blocwerk-scan-result/1",
  "jobId": "1b0c…",
  "scanId": "6f1e…",
  "model": { "id": "9c4a…", "sha256": "<as in job.json>" },
  "pipelineVersion": "scan-process 0.4.1 (abc1234)",
  "files": [ { "name": "ortho/facet-3.jpg", "bytes": 1234567, "sha256": "<lowercase hex>" } ]
}
```

| Rule | Refused when |
|---|---|
| `schema` | not `blocwerk-scan-result/1` |
| `jobId`, `scanId` | not the job's (a result uploaded by hand must name the job shown on the scan) |
| `model.id`, `model.sha256` | not the job's model. In a create job's result: `model.id` is given (the model is new and has no id yet), or `model.sha256` is not the listed hash of `place/model.json` |
| `pipelineVersion` | missing or longer than 200 characters |
| `files[]` | an entry of the zip (other than `result.json`, folders and the optional bundle copies) is not listed, a listed file is not in the zip, a name is listed twice, or a size or hash does not match |
| `job.json` copy | present and not the job's (other job or scan id, or photo names other than the job's) |
| `place/model.json` | in a create job's result: not a usable first model (the rules are under "A wall's first model from a scan") |
| `model.json` copy | present and its bytes are not the job's model (SHA-256 other than `model.sha256` in job.json); in a create job's result, present at all |
| photos | the job has photos and one of them has no `photos/<name>.jpg`, or there is no `photos/photos.json` (a job without photos needs neither) |
| `placement` | present and not the shape below, or its `method` is `scan` in an update (or anything else in a create job) |

Ids (`jobId`, `scanId`, model `id`, `poses.json`'s `scanId`) are compared as uuids, so upper and lower case are the same.
`model.json` in the bundle is the wall's stored model text as-is, UTF-8 without a byte order mark; its SHA-256 is over
those bytes.

The check runs before anything is stored. A result uploaded by hand that is refused answers `422` with the reason and
changes nothing (fix it and upload again). A result refused at the import fails the job: the scan says that its result did
not pass the checks and that Retry processes it again, the reason itself is only in the log. The scan stays.

### The placement report

`placement` is optional: older runners leave it out and their results are taken as before. When given:

```json
"placement": { "method": "holds", "accuracyMm": 11.5, "grade": "good",
  "warnings": ["size-unpinned"], "tips": ["film-wall-ends"],
  "sizeVsModel": { "scale": 0.99516, "widthMm": [4980, 5004], "heightMm": [3500, 3517] } }
```

| Member | Rule |
|---|---|
| `method` | required: `holds` or `markers` in an update, `scan` in a create job |
| `grade` | required: `good`, `fair`, `poor` or `reference` (a create job's scan) |
| `accuracyMm` | a number of at least 0, or absent or null |
| `warnings`, `tips` | lists of short codes, or absent or null; information only, so they never refuse a result: blank entries are dropped, the first 20 are kept and entries over 80 characters are cut with an ellipsis. Unknown codes are kept |
| `sizeVsModel` | absent or null (not measured, or a create job), or `scale` above 0 with `widthMm` and `heightMm` each null or a pair `[stored, scan]` |

On a successful import the report is kept with the scan; a later result of the same scan replaces it, and one without a
report clears it. The wall's scan list (web, and `scans[].placement` of `GET /api/v1/walls/{w}/scan-mode`) shows it:
grade and accuracy, the warnings, up to three tips for a better scan, and the size against the stored model. The size
is information only: nothing applies it to the stored model yet.

### After the check

1. The scan goes to Importing; the zip is unpacked to a temporary folder in the capture store.
2. The import runs as the admin in `requestedBy`, through the same services as a hand-made update. It is refused, and
   the scan goes to Processing failed with the reason, when that person no longer administers the wall, the wall's
   active model is not the job's model any more ("the wall's 3D model changed; process again"), a create job's wall got
   a model meanwhile ("process the scan again to update it"), or another update of
   the wall is open ("finish or discard it, then retry"; the result is kept, and Retry imports it again without a new
   run).
3. On success the scan is Imported and the wall's update review is open (a new wall's first scan goes live by itself, see
   below). Delivering the same result again changes nothing.

### A wall's first model from a scan

The wall needs no photo before: when it has no photo, no panel and no hold, the scan's photos become its first ones and
every hold found is new. A wall with holds but no photo is refused.

A create job's result on a wall that still has no active model is not imported as an update. Its `place/model.json`
(the listed entry `model.sha256` names; also accepted as an exported row `{"Json": "…"}`) is checked: a usable wall
geometry by the same validator as an upload, `world.frameSource` `features`, no markers, and a well-formed scan report
(`quality.scan`: `unsure` pieces each with a facet whose id is new, and `edges` naming a kept facet, two-number ends, a
`kind` of `fold`, `plainSurface`, `depthJump` or `coverageEnd`, and `sure`). A model that fails is refused like any bad
result (the result is dropped).

**A clear model of a new wall goes on by itself.** The model becomes the wall's active one, with the measured angle and a segment
per surface, and the import goes on in the same run, when the report shows that nothing is in doubt: `unsure`, `edges`, `leftOut`
and `quality.checks.warnings` are there as lists and every kept surface has an edge; no unsure piece; less than 0.3 m of any
surface's edge is where the scan stops; nothing of 0.5 m² or more was left out except the floor, a mat, an underside or a plain
surface at the wall's edge; no warnings; the main surface's angle is known and rounds into 0 to 90. A surface too many can be taken
away later, but of the missing ones only an unsure piece can be added (below), so whatever may be missing asks. A person is also asked when the wall has a photo, a
hold, a boulder or a segment, another update is open, who started the processing does not administer the wall, a person was asked
about a model of this scan before, the wall was started again from this scan, or what starting again needs could not be written down.
The wall's page then tells its admins the measured angle, what plain surface was left out and which surface's angle did not fit, with
the way to start again, until the holds are checked. When its update waits in the review instead, the review says that
nobody checked the model, with the same facts, until somebody applies the update. After that no page says it.

Anything else asks a person: the model is stored as an inactive model with `Source` `scan job <jobId>`, and the scan
goes to Model proposed. The result stays with the job.

A person who may process the wall's scans can then read the proposal. The wall's own admins (its owner, its admins and its
gym's admins; not somebody who only administers the installation) decide, and either:

- **confirms** it, giving only the main surface's angle (0 to 90; default the measured tilt, rounded) and which unsure
  pieces belong to the wall (each kept one becomes a segment of its own; the others are dropped). The wall takes the
  angle, a wall without segments gets one per surface (bound to the model's segments), the model becomes active, and the
  kept result is imported as the update of that model, as after any scan. Refused (409) when the wall got another model
  meanwhile, another update is open, or the decision names another model than the one waiting; the proposal then stays;
- or **discards** it ("scan again"): the proposed model is deleted, the wall stays without one, and the scan is
  Processing failed with its result kept, so Retry proposes it again. The wall's page says that the model was dropped, not that the scan failed.

**An unsure piece can be added afterwards.** On a wall in use, the wall's own admins find the pieces of the active model's
`unsure` list that it has no surface for under Wall Settings (`/walls/{w}/pieces`). Adding one saves a derived model version
with that facet and its segment, moved by every correction made since the scan; nothing else of the model changes. It is
refused while a scan is processed, a failed scan's result waits to be brought in, or an update is open. A part the scan left out altogether cannot be added.

They do it in the app or on the web, on `/walls/{wallId}/scans/{scanId}/model`; the wall's page leads there. The web page asks
about each unsure piece: one without an answer is not left out silently, it stops the confirmation. The answers are kept over
a reload, in that tab only. When somebody else was faster, the page says what became of the model.

The update of such a first scan is applied by itself: there is no old hold to lose, and whatever its review offers can be done on
the wall afterwards. That happens only while the wall has no photo, hold or boulder (checked again under the lock every photo
and hold is saved under) and nobody has changed a choice in the review. It is tried once. Whatever stops it leaves the update
in the review, for a person to apply. The wall's page then says how many holds were found and that nobody has checked them,
until an admin or moderator says they are checked (this is the wall's look-over, also when no question is open). Who started the
processing and the wall's admins get one notice: the wall is ready, or it waits in the review, or the scan could not be put on
the wall. A photo upload that began on the empty wall and is still looking for holds when the scan goes live is refused.

While that first scan is all the wall has and nobody has set a boulder on it (a draft or an archived one counts), an admin can
start the wall again in the wall's settings ("Start this wall again"). That takes the photos, panels, holds and segments the scan
made off the wall, by the ids its update and its confirmation recorded and nothing else (a hold somebody added in the update's
check is not the scan's), retires its model and gives back the angle typed before the model was confirmed, unless the angle was
changed since or the scan was confirmed before that angle was recorded. The scan goes to Processing failed with its result kept: Retry
proposes it again, or runs it anew with other photos. Refused (409) with the reason when a photo or a
hold on the wall is not the scan's, a photo was replaced, or an update, a scan, a photo capture or an unconfirmed photo is open.

A create result whose wall got a model meanwhile is refused with the result kept, and so is one that arrives while
another scan's proposal waits. The routes are in [companion-api.md](companion-api.md) (`…/proposed-model`).

Imports run one at a time on the whole installation: a single background worker takes the delivered results in turn
(`ScanResultImportWorker`), each in its own scope. A second delivered scan waits in Importing until the first is done;
the sweep offers a result again if its import was lost (for example in a restart).

## Failing a job (runner)

The existing `POST /api/runners/jobs/{jobId}/fail` with `{ "reason", "retryable" }`. `retryable: false` for a bad scan
(too few camera positions, the wall model fits badly, a photo cannot be placed): the job ends at once and the scan says
in our own words what to do. Which sentence fits is read from the stage at the start of `reason` (`sfm:`, `poses:`, `facets:`,
`place:`, `photos:`); without a stage we know the scan says that
the runner stopped with an error. The text itself is only in the log and the runner overview. `retryable: true` for a passing
problem: at most 3 attempts. A scan that fails for good for a reason outside the scan (an error, a runner that shut down or stopped responding,
processing that took too long) also says that Retry processes it again. Where Retry cannot help it says what does: a photo that
cannot be read is taken again, a scan with a file missing on the server is uploaded again. Progress through the existing
`POST …/progress` (`stage` is shown on the scan, for example `"dense 40 %"`).

## Admin routes (wall owner, wall admin, site admin)

Browser session or a personal key with write access.

| Route | What |
|---|---|
| `POST /api/walls/{wallId}/scans/{scanId}/process` | Starts processing (body `{ "photos": [ { "file", "col", "row" } ] }`, optional: without it the manifest's `panelPhotos` with a panel are used). Also Retry for a failed scan: imports a kept result again, otherwise queues a new job. The answer does not wait for the import |
| `GET /api/v1/walls/{wallId}/scans/{scanId}/process` | What the start panel shows (`{ scanId, photos, hasActiveModel, openUpdate, blocked, jobId, runner }`), for the companion app: a linked device key only ([companion-api.md](companion-api.md)) |
| `GET /api/walls/{wallId}/scans/{scanId}/job` | The current job's bundle (the zip above), to run the pipeline by hand |
| `PUT /api/walls/{wallId}/scans/{scanId}/result` | A result zip made by hand (`Content-Type: application/zip`, raw body, at most 2 GiB), checked as above against the scan's current job. Answers `202` with `{ scanId, jobId, status, stage, refreshId }` as soon as the check passed (`status` is Importing, `refreshId` null). The import runs in the background and takes some minutes: read the scan (`GET /api/walls/{wallId}/scans/{scanId}`) until it is Imported or Processing failed. `409` before processing was started, while a runner holds the job, or once the scan is imported; `422` with the reason when the check refuses it |

Retry (`process` on a failed scan) imports the kept result again without a new run when the import failed for a reason
outside the result (another update was open, the admin's rights) and the wall's model and the chosen photos are still the
job's; otherwise it queues a new job. An imported scan is processed again the same way when the update made from it failed
or was discarded (also by itself, after a day in which nobody checked it): nothing of it is on the wall then.

A Retry and a result uploaded by hand act as the admin who presses Retry or uploads: the import runs as that person and
the job's `requestedBy` becomes them (so a job whose starter lost their rights is not a dead end). An import that stops for
any other reason fails the scan with that reason and keeps the result; a scan left Importing when the server stopped is
marked failed at the next start (and by the regular sweep), its result kept for Retry.
