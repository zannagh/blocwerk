# 3D scan package, schema `blocwerk-scan/1`

What the companion app uploads for a wall update by iPhone scan, and how. The server checks every manifest with
`ScanManifestValidator` (`src/Blocwerk.Core/Capture/Scan/`) before it takes a byte of the package; its tests
(`test/Blocwerk.Core.Tests/Scan/`) are the reference. `scripts/scan-upload/synthetic_scan.py` builds and uploads a valid
synthetic package.

Conventions are ARKit's, unconverted: world right-handed, Y up = gravity, metres; camera x right, y up, looking down −Z.
Times are seconds on one clock for the whole package, the raw streams included. The app counts from the start of the
recording, and the clock runs on through pauses; builds up to 202612231230 sent `ARFrame.timestamp`, the time since the
iPhone started. The server takes both: times must be finite, rise within a segment and lie inside it.

## Package

```
manifest.json
video/seg0-000.mov         HEVC, 1280×720 up to 3840×2160, about 60 s per piece (.mov or .mp4)
depth/d000123.png          16-bit greyscale PNG, millimetres, 0 = no value
confidence/d000123.png     8-bit greyscale PNG, 0/1/2
mesh/arkit.ply             binary PLY, metres, ARKit world, with classification
raw/imu-gyro.csv, …        raw streams (IMU at 100 Hz, session events, mesh anchor changes)
photos/p01.heic, …         optional: photos of panels taken with the scan (HEIC or JPEG), for the update's panel pictures
```

A file name is one of these six folders and `[A-Za-z0-9_-]{1,64}` plus the folder's extension (under `raw/`, any
extension of 1–8 lowercase letters or digits except `part`; under `photos/`, `heic`, `jpg` or `jpeg` in any case, so `IMG_5230.HEIC` is taken as the iPhone names it); nothing else is taken. The server stores and hash-checks
the raw streams and does not read them.

The app writes about 370–385 MB a minute; 30 minutes are about 12 GB.

## manifest.json

| Field | Type | Rule |
|---|---|---|
| `schemaVersion` | string | `"blocwerk-scan/1"`; anything else is refused on its own |
| `scanId` | uuid | made by the app; the upload's id, reuse it to resume |
| `wallId` | uuid, optional | the server takes the wall from the URL and stores that; when sent, it must be the same |
| `synthetic` | bool, optional | default `false`; a generated test package, stored on the scan and shown as "synthetic" in the wall's scan list |
| `startedAt` | ISO 8601 | |
| `app` | `{version, build}` | version required, ≤ 64 chars |
| `device` | `{model, osVersion}` | e.g. `iPhone17,1`, `26.1` |
| `video` | `{codec, width, height, fps}` | `hevc`; 16:9 or 4:3 (to a pixel) from 1280×720 up to 3840×2160 (so 4:3 up to 2880×2160); fps 1–60 |
| `exposureLock` | `{exposureDurationSeconds, iso, whiteBalanceRed, whiteBalanceGreen, whiteBalanceBlue, lensPosition, lockedAt}` | the lock of the whole recording; duration 0–1 s, ISO > 0, gains 1–16, lens 0–1, `lockedAt` session time. Still accepted; required unless every segment has its own `exposureLock` |
| `wallBox` | `[[x,y,z] ×3]`, optional | the two floor ends of the wall and a point on its top edge, within 100 m. Older apps send it; the app now sends `referencePlane` instead |
| `referencePlane` | `{point: [x,y,z], normal: [x,y,z]}`, optional | the wall's plane: a point on it within 100 m and its normal, finite and not of zero length (any length; the server normalises it) |
| `wallBoxReach` | `{frontMeters, backMeters}`, optional | how far the wall reaches in front of and behind its plane (overhangs), each 0–20 m |
| `coverage` | `{percentGreen, patchSizeMeters, bins}`, optional | the app's coverage summary: `percentGreen` 0–100, `patchSizeMeters` > 0 and ≤ 10, `bins` an object of patch counts ≥ 0 by viewing direction: `frontal`, `fromLeft`, `fromRight`, `fromAbove`, `fromBelow`, `lookingUp` (other names are accepted; at most 32 bins, names ≤ 64 chars) |
| `segments[]` | `{id, startTime, endTime, videos[]: {file, startTime}, exposureLock?}` | 1–64, unique ids, start < end, ≤ 60 min, at least one video piece each. `exposureLock` optional: the same fields as the top-level one plus the flags `exposureLocked`, `whiteBalanceLocked`, `focusLocked` (bools, optional), checked like it |
| `frames[]` | `{t, segment, pose[16], intrinsics: {fx, fy, cx, cy}, tracking, camera?}` | every video frame, 1–120 000; `t` inside its segment and increasing; `pose` column-major camera-to-world, rigid (orthonormal, det +1, bottom row 0 0 0 1), within 100 m; intrinsics in px of the declared `video` size (focal 0.3–3 × width, fx ≈ fy within 5 %, principal point in the middle half); `tracking` `normal`, `limited` or `notAvailable`; `camera` optional `{lensPosition, iso, exposureDurationSeconds, whiteBalanceGains: [r, g, b]}`, the frame's own settings to verify the lock held (same ranges as the lock) |
| `depth[]` | `{t, segment, file, confidenceFile, width, height}` | at a lower rate than the frames, at least one, no more than there are frames; sides 1–1024 px |
| `mesh` | `{file}` | `mesh/*.ply`; required, except when `recovery.meshMissing` is `true` |
| `recovery` | `{meshMissing, …}`, optional | sent when the app finalised an interrupted recording later. With `meshMissing: true` the package may leave `mesh` out (the app saves it only at Finish); everything else is checked as usual. Other fields here are not read |
| `files[]` | `{name, bytes, sha256}` | 1–40 000 video, depth, confidence, mesh and photo files, sha256 lowercase hex; video ≤ 512 MiB, depth/confidence ≤ 2 MiB, mesh ≤ 512 MiB, photo ≤ 30 MiB; every file used by the manifest and every used file listed |
| `panelPhotos[]` | `{file, col, row}`, optional | the photos taken with the scan for the update's panel pictures, at most 20: `file` a `photos/*.heic`, `*.jpg` or `*.jpeg` listed in `files[]`, each named once (names compared without case); `col` and `row` the panel it shows ((0, 0) the wall's centre panel, columns to the right, rows downwards, each within ±100, at most one photo per panel), both sent or both left out when the app does not know the panel (it is then set on the web before processing) |
| `rawFiles[]` | `{name, bytes, sha256}`, optional | at most 64 `raw/` files, each ≤ 512 MiB; uploaded and checked like `files[]`; nothing else has to name them |
| anything else | any JSON, optional | e.g. `capture` (how the app recorded). Not read |

`files[]` and `rawFiles[]` together are at most the package limit (14 GiB by default).

The server stores the manifest **as sent** (a UTF-8 byte order mark aside): fields it does not read, at any depth, are
kept. The scan's wall is the URL's; a manifest without `wallId` is stored without one.

## Instance settings

| Setting (`Blocwerk:Scan:…` or environment) | Default | Range |
|---|---|---|
| `MaxPackageGb` / `SCAN__MAXPACKAGEGB` | 14 (GiB) | 1–1000 |
| `MaxManifestMb` / `SCAN__MAXMANIFESTMB` | 64 (MiB) | 1–256 |
| `MaxGbPerUser` / `SCAN__MAXGBPERUSER` | 45 (GiB) | 1–10000; keep it at least the package limit |
| `UserWindowDays` / `SCAN__USERWINDOWDAYS` | 30 | 1–365 |
| `MaxWaitingPerWall` / `SCAN__MAXWAITINGPERWALL` | 3 | 1–100 |
| `MinFreeDiskGb` / `SCAN__MINFREEDISKGB` | 10 (GiB) | 0 or more; anything else stops the start |
| `CreateEnabled` / `SCAN__CREATEENABLED` | false | `true` lets a wall without a 3D model process a scan as a create job (see [scan processing](scan-processing.md)); anything else keeps refusing it |

## Hosting

- Each file, or each chunk of a large one, is its own request, streamed to disk (nothing is buffered in memory or
  `/tmp`). A proxy or ingress in front must let a body of **512 MiB** through for an old client that sends a video
  piece whole (about 350 MB as the app records), 32 MiB for a chunk, and the manifest (64 MiB). It should not buffer
  request bodies. A chunk of 32 MiB takes under 5 minutes at 1 Mbit/s, so a proxy that cuts requests off after 30
  minutes is fine for chunked uploads. The server drops an upload only when it falls under 16 kB/s.
- The files stay on the volume of the capture store (`WALLIMAGE__STORAGEPATH`, `captures/scans/`). A full 30 minute scan
  is about 12 GB, and a wall may hold 3 received ones: size the volume (and its backups) for that.
- A begin needs the whole package plus the margin `SCAN__MINFREEDISKGB` (10 GiB by default) free on that volume, and
  every `PUT` needs its file, with the files streaming in beside it, plus the margin; otherwise 409 ("try again later, or
  contact the administrator"). Keep the margin above the free space at which the host acts on a full disk (a Kubernetes
  node evicts pods). **With less free than the margin plus the package, every such scan is refused: lower the margin on a
  small disk.**

## Upload

All under `/api/walls/{wallId}/scans`, JSON, `Authorization: Bearer bwk_…` (a personal API key with write access) or the
browser session. Only the wall's owner, admins and moderators, and administrators of the installation, may upload; every
wall takes scans (the former "3D scan updates" setting is gone; `PUT /api/v1/walls/{wallId}/scan-mode` still answers for
the released app but changes nothing). Wall keys, kiosk keys, share links and visitors are refused.
Per user and key (or browser session) 200 requests a second with bursts of 4000, enough for a phone sending about 20
files at a time with retries; 429 with `Retry-After: 1` beyond. The `POST`s need `Content-Type: application/json` (an
empty or `{}` body for the commit); anything else is 415.

Only the user who began a scan, or an administrator of the installation, may begin it again, send its files or commit
it (403 otherwise). Received scans are kept until processing applies them, so a wall may hold 3 received scans that are
not applied yet, and a user may commit 45 GB of scans in any 30 days over all walls (`Blocwerk:Scan:MaxWaitingPerWall`,
`MaxGbPerUser`, `UserWindowDays`). A failed scan does not count for the wall, but its bytes count for the user until it
(or its package files) is removed; an imported scan counts for neither. A begin, or a commit that would go over, is 409
until a site admin removes a waiting or failed
scan (the remove button in the wall's settings scan list). A user may have 2 uploads open at a time, a wall 4; another begin is 409 until one is committed or
removed. Free space is checked at the begin and on every `PUT` (409 when the server would run short). The files of one
scan may be sent in parallel.

| Call | Answer |
|---|---|
| `POST /` with the manifest (≤ 64 MiB; 15 minutes at 30 fps are about 13 MB) | 200 with the state; 400 with `problems[]` for an invalid manifest; 403 for a caller who may not upload, before the manifest is read; 404 for an unknown wall; 409 when the `scanId` is taken or a limit below is reached; 429 while another begin of the same user runs |
| `PUT /{scanId}/files/{name}` raw body, optional `X-Content-SHA256` | 200 with `{scanId, name, bytes, status: "received"}` for that file only; a file already received is not read again; 422 for wrong bytes or hash; 413 when longer than the manifest says |
| `PUT /{scanId}/files/{name}` one chunk, `Content-Range: bytes start-end/total` (end inclusive, total the file's size), `X-Chunk-SHA256` (the chunk's own hash, required) | 200 with `{scanId, name, bytes, receivedBytes, status: "partial"\|"received"}`; the chunk must start at the server's `receivedBytes` (409 otherwise; a chunk the server already holds is answered without being read); at most 32 MiB (413); 422 for a wrong total, a short chunk or a wrong chunk hash (the chunk is cut off again); with the last chunk the whole file's SHA-256 is checked as for a whole file, and a wrong one is 422 with the file started again from its first byte; 400 for a `Content-Range` that cannot be read or a chunk without `X-Chunk-SHA256`. A whole-file `PUT` that fails does not touch the chunks that arrived |
| `GET /{scanId}/files/{name}` | 200 with `{scanId, name, bytes, receivedBytes, status: "missing"\|"partial"\|"received"}`: where to go on with a chunked upload |
| `PUT /{scanId}/packs` raw body: a pack of small files (below) | 200 with `{scanId, received[]}`: every file of the pack the server holds, also those it held before (they are read past); 400 for an index that is not valid (a gap or overlap, a size or SHA-256 that is not the manifest's, a file twice or over 16 MiB, files over 64 MiB in all, a body of another length; nothing is kept); 404 for a file the scan does not list; 422 naming a file whose bytes do not match (the others are kept) or a body that ends early; 409 for a committed scan |
| `POST /{scanId}/commit` | 200 with status `received`; 409 with the missing files in `problems[]` |
| `GET /{scanId}` | 200 with the state |
| `DELETE /{scanId}` | site admins only: removes a received scan and its files (200); 409 for an upload still open |

The state is `{scanId, wallId, status: "uploading"|"received", stage, missing[], totalFiles, totalBytes, receivedBytes,
maxPackBytes}`; `maxPackBytes` says the server takes packs, and how large.

A **pack** carries many small files in one request, so a scan of 24 000 depth and confidence maps goes up in about a
hundred requests instead of 24 000: 8 bytes (big-endian) with the length of the index (at most 1 MiB), the index as JSON
(`[{name, offset, bytes, sha256}]`, at most 4096 files, `offset` counted from the first byte after the index, the files
back to back from 0 in index order), then the files' bytes. Each file is at most 16 MiB and all together at most
`maxPackBytes` (64 MiB). Every file is checked as a one-file upload is. A client that does not know packs sends each file
on its own as before.
After an interruption, `POST` the same manifest again and send exactly `missing[]`. A file sent whole is sent again from
its start; a file sent in chunks goes on from the `receivedBytes` that `GET /{scanId}/files/{name}` answers (chunks of a
file that a begin changed count as nothing). One video piece may be at most 512 MiB (1 GiB before chunked uploads); an
upload begun before that change with a larger piece has to be begun again as a new scan. A received scan shows on the wall's
3D capture list as "Received, waiting for processing". An upload left unfinished for the import retention period
(`ImportStagingDays`, default 3 days) is removed by the capture retention, even while retention is a dry run (it is the
server's own staging, not anybody's data); a received scan has its own rules, below.

## How long received scans are kept

| Scan | What is deleted | When |
|---|---|---|
| its update was applied or discarded | the uploaded package files | 30 days later (`RawRetentionDays`) |
| never processed, or processing failed | the whole scan (only its package files when it has a point cloud) | 14 days after it arrived or last changed (`UnprocessedRetentionDays`), and at least 3 days after the wall's admins were warned (`RetentionWarningDays`) |
| being processed, or its update is still open | nothing | |

Always kept: the point cloud (`derived/point-cloud.ply`), the wall's panel photos, zoom tiles and 3D mesh (copies
outside the scan's folder). After its package files are gone a scan cannot be processed anew.

The warning is a web push to the wall's owner and admins, sent whatever notices they opted out of, and the date in the
wall's scan list. Web push is best effort (it reaches only subscribed devices). An interrupted delete is finished by the
next sweep.

Settings are `Blocwerk:Scan:…` or `SCAN__…`; 0 days keeps for ever. **`RetentionDryRun` is `true` by default**: nothing is
deleted or announced until it is `false`. Site admins see what goes when under Administration, "Scan retention"; with
deleting on, the wall's scan list shows the date too.
