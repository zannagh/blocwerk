# splat-worker

Turns a set of wall photos into a **Gaussian splat** (`wall.splat`, `wall.spz`) plus `frame.json`
(the transform into the wall's metric frame, the crop box and run statistics), so users never run
anything locally. Pipeline: COLMAP 3.9–4.x structure-from-motion (CPU SIFT) → Brush 0.3.0 training on
the GPU (wgpu: Metal on macOS, Vulkan on Linux; or gsplat on CUDA for NVIDIA hosts, `SPLAT_TRAINER=gsplat`) → optional similarity alignment to the ArUco solver's
cameras → crop → export.

It speaks the shared **Blocwerk compute job protocol v1** (`../compute-jobs-protocol.md`), like
`wall-geometry`: async jobs, polling, optional signed callbacks, bearer auth, results TTL. The protocol
machinery is the shared package `../compute-jobs-py/computejobs` (one copy for both services); this
directory only adds the `splat` kind. The app knows the worker only as **URL + API key**, so it can
run on any GPU machine: the realistic one for Blocwerk is the owner's Mac.

## API: `POST /v1/jobs/splat` (`multipart/form-data`)

| part | content |
|---|---|
| `photos` | 3–400 files (`.jpg/.jpeg/.png/.webp/.tif`), ≤ `MAX_PHOTO_MB` each. File name stem = the photo's name; to align, it must equal the geometry camera's `image` (e.g. `IMG_2770.jpg`). A stem starting with **`vf_`** (`vf_0001.jpg`, … in video order) is an **auxiliary video frame** (see below): trained on, never aligned with, not counted towards `MIN_PHOTOS`. |
| `geometry` | optional: a solved wall-geometry document (`tools/glyph/wall-geometry.schema.md`) → enables `align` and a crop box from the facets |
| `options` | optional JSON: `quality` (`draft`\|`high`\|`max`; default `high`, see **Quality profiles**), `maxSteps` (the profile's; 100–100000, overrides it), `maxImageEdge` (the profile's photo edge; 480–4096, overrides it), `matcher` (`auto`\|`exhaustive`\|`sequential`\|`pairs`; auto = `pairs` when `vf_` frames came along, else exhaustive up to 150 photos), `cropMarginMm` (400), `spz` (true), `colourMatch` (true), `cleanup` (false: the floater clean-up below, opt-in until it stops darkening the wall; needs `geometry`), `wallZones` (false: gsplat trains and exports with the wall zones, "Wall zones" below; needs `geometry`; `SPLAT_WALL_ZONES=1` turns it on for every job). Unknown keys → 422. |
| `callbackUrl` | optional (protocol) |

`202 {jobId, status}`; then `GET /v1/jobs/{id}` (status, `progress` 0..1, `stage`, `stageDetail`),
`GET /v1/jobs/{id}/files/{name}`, `DELETE /v1/jobs/{id}` (cancel: kills COLMAP/Brush too, via the
job's process group). Errors: `400` malformed form / bad file name / duplicate / refused `callbackUrl`,
`401`, `413` too many or too large photos / body, `422` undecodable or > `MAX_IMAGE_MEGAPIXELS` photo,
bad options (non-integer, out of range, NaN) or geometry (range-checked: finite numbers, ≤ 64 facets),
< 3 photos, `429` queue full, `503` Brush or COLMAP missing on the worker (`/health` says `degraded`;
details in the authenticated `GET /v1/info`).

**Stages** (`stage`, with `stageDetail` for the progress label):

| stage | progress band | detail from |
|---|---|---|
| `ingest` | 0–2 % | downscale photos to the profile's edge and video frames to its frame edge, camera grouping (photos were already made metadata-free on arrival) |
| `sfm-features` | 2–8 % | COLMAP `Processed file [i/n]` |
| `sfm-matching` | 8–22 % | COLMAP `Processing block [i/n, j/m]` (exhaustive runs in ~n/5-image blocks for granularity) or `image [i/n]` (sequential) or `pairs 250/2680` (pairs) |
| `sfm-mapping` | 22–26 % | COLMAP `Registering image #k (n)` → "9/14 images registered"; with frames, every later detail ends in "; 87/120 video frames registered" |
| `undistort` | 26–28 % | `Undistorting image [i/n]` |
| `train` | 28–95 % | Brush's step counter "step 1200/5000" (Brush prints it only to a TTY, so it runs under a pty) |
| `align` | 95–95.5 % | only with `geometry` |
| `crop`, `export` | 95.5–100 % | |

A failure names its stage and a reason the user can act on, e.g.
`sfm-mapping: only 3/14 images registered (need 7): shoot more overlap …`, `align: only 2 registered
photo(s) have a camera in the geometry document …`, `train: brush_app failed (exit code 101): <the
telling log line>`, `sfm-features: tool not found …`, `…: timed out after 14400 s`,
`sfm-matching: COLMAP exceeded the 3.9 GB memory limit …` (only once the cheapest tier was killed too).

**Result** (`result` of the finished job, also `frame.json`): `frame` = `{aligned, units, matrix`
(column-major 4×4 for three.js `Matrix4.fromArray`), `toViewer` (same, row-major: splat coordinates →
metres with X right, Y up, Z out of the wall, origin = centre of the reference facet), `toWorldMm`
(→ wall-geometry world, mm), `scaleMmPerUnit`, `crop` ([lo, hi] in the viewer frame: facet bounds ±
`cropMarginMm`), `alignment {cameras, residualMmMedian, residualMmMax, perCameraMm}`, `refinement
{method: "plane-icp", applied, reason?, before/after {medianAbsMm, points, facetOffsetMm{facet: mm}},
correction {shiftMm, rotationDeg, scale}, toWorldMm}}` (the fine alignment, `splatworker/refine.py`: a
robust rigid plane-ICP of the opaque, small splat centres onto the facets, holds and volumes trimmed
away; the app prefers its `toWorldMm` when `applied`; on The Attic it moved the splat 9 mm / 0.23° and
cut the bare-wall point-to-plane median from 8.3 to 5.9 mm) and `stats =
{photos, registeredImages, unregistered[] (photos only), videoFrames, videoFramesRegistered, sparsePoints, meanReprojErrorPx, meanTrackLength, matcher, cameraGroups,
memoryBudgetMb, trainMemoryBudgetMb, extractionThreads, matchingTier, memoryRetries[] (below),
colmapGpu (GPU name or null), colmapGpuExtraction, colmapMapper, siftDsp, siftAffineShape, vocabTreeMatching,
splatsTrained, splatCount, steps, trainingSeconds, stageSeconds{…}, alignmentResidualMm, fileBytes}`
(+ with gsplat and `GSPLAT_EVAL_EVERY`: `evalPsnr`, `evalSsim`, `evalViews`, `evalEvery`, `evalWallPsnr`, `evalWallSsim`; with zones `zones`).
`frame.json` only (not in `result`), when aligned and video frames registered: `videoCameras [{image, width, height,
K, dist, R, t}]`, the registered frames' poses from the same SfM run in the wall-geometry world (mm), shaped like the
geometry document's `cameras` (`splatworker/video_cameras.py`; the app's coverage report checks the video on them).
Files: `wall.splat` (antimatter15, 32 B/splat, sorted by importance), `wall.spz` (Niantic v2, gzip,
SH degree 0, checked against Spark 2.2's own `writeSpz` and loaded/rendered in a Spark 2.2 viewer), `frame.json`. **The splat files stay in the
COLMAP frame of the run** (rotating SH coefficients is not worth it at degree 0 and the transform is
one matrix); apply `matrix` in the viewer. Without `geometry`: `aligned: false`, identity matrix,
crop = 1–99 % bounds of the splats + 15 %.

**Floater clean-up** (`splatworker/cleanup.py`, CPU, numpy only, a few seconds; `options.cleanup`, OFF
by default for now, needs `geometry`). Right after align + refine + crop, every splat gets a verdict in the
wall world (gravity up). KEPT: splats in a slab of a facet (outline + 60 mm, 60 mm behind to 180 mm in
front, unless the splat sticks out of it: a hair), in the floor/mat band (the kickboard's bottom edge
−120 … +450 mm), and the room's side wall (500 mm behind a side facet's plane, past its outline too:
the window and the clock stay). REMOVED, first rule wins: `aboveWallTop` (above the highest marker
+ 100 mm, over the wall's lateral extent only), `behindWall` (behind a front-facing facet, or below the
floor), `seenThrough` (a free-space carving: 50 mm cells that ≥ 3 cameras (photos and video frames)
look through on their way to surface evidence, ending 250 mm short of it; ≥ 8 when the cell holds
evidence itself), `needle` (long thin splats away from surfaces; very long ones anywhere), `sparse`
(no surface evidence within 100 mm: evidence = cells whose compact splats' opacities sum to ≥ 1).
Thresholds: `CleanupParams`. frame.json gets `cleanup {applied, rawFile, splats, kept, removed{rule:
count}, floorMm, wallTopMm, surfaceCells, carvedCells, cameras, params}` (or `{applied: false,
reason}`; a failed clean-up keeps every splat), `stats.splatsBeforeCleanup`, and the scene before the
clean-up is exported too as **`wall.raw.spz`** (the app keeps it to revert). On The Attic (1.27 M
splats) it removed 1085 above the top, 30382 behind the wall, 6779 seen through, 621 needles and
2168 sparse (3.2 %, but most of the visible fog and lines). Standalone, on an existing scene (filters
the `.spz` byte for byte; carves with the geometry's photo cameras):
`python -m splatworker.cleanup_run --spz wall.spz --frame frame.json --geometry geometry.json --out
wall.clean.spz [--report r.json] [--set carve_min_cameras=4 …]`.

**Privacy.** Phone photos carry GPS. The photo size is checked from the header before decoding (Pillow's
decompression-bomb warning is an error here too). Each photo is decoded *while the upload streams in*, the EXIF
orientation is applied, two facts are read (35 mm focal length; an opaque hash of make/model/lens
for grouping), and the pixels are re-encoded into a fresh JPEG with no EXIF/XMP/ICC/comments. The
original bytes are never written to disk (unlike Starlette's form parser, which spools uploads to temp
files). COLMAP would otherwise read the GPS into its database as pose priors. Only results and tool
logs stay in the job directory until the TTL; nothing is forwarded anywhere.

**Auxiliary video frames (`vf_*`).** The app sends up to 120 frames of an optional walk-along video
next to the wall photos, so the splat also covers the side and below views. They are ingested like
photos but share ONE COLMAP camera (`video_<orient>_<w>x<h>`, no prior: COLMAP estimates it from the
many views). The registration minimum (50 %) counts the photos only; a frame that does not register is
dropped silently (it is not in the model, so undistort and Brush never see it) and the count is
reported in `stageDetail`. **Alignment stays photo-only**: `align` gets the registered cameras whose
stem is not `vf_*` and matches them by name to the geometry's cameras (frames have no solved camera,
and they cannot shift the similarity transform; the frames sit in the same COLMAP reconstruction, so
the one transform places them too). A geometry whose only matching camera is a frame is refused (422).

Matching (`matcher: pairs`, `frames.py`): exhaustive over 160 images is 12720 pairs, so the worker
imports an explicit pair list with `colmap matches_importer`: photo × photo exhaustive, each frame
with its next `FRAME_NEIGHBOURS` frames (sequential, no loop detection or vocabulary tree: the photos
close the loops), and every `FRAME_PHOTO_STRIDE`-th frame with every photo. 40 photos + 120 frames →
780 + 699 + 1200 = 2679 pairs. It runs in chunks of 250 pairs (one COLMAP run each, all under the
memory guard, a progress line per chunk) with the job's matching tier (below). Guided matching holds a
features × features matrix per worker and is the memory hog. Measured (M4, COLMAP 4.2, 2026-09-23;
8 real photos + 20 frames of a synthetic pan over one of them, 1800 px, ~9.5k features/image,
4 threads): the pair list (167 pairs) matched in 6.5 s at a **280 MB** peak, 146/167 pairs verified;
the same 167 pairs with guided matching exceeded the 6 GB cap (6.5 GB, even at 2 threads), and so did
`exhaustive_matcher` (378 pairs, guided) on those 28 images. Feature extraction peaked at 2.5 GB.

**Memory budget and self-tuning** (`resources.py`, `tuning.py`, `sfm.py`). At job start the worker
reads what the machine can give: macOS `sysctl hw.memsize`, `vm_stat` (free + inactive + speculative +
purgeable pages), `sysctl vm.swapusage`; Linux `/proc/meminfo` (MemTotal, MemAvailable, Swap*) and
the container's cgroup (`/sys/fs/cgroup/memory.max` + `memory.current`, page cache from `memory.stat`
counted as reclaimable; v1 `memory.limit_in_bytes`), because the worker runs in Docker. **Budget =
min(available, 60 % of total)**, at least 3 GB (never above 60 % of total), and never above
`SPLAT_MAX_MEMORY_MB` when that is set. It is the memory guard's ceiling for every COLMAP run (Brush
gets the same rule, read again when training starts) and appears in `stageDetail`
(`… ; memory budget 9.6 GB (12.1 GB available of 16.0 GB); 4 threads`) and in `tools.log`.

COLMAP is then fitted to it. Extraction threads: ~620 MB each (2.5 GB at 4). Matching, best tier that
fits 90 % of the budget, from a cost model calibrated on the real 14-photo capture (3 camera groups,
1800 px, 8.2k–13.4k features/photo; M4, COLMAP 4.2, 2026-09-23; peak = physical footprint):

| matching (exhaustive, 14 photos) | matching peak | registered | points | reproj | matching time |
|---|---|---|---|---|---|
| guided, 4 threads | **9.7 GB** | 14/14 | 9060 | 0.78 px | 93 s |
| guided, 2 threads | 6.7 GB | 14/14 | 9054 | 0.78 px | 66 s |
| guided, 1 thread | 6.2 GB | 14/14 | 9022 | 0.78 px | 104 s |
| guided, 1 thread, `max_num_matches` 2048 | 6.7 GB (the cap does not bound it) | 14/14 | 9022 | 0.78 px | 94 s |
| unguided (plain) | 150 MB | 14/14 | 4247 | 0.65 px | 7 s |
| unguided + `point_triangulator` (mapper's poses, `clear_points 0`) | 150 MB (+86 MB) | 14/14 | 4240 | 0.69 px | 7 s |
| unguided + `point_triangulator` keeping two-view tracks | 150 MB (+100 MB) | 14/14 | 12601 | 0.49 px | 7 s |
| unguided, `max_ratio 0.9` | 150 MB | 14/14 | 5647 | 0.72 px | 8 s |
| unguided, `cross_check 0` | 145 MB | 14/14 | 5294 | 0.71 px | 7 s |
| unguided, `max_ratio 0.9` + `cross_check 0` | 160 MB | 14/14 | 7300 | 0.79 px | 11 s |
| **unguided, ratio 0.9, no cross-check + two-view triangulation** | **145 MB** (+86 MB) | 14/14 | **16278** | 0.66 px | 11 s |
| unguided, CPU brute-force matcher | 3.8 GB | 14/14 | 4427 | 0.65 px | 333 s |

One guided pair of 10354 × 12382 features alone peaks at 2.0 GB (~16 B per feature pair), and COLMAP
keeps 2 matchers per thread; model: `16 B × F1 × F2 × (1.95 + 0.5 × threads)` with F1, F2 the two
largest feature counts (6.2 / 7.5 / 10.0 GB at 1 / 2 / 4 threads here). Tiers, best first: **guided
with as many threads as fit** (≤ `COLMAP_THREADS`), guided with 1 thread, then **unguided +
triangulate** (ratio 0.9, no cross-check, then `point_triangulator` on the mapper's model with
`Mapper.tri_ignore_two_view_tracks 0`). A 16 GB Mac with 12 GB free gets guided at 3 threads (est.
8.7 GB); with 4 GB free (the budget this very run got while another agent ran tests) it gets
unguided + triangulate. `stats.matchingTier` says which ran.

**Retry instead of failing.** When the memory guard kills a step, the step runs again one tier down:
matching → the next tier (the matchers skip the pairs already in the database), extraction → half
the threads (COLMAP skips images that already have features). Each step-down is logged and listed in
`stats.memoryRetries` (`{stage, reason: memory|swap, from, to}`); the job only fails when the
cheapest tier is killed too. Verified with a forced 3.9 GB budget: guided 2 threads killed at 4.0 GB
→ guided 1 thread killed at 4.2 GB → unguided + triangulate, 14/14, 16267 points.

**Swap.** The guard also watches the *system*: once swap has grown by `SPLAT_MAX_SWAP_GROWTH_MB`
(2 GB) **within 120 s** *and* the tool itself holds at least half its limit, it is killed (reason
`swap`) and the step steps down like above. It reacts to the growth rate, never to the level (macOS
keeps "swap used" high long after the pressure is gone), and not to swap another workload causes
while the tool is small: without those rules a Brush run at a steady 2.1 GB of 4.5 GB was killed at
step 4600/5000 because a .NET build made the Mac swap. `tools.log` records each run's peak and the
largest swap growth per window (`# peak memory 2488 MB (limit 4082 MB); swap +0 MB at most per 120 s`).

Feature extraction (affine shape + domain-size pooling) peaks at 2.5 GB at 4 threads.

Camera intrinsics prior: the solver's calibrated `K`/`dist` for that photo when `geometry` has it
(scaled; same aspect required), else the EXIF 35 mm focal length; photos sharing lens + orientation +
size share one COLMAP camera (RADIAL). Without either, each photo gets its own camera.

## Quality profiles (`options.quality`, `profiles.py`)

| | `draft` | `high` (default) | `max` |
|---|---|---|---|
| photos' long edge (ingest, undistort, Brush `--max-resolution`) | 1800 | 2400 | 4032 (native 24 MP main lens) |
| video frames' long edge | 1800 | 1280 | 1920 (native) |
| floor when fitting memory (then the next profile down) | 960 | 1920 | 3000 |
| steps | 5000 | 15000 | 30000 |
| `--max-splats` (fitted down to the budget, never below the floor) | ≤ 1 M (floor 250k) | ≤ 2 M (floor 800k) | ≤ 5 M (floor 2 M) |
| `--growth-stop-iter` | Brush default (15000, i.e. never) | 60 % of the steps | 50 % |
| `--growth-select-fraction` | 0.1 (default) | 0.15 | 0.2 |
| `--sh-degree` | 3 (default) | 0 | 0 |
| checkpoints (`--export-every`) | end only | every third | every third |

Video frames stay small on purpose: Brush keeps every training image resident, and a walk-along frame
has far less detail per pixel than a still, so frames are coverage (sides, below), the stills are the
sharpness. **SH degree 0** for `high`/`max` because both exports (`.splat`, `.spz`) keep only the DC
colour: higher bands cost 45 of 59 floats per splat (with gradients and two Adam moments) and let the
DC colour drift from what every view shows. Explicit
`maxSteps` / `maxImageEdge` override the profile's.

**Fitting and step-down** (`tuning.train_plans`). Brush's peak is modelled as 1.9 GB + 5.4 MB per
resident megapixel (at the edge Brush trains) + a per-splat cost, fitted to M4 runs: 14 photos at 1800 px: 2.2 GB; 173 images at 1280 px,
534k splats, SH 3: 3.38 GB (~1 MB per 1000 splats); 173 at 1800 px: killed at 3.43 GB right after
loading; `high` (2400 px, SH 0): 3.85 GB at 0.23 M splats, killed at the 5 GB limit while growing
past ~0.6–0.8 M, so ~2 MB per 1000 splats at that image size (the per-splat cost grows with the
training resolution, not with the SH degree, so SH 0 buys less than its float count suggests). For the requested
profile and each lower one the worker takes the largest photo edge (160 px steps down to the profile's
floor) at which the floor splat count fits 90 % of the budget, then raises the splat cap to what fits.
Profiles that fit nothing are skipped; when none fits, the lowest one runs at its floor and the guard
decides. When the memory guard kills Brush the next plan (profile) runs, like the matching tiers;
`stats.quality`, `qualityRequested`, `trainImageEdge`, `maxSplats`, `trainEstimateMb` and
`memoryRetries` say what happened.

**Expected time** (whole job, 53 stills + 120 video frames, COLMAP 7–10 min included):

| machine | `draft` | `high` | `max` |
|---|---|---|---|
| Apple M4, 16 GB, busy desktop (measured, see below) | ~15 min | ~67 min (SfM 14, train 52 at 4.8 steps/s; peak 5.8 GB, 1.27 M splats, 20.7 MB `.spz`; `SPLAT_MIN_MEMORY_MB=7168`) | does not fit (needs 10+ GB free) |
| RTX 4070 / 4070 Ti class (12 GB VRAM, Linux, Vulkan) | ~10 min | ~25–35 min | ~1.5–2 h, if 5 M splats fit 12 GB (else steps down to `high`) |
| RTX 4090 / L4-L40S class (24 GB) | ~8 min | ~15–20 min | ~45–60 min |

GPU rows are extrapolated from the M4 (a 4090 has ~15–20× its FP32 throughput; Brush is
rasterisation-bound, so time scales roughly with steps × training pixels × splats per pixel) and
are not measured yet; the COLMAP part is CPU-bound and does not shrink with the GPU. On a GPU host,
give the job memory to match (`SPLAT_MAX_MEMORY_MB` unset, container limit ≥ 16 GB for `max`).

## Configuration (env)

| var | default | |
|---|---|---|
| `COMPUTE_API_KEY` | unset | bearer key. **Required** to listen on anything but loopback |
| `ALLOW_OPEN_BIND` | unset | `1` = allow a non-loopback bind without a key (private networks only) |
| `COMPUTE_CALLBACK_SECRET` | unset | HMAC key for signed callbacks; unset = none (the app polls) |
| `CALLBACK_ALLOWED_HOSTS` / `CALLBACK_ALLOW_PRIVATE` | unset | callbacks go to public addresses only, plus these host names / any private address when `1` (protocol doc, SSRF guard) |
| `MAX_IMAGE_MEGAPIXELS` | 100 | photos with a bigger header size are refused |
| `HOST` / `PORT` | 127.0.0.1 / 8100 (image: 0.0.0.0) | listen address |
| `BRUSH_BIN` / `COLMAP_BIN` | `brush_app` / `colmap` | tool paths (the image and `run-native.sh` set them) |
| `MAX_PHOTOS` / `MAX_PHOTO_MB` / `MAX_REQUEST_MB` | 600 / 40 / 8192 | `413` beyond. `MAX_PHOTOS` counts every image: up to 200 photos + 300 video frames + ~15 anchors |
| `MAX_QUEUED_JOBS` | 4 | `429` beyond; ONE job runs at a time |
| `SPLAT_TIMEOUT_S` | 14400 | per job; the whole process group is killed |
| `RESULT_TTL_S` | 3600 | finished jobs + files are deleted after this; restart loses everything (re-submit on `404`) |
| `WORK_DIR`, `BRUSH_CACHE_DIR`, `INGEST_MAX_EDGE` (4096), `MIN_PHOTOS` (3) | | |
| `INGEST_JPEG_QUALITY` / `FRAME_JPEG_QUALITY` | 95 / 92 | JPEG quality (1–100) of the metadata-free copy made on arrival, and of the downscaled training images (photos and video frames) the ingest stage writes for COLMAP and Brush |
| `SPLAT_MAX_MEMORY_MB` | 0 (unset) | hard upper bound on the job's memory budget (above; unset = from the machine alone). The budget is the ceiling per tool run (COLMAP step or Brush): a watchdog polls the tool's physical footprint (process + children; libproc on macOS, `/proc` RSS + swap on Linux) every 0.25 s and kills it above; COLMAP steps then step down a tier, Brush fails the job with `train: Brush exceeded the 3.9 GB memory limit …`. On Linux COLMAP additionally gets `RLIMIT_AS` = 1.5× the budget (macOS does not enforce `RLIMIT_AS`, amd64 emulation ignores it); Brush does not (GPU drivers reserve large virtual ranges). Peaks are logged to `tools.log` / `train.log` |
| `SPLAT_MIN_MEMORY_MB` | 0 (= 3 GB) | floor of Brush's memory budget (COLMAP keeps the plain one: a raised budget would pick guided matching on 1 thread, ~10× slower on 170 images), for a machine whose "available" memory is low only because idle apps sit in it (macOS pages them out); still never above 60 % of the total, and the swap guard stays on. `high` needs ~6–6.5 GB and `max` 12+ GB for a 170-image capture (below), so a busy 16 GB Mac otherwise trains `draft` |
| `SPLAT_MAX_SWAP_GROWTH_MB` | 2048 | kill a tool (holding ≥ half its limit) once the system's swap grew by this much within 120 s (`0` = no swap check) |
| `SPLAT_TRAINER` | `brush` | `brush` (Vulkan / Metal) or `gsplat` (CUDA, `Dockerfile.cuda` sets it); see "NVIDIA hosts" below |
| `GSPLAT_PYTHON` | `python3` | the trainer Python with torch + gsplat (`Dockerfile.cuda`: `/opt/gsplat/bin/python`) |
| `SPLAT_PROFILE_OVERRIDE` | unset | a quality (`draft` … `ultra`) that replaces every request's `options.quality`; request `maxSteps` / `maxImageEdge` still apply |
| `SPLAT_VRAM_MB` | 0 (= `nvidia-smi`) | the VRAM gsplat plans with (free = total = this) |
| `COLMAP_MAX_IMAGE_SIZE` | 2400 | longest edge COLMAP's SIFT sees (`FeatureExtraction.max_image_size`, 3.9: `SiftExtraction.*`); photos are already downscaled to `maxImageEdge` first. `0` = COLMAP's default |
| `COLMAP_MAX_FEATURES` | 8192 (`Dockerfile.cuda`: 16384) | SIFT features per image, whatever the image count (raising it also raises jobs past 60 images, e.g. photos + video frames). `0` = the job's own count: 16384 up to 60 images, 8192 beyond. The default keeps a 16 GB M4 safe. A soft cap in COLMAP 4.2 (8192 still yields up to ~13.4k per photo, not from extra orientations: `max_num_orientations 1` changed nothing). Guided matching × features² × threads is what once took a 14-photo job to 25 GB; the budget now picks guided or not (above) |
| `COLMAP_MAX_MATCHES` | 8192 (`Dockerfile.cuda`: 32768) | `FeatureMatching.max_num_matches` (3.9: `SiftMatching.*`) per image pair. On the GPU it is also SiftGPU's buffer size, i.e. **how many features per image are matched at all** (more are clamped: "Clamping features"), so keep it ≥ `COLMAP_MAX_FEATURES`; the planner lowers it only to fit the VRAM |
| `FRAME_NEIGHBOURS` / `FRAME_PHOTO_STRIDE` | 6 / 4 | `pairs` matcher: each video frame is matched with its next N frames, and every Nth frame with every photo |
| `COLMAP_THREADS` | 4 | upper bound on threads for feature extraction, matching and the mapper (`0` = all cores); the budget may use fewer. Memory grows with each; raise it on a big machine for speed |
| `COLMAP_USE_GPU` | 0 (`Dockerfile.cuda`: 1) | SIFT extraction + matching on the NVIDIA GPU (needs a CUDA build of COLMAP: `Dockerfile.cuda`). Matching is then planned against the free VRAM (`nvidia-smi`), not the host budget: GPU guided → GPU unguided + triangulate → CPU unguided (if a GPU run fails); never a CPU guided tier. No GPU visible → CPU, logged. See "GPU SfM" below |
| `COLMAP_GPU_INDEX` | 0 | the CUDA device COLMAP uses (`-1` = all) |
| `COLMAP_DSP_SIFT` / `COLMAP_AFFINE_SHAPE` | 1 / 1 (`Dockerfile.cuda`: 0 / 0) | domain-size pooling / affine-covariant SIFT (`SiftExtraction.domain_size_pooling` / `estimate_affine_shape`). COLMAP extracts these on the **CPU only** (4.2 silently switches `use_gpu` off), so with either on, extraction runs on the CPU and only matching uses the GPU |
| `COLMAP_MAPPER` | `incremental` | `incremental` (`mapper`) or `global` (`global_mapper`, GLOMAP merged into COLMAP 4.x; falls back to incremental on COLMAP 3.9) |
| `COLMAP_VOCAB_TREE_IMAGES` / `COLMAP_VOCAB_TREE_PATH` | 0 / unset (`Dockerfile.cuda`: `/opt/colmap/share/vocab_tree_sift.bin`) | > 0: after the `pairs` list, every `vf_*` video frame is also matched with its N most similar images by vocabulary-tree retrieval (`vocab_tree_matcher`, loop closure for walks; pairs already matched are skipped; a failure is logged, not fatal). The tree is COLMAP's pinned faiss SIFT tree (flickr100K, 256K words, sha256-checked at build time); COLMAP 3.9 cannot read it |
| `GSPLAT_EVAL_EVERY` | 0 | gsplat only: hold out every Nth PHOTO (sorted by name: 0, N, 2N, …; `vf_*` video frames always train) and score it at the end: `stats.evalPsnr` / `evalSsim` / `evalViews`, and with a wall geometry `evalWallPsnr` / `evalWallSsim` over the pixels showing a facet. A measurement mode (the held-out views do not train), so off by default; Brush ignores it |
| `SPLAT_WALL_ZONES` | 0 | 1 = every gsplat job with a wall geometry trains with the wall zones and their recipe and exports with the zone cut (README "Wall zones"); a request opts in on its own with `options.wallZones: true`. 0 = the plain gsplat recipe and the crop box. On a 3D runner: also apply a bundle's zones.json that the job did not opt into |
| `SPLAT_WORKER_MODE` | `all` | `cpu` = the CPU half for 3D runners: `splat-prepare` + `splat-finish` only (COLMAP needed; no trainer, no GPU; `splat` answers 503). In the CUDA image also set `COLMAP_USE_GPU=0` |
| `SPLAT_MAX_RESULT_MB` | 2048 | `splat-finish`: the largest trained scene (`splat.ply` / `splat.spz`) accepted |

3D runner (`python -m splatworker.gpurunner`, below) on top of the trainer settings above:

| var | default | |
|---|---|---|
| `BWR_KEY` | (required) | the runner key `bwr_…`; read from the environment only (`--env-file runner.env`), removed from it at start, never logged; a `--key` argument is refused |
| `RUNNER_WORK_DIR` | `<tmp>/blocwerk-runner` | bundles, training, the `alive` liveness file |
| `RUNNER_MAX_QUALITY` | unset | caps what the runner claims (`draft` … `ultra`) |
| `RUNNER_UPLOAD_GZIP` | 1 | `0` = upload the slim `.ply` uncompressed (also `--no-gzip`); a server answering 415 gets it uncompressed anyway |
| `RUNNER_CHECKPOINT_EVERY` | 5000 | gsplat saves its whole state every n steps and at the end; a retry of the same job (same bundle) resumes there. `0` = off |
| `RUNNER_CHECKPOINT_DIR` | `<work dir>/checkpoints` | one directory per job id + bundle sha (~1 GB at ultra). Inside the container `/tmp` survives `docker restart`, not a recreate: mount a volume here to keep them across both |
| `RUNNER_CHECKPOINT_TTL_H` | 72 | checkpoint directories untouched for longer are removed at start (a job that succeeded, was cancelled or failed for good drops its own at once) |
| `RUNNER_STATE_DIR` | `<work dir>/state` | the pause switch (`pause.json`) and the job history (`jobs.jsonl`, the newest 200 jobs). Inside the container mount a volume here (the CUDA image has `/var/lib/splat-worker/runner-state` for it) so both survive a recreate, not only a `docker restart` |
| `RUNNER_UI_PORT` | 8190 | the local status page and pause switch (below); `0` = off. A taken port only logs a warning. Two runners on one machine: one port each |
| `RUNNER_UI_HOST` | `127.0.0.1` | where the status page listens. Only its pause switch needs a token (below): keep it on loopback. In Docker set `0.0.0.0` (the container's own interface) and publish to the host's loopback only: `-p 127.0.0.1:8190:8190` |
| `RUNNER_PREVIEWS` | `0.14,0.4` | fractions of the steps at which the splats so far are frame-checked and uploaded as a preview (ultra: 7000 and 20000; none before step 3000), when the server offers previews (`RUNNERS__PREVIEWS`). `0` = off |
| `RUNNER_TEXTURES` | 1 | `0` = never advertise the `textures` capability (below) |
| `TEXTURES_BLEND_MAX_BYTES` | 50 % of the machine's memory | the multi-view blend's budget for a wall-textures job (the wall-geometry service's own variable); advertised as `texturesMemoryMb`. `RUNNER_TEXTURES_MEMORY_FRACTION` (0.1 to 0.9) changes the 50 % |
| `RUNNER_TEXTURES_MAX_IMAGE_MP` | 200 | OpenCV's decode limit per photo of a textures job |
| `RUNNER_HOLDS` | 1 | `0` = never advertise the `detect-holds` capability (hold detection, below) |
| `RUNNER_PANELS` | 1 | `0` = never advertise the `register-panels` capability (panel registration, below; needs COLMAP) |
| `RUNNER_SPLAT_CPU` | 1 | `0` = never advertise `splat-prepare` (the CPU half's COLMAP work, below); `splat-finish` is advertised whenever the package imports |
| `RUNNER_COMPUTE_MEMORY_FRACTION` | 0.9 | a `splat-prepare` / `splat-finish` child is killed (a failure another runner may do better) when its whole process tree passes this fraction of the machine's memory; the tools inside keep their own budget (`SPLAT_MAX_MEMORY_MB`) |
| `RUNNER_KEEP_AWAKE` | 1 | Windows: keep the PC out of idle sleep while the runner runs; `0` = off (macOS: `caffeinate -i`) |
| `RUNNER_WINPTY` | 1 | Windows: give Brush a ConPTY through pywinpty (live progress); `0` = a plain pipe |

## Run natively on a Mac (the "external GPU")

Docker on macOS has **no GPU access** (Docker Desktop's Linux VM sees neither Metal nor a Vulkan
device), so on a Mac the worker runs natively; Brush then trains through Metal.

```bash
brew install colmap                                   # 4.x; any 3.9+ works
COMPUTE_API_KEY=$(openssl rand -hex 32) docker/splat-worker/run-native.sh   # 127.0.0.1:8100
```

`run-native.sh` downloads the pinned Brush release (v0.3.0, sha256-checked) into `./.bin`, creates
`./.venv` from `requirements.txt` (uv if present) and starts `python -m splatworker`. The worker drops
`COMPUTE_API_KEY` / `COMPUTE_CALLBACK_SECRET` from its environment at startup; COLMAP and Brush run with
a minimal allow-listed environment (PATH, HOME, TMPDIR, locale, `XDG_*`, `VK_*`, `WGPU_*`, `NVIDIA_*`,
`MESA_*`, …). The Docker image installs the hash-locked `requirements.lock` (`--require-hashes`;
regenerate with the command in its header after changing a pin in `requirements.txt`). Try it with
`submit.py` (stdlib-only client: submit, live progress, download):

```bash
COMPUTE_API_KEY=… docker/splat-worker/submit.py --geometry wall-geometry.json \
    --options '{"maxSteps": 5000}' --out ./result photos/*.jpg
```

Keep the Mac awake while it works (`caffeinate -i` in front of the command). Measured on an M4 /
16 GB, 14 photos at 1800 px (2026-09-23, with geometry): upload + metadata strip 1.7 s, `sfm-features`
25 s, `sfm-matching` 271 s, `sfm-mapping` 9 s, `undistort` 0.5 s, `train` 715 s for 5000 steps
(the study: 15000 steps ≈ 51 min; steps slow down as splats multiply), align/crop/export < 1 s —
17 min in all; 14/14 registered, 115k splats, `.splat` 3.7 MB / `.spz` 1.9 MB, camera alignment
residual median 19 mm.

## Run on a Linux GPU host (Docker, Vulkan)

```bash
docker build -f docker/splat-worker/Dockerfile -t blocwerk-splat-worker .   # from the repo root
docker run -d --gpus all -p 127.0.0.1:8100:8100 -e COMPUTE_API_KEY=… blocwerk-splat-worker   # NVIDIA
docker run -d --device /dev/dri -p 127.0.0.1:8100:8100 -e COMPUTE_API_KEY=… blocwerk-splat-worker  # AMD/Intel
```

Image: Ubuntu 24.04, COLMAP 3.9.1 (apt), Brush v0.3.0 (release binary, sha256-pinned), Vulkan loader +
Mesa drivers, **linux/amd64 only** (no Brush Linux arm64 build). NVIDIA needs the **NVIDIA Container
Toolkit** on the host (`nvidia-ctk runtime configure --runtime=docker`); the image sets
`NVIDIA_DRIVER_CAPABILITIES=compute,graphics,utility` because `graphics` is what mounts the driver's
Vulkan ICD. Check with `docker run --rm --gpus all --entrypoint vulkaninfo blocwerk-splat-worker --summary`
(you want your GPU listed, not only `llvmpipe`). Without a GPU, Mesa's **lavapipe** (CPU Vulkan) is
picked: it works in principle but is orders of magnitude too slow for real training.

**Verification status (2026-09-23):** the image builds, its test stage passes, and a tiny real job
(5 photos, 480 px, 100 steps) ran end to end in it on this Mac under amd64 emulation with lavapipe
(COLMAP 3.9.1 path, Brush on Vulkan: 5.5 min, 281 s of it training 100 steps). It has NOT been run on a
real NVIDIA/AMD GPU host yet.

In the Blocwerk compose file the service is `splat-worker` under the **`gpu` profile**, so the
GPU-less production box never starts it: `docker compose --profile gpu up -d splat-worker`.

## NVIDIA hosts: gsplat on CUDA (`Dockerfile.cuda`, `SPLAT_TRAINER=gsplat`)

Brush has no working NVIDIA path under WSL2 (Mesa's dzn Vulkan-on-D3D12 crashes inside NVIDIA's
driver), so NVIDIA hosts, Linux or Windows via Docker Desktop's WSL2 backend, train with
[gsplat](https://github.com/nerfstudio-project/gsplat) 1.5.3 on CUDA instead. Everything else (ingest,
COLMAP, undistort, align, crop, clean-up, export) is the same code; the Mac runner and Linux Vulkan
keep Brush (`SPLAT_TRAINER` defaults to `brush`).

```bash
docker build -f docker/splat-worker/Dockerfile.cuda -t blocwerk-splat-worker-cuda .   # repo root
docker run -d --gpus all -p 127.0.0.1:8100:8100 -e COMPUTE_API_KEY=… blocwerk-splat-worker-cuda
docker compose --profile gpu-cuda up -d --build splat-worker-cuda   # compose: http://splat-worker-cuda:8100
```

- **Image** (7.5 GB on disk, 2.6 GB compressed; 6.9 / 2.4 GB with apt COLMAP 3.9.1; the spike's devel
  image was 21 GB): Ubuntu 24.04 + COLMAP 4.2.0 built with CUDA (see "GPU SfM" below) + the worker on Python 3.12 (hash-locked, as in the Brush image), and the trainer in its
  own CPython 3.10 venv (`/opt/gsplat`, `GSPLAT_PYTHON`): torch 2.4.1+cu124 and the **prebuilt**
  `gsplat-1.5.3+pt24cu124` wheel (sha256-pinned; gsplat publishes wheels for cp310 only). No CUDA
  toolkit, no nvidia/cuda base: the wheels bring the CUDA runtime, the NVIDIA container toolkit the
  driver. triton and cuDNN's engine libraries are dropped (the trainer turns cuDNN off). Covers
  compute capability 5.0–9.0 (up to RTX 40 / Hopper); RTX 50 (sm_120) would need torch ≥ 2.7 cu128 and
  gsplat built from source in a builder stage. No `--shm-size` needed (no DataLoader workers).
- **Trainer** (`gsplat_train.py`, a subprocess, so the worker never imports torch): gsplat's
  `simple_trainer` recipe trimmed to what the worker needs. **No world-space normalisation**: poses and
  points are read from COLMAP's binary model unchanged (`colmap_model.py`), the scene scale only scales
  the position learning rate, so the `.ply` stays in the COLMAP frame that `frame.json` and the
  alignment assume; a guard (`gsplat_trainer.check_frame`, reported as `stats.frameCheck`) fails the
  job if the splats' median leaves the sparse points' box or their spread is off by 10×. Cameras must
  be pinhole: the job's `colmap image_undistorter` step already writes PINHOLE for every camera group
  (photos of different lenses/sizes and the `vf_*` video frames each keep their own camera); anything
  else is refused before training.
- **Strategy: MCMC** with `cap_max` = the profile's splat cap. It grows 5 % per refine up to the cap and
  never beyond, so VRAM is plannable (the default densify-and-prune strategy has no hard cap), and at
  a given count it scores higher than densify-and-prune (the MCMC paper's and gsplat's benchmarks).
  **SH degree 0** for every profile: the exports keep only the DC colour; baking a higher-degree
  result would drop view-dependent colour the DC was never fitted without. Loss: L1 + 0.2 D-SSIM (torch
  SSIM, no compiled fused-ssim) + MCMC's opacity/scale regularisers.
- **Wall zones** (opt-in: `SPLAT_WALL_ZONES=1` or `options.wallZones: true`, and a wall geometry; off by
  default: the owner preferred the plain result on the real wall, see "Default" below; `zones.py`,
  `zone_run.py`, `gsplat_zones.py`): plain MCMC
  samples new and relocated splats by opacity, i.e. wherever the photos are busy, and a room around a
  wall is most of every photo: on The Attic 82 % of a 6 M cap ended outside the ±400 mm crop, and what
  stayed inside grew a shell of needles and fog. Right after SfM the photos' COLMAP cameras are aligned
  to the geometry (the same fit as `align.py`) and three zones go to the trainer (`zones.json`):
  **wall** = each facet's outline + 100 mm, 60 mm behind to 250 mm in front of its plane (holds,
  volumes); **surround** = one axis-aligned, gravity-up box = facets + markers ± `cropMarginMm` (the old
  crop box), floor 150 mm below the lowest facet corner; **outside** = the rest. `ZonedMCMC` samples
  relocation and growth by opacity × zone weight: wall 1, surround 1 until it holds 10 % of the cap, outside
  0 (outside splats keep their sparse init and train, so occluders and the room stay explained instead
  of being painted into the wall). Export cuts hard to wall + surround (`frame.crop` = the box): any
  splat whose **3σ ellipsoid** pokes out of the box goes (its visible extent: centre-inside splats with
  2σ + 30 mm slack left a rim of spikes on the box faces). In the surround it drops needles (≥ 60 mm,
  ≥ 5× the middle axis), spikes on the floor band (≥ 20 mm, ≥ 3×: the streaks rimming the floor),
  **lone floaters** above the floor band (< 2 α summed over the 3×3×3 cells of 50 mm around them;
  surfaces are dense) and faint haze (α < 0.08, ≥ 40 mm). The wall slab keeps its surface (removing
  its large flat splats thinned it, the old clean-up's darkening) minus **needles that are not the
  surface** (≥ 60 mm, ≥ 5×): > 20 mm behind their facet's plane (hidden from the front, spikes from
  aside; 2.1 k of g12's 3.6 k wall needles sat 20–60 mm behind the plywood, where the opaque-facet
  penalty had pushed them), pointing off a flat facet (|cos(axis, normal)| > 0.5 within 30 mm of it),
  faint (α < 0.2) or past every facet's outline. On g12 (export only): wall needles 3562 → 835, opaque facet pixels
  99.52 → 99.42 %, held-out wall PSNR of the export −0.04 dB. `frame.json` gets a `zones`
  block (per-zone counts, removals), `stats.zones` where the trained splats ended up. Brush and jobs
  without geometry keep the plain crop. The **air** in front of a facet (past the 250 mm slab, above
  the 450 mm floor band) counts as outside: a post holding the overhang, a rope, a person are not
  trained into the box or exported (the wall behind them shows instead). What lies behind another
  facet's slab is never air (a side wall's prism in front of it ran through the main wall: 2 M of 3 M
  splats, the space right behind it included, were outside).
- **Zoned recipe** (`gsplat_trainer.ZONED_ARGS`, only with the opt-in zones; `ultra` then trains 30k steps
  up to 3 M, `profiles.zoned`): needle penalty on the longest /
  middle axis ratio beyond 6 (flat discs stay free), 10x stronger beyond 3 in the **air**
  (`--aniso-air-reg 1 --aniso-air-max 3`: the surround, and > 20 mm behind a facet; mask refreshed every
  100 steps; wall needles 3562 -> 523, held-out wall PSNR +0.35 dB raw, within the run-to-run noise), opacity regulariser 0.0005 instead of MCMC's 0.01
  (at 0.01 only 0.8 M of 3 M splats were alive at the end), a per-frame colour gain/offset for the `vf_*`
  frames (photos stay identity, so the colours are the photos'), a pose correction during the first
  `min(5000, steps/6)` steps (its gradient is costly, then frozen), D-SSIM on a random 1024 px crop
  (full-image SSIM at 12 MP cost more than the render; separable blur too), and **opaque facets**
  (`--behind-reg 1`): extra render channels (the opacity, and per facet 1 for splats more than 60 mm
  behind its plane); on the pixels whose ray hits a facet, 1 - the opacity in front of that facet is
  penalised (every 4th step, every 4th pixel; ~+2 % time). Without it plain plywood was fitted by a
  translucent slab plus huge room splats far behind the wall, which the export cuts: the wall was
  see-through (exported, 9 viewpoints: 61 % of the facet pixels at alpha >= 0.98 in g7, 99.5 % with it;
  held-out wall PSNR -0.7 dB raw, -0.1 dB after a per-image colour fit: the translucent layers had
  soaked up the photos' exposure differences). Held-out views (`GSPLAT_EVAL_EVERY`) are photos only.

**Tuning on The Attic** (353 images = 53 photos + 300 video frames, RTX 4070 Ti SUPER, 2026-09-25; held-out
= every 8th photo; "wall" = only the pixels whose ray hits a facet; full table and renders from fixed
viewpoints outside the repo):

| run | wall PSNR / SSIM | exported splats | needles in the surroundings | train |
|---|---|---|---|---|
| before: `ultra` 50k steps, 4096 px, 6 M, plain MCMC, ±400 mm crop | 21.08 / 0.781 | 1.11 M (82 % of the cap outside) | 8967 | 61 min (last night; 123 min here on a shared GPU) |
| zones, 30k, 3072 px, 3 M | 21.89 / 0.786 | 2.68 M | 0 | 36 min (shared) |
| + needle penalty, pose, frame appearance, D-SSIM crop, air = outside | 22.45 / 0.775 | 0.82 M | 0 | 20 min |
| + 4096 px (native) | 22.50 / 0.781 | 0.80 M | 0 | 21 min |
| + opacity reg 0.002 | 22.78 / 0.786 | 1.24 M | 0 | 21 min |
| **+ opacity reg 0.0005** | **23.04 / 0.785** | 1.53 M | 0 | **20 min** |
| same with a 5 M cap | 22.53 / 0.785 | 1.92 M | 0 | 28 min |
| opaque facets (`--behind-reg 1`) | 22.04 / 0.772 | 1.62 M | 0 | 22 min |
| **+ air needle penalty, 3σ box cut, wall needles not on the surface (the opt-in recipe)** | **22.39 / 0.775** | 1.62 M | 0 | **22 min** |

GLOMAP (`COLMAP_MAPPER=global`, available, not the default: the plain baseline used the incremental mapper) registered all 353 images in 7 min where
the incremental mapper took 16 (same inputs, 1.01 vs 1.03 px); GPU SIFT + guided GPU matching took 6 min.

**Default: plain gsplat** (since 2026-09-25 evening). Compared on the real wall in the app, the owner
preferred the plain `ultra` result (the first row) to the cleaned-up zoned one: better input (more photos,
videos, markers) over wall-specific training tricks. So by default: MCMC, `ultra` = 50k steps, <= 4096 px,
cap 6 M, opacity / scale regularisers 0.01, full-image D-SSIM, no zones, no opaque-facet or needle penalty, no
pose or appearance correction, export = the facets ± `cropMarginMm` (400) crop box, clean-up off, and the
incremental mapper. The zoned recipe above stays available behind `SPLAT_WALL_ZONES=1` / `options.wallZones`.
- **Memory**: gsplat needs VRAM, not host memory, so Brush's host model does not apply. The plan
  (`gsplat_trainer.plans`) fits the cap (then the edge, then the next profile down) to 90 % of the free
  VRAM (`nvidia-smi`, or `SPLAT_VRAM_MB`): 0.7 GB + 0.45 MB per 1000 splats + 160 MB per megapixel of
  the largest image (conservative: `high` measured 1.1 GB peak for 2 M splats at 2400 px where the model
  says 1.9). Host memory holds torch (~1.7 GB RSS measured) and the decoded images (a cache sized from
  the host budget; images beyond it are decoded per step), still under the RSS watchdog. A CUDA
  out-of-memory (`GSPLAT_OOM` from the script) or a watchdog kill is retried **once** at 60 % of the cap,
  75 % of the edge and no cache (`memoryRetries`), then fails with a clear message.
- **Progress**: `train` reports `loading images i/n`, then `step s/t, N splats`, then `writing splats`.

| `options.quality` → gsplat | `draft` | `high` | `max` | `ultra` |
|---|---|---|---|---|
| steps (`maxSteps` overrides) | 5000 | 15000 | 30000 | 50000 (opt-in zones: 30000) |
| photos' long edge (`maxImageEdge` overrides) / video frames | 1800 / 1800 | 2400 / 1280 | 4032 / 1920 | 4096 (the ingest cap, i.e. native) / 1920 |
| MCMC `cap_max` (fitted to VRAM, floor) | 1 M (250k) | 2 M (800k) | 5 M (2 M) | 6 M (3 M; opt-in zones: 3 M (1.5 M)) |
| growth stops at | 50 % | 60 % | 50 % | 50 % |
| SH degree | 0 | 0 | 0 | 0 |

**`ultra`** is only picked with gsplat on a GPU with ≥ 12 GB (`nvidia-smi` total); otherwise, and always
with Brush, the job trains `max` (logged in `tools.log`). The worker accepts `options.quality: "ultra"`,
but the app does not send it yet (`SplatQuality` has Draft/High/Max; it would need an `Ultra = 3`
value, `CaptureSplatDocuments.QualityName` / `NextQuality`, and the UI). Until then
`SPLAT_PROFILE_OVERRIDE=ultra` makes the worker train every request as ultra (the app's
`SPLATSERVICE__MAXSTEPS` still caps the steps).

**Measured** (RTX 4070 Ti SUPER 16 GB, Docker Desktop WSL2, South Building 48 photos, 2026-09-24):
| run (whole job through the HTTP API) | photos | steps | splats trained / kept | train | job | peak VRAM (torch / GPU total incl. ~1 GB desktop) | `.spz` |
|---|---|---|---|---|---|---|---|
| `high` | 48 × 1600 px | 15000 | 2.00 M (cap) / 1.35 M | 7.8 min | 22.6 min (COLMAP 14.6) | 1.1 GB / 2.4 GB | 21.5 MB |
| `ultra` (`SPLAT_PROFILE_OVERRIDE=ultra`, `maxSteps` 20000) | 48 × 3072 px (native) | 20000 | 5.04 M / 3.24 M | 39.7 min | 51.3 min | 3.4 GB / 4.7 GB | 51.0 MB |

Host RSS of the trainer: 1.7 GB (`high`). Both `.spz` came out in the COLMAP frame (`stats.frameCheck`:
splat median inside the sparse points' 2–98 % box, spread ratio 1.1–1.9); training the spike's own
South Building model directly gave splat p2/p50/p98 within a few cm of the sparse points' (scene
diagonal 40 units) and a median splat-to-nearest-sparse-point distance of 0.011. (With the opt-in wall zones `ultra` is 30k steps up to 3 M, see above.) A full 50k-step
`ultra` would take roughly 1.7–2 h on this card.

### GPU SfM (COLMAP with CUDA, `COLMAP_USE_GPU`)

`Dockerfile.cuda` builds COLMAP 4.2.0 (pinned commit) from source in a builder stage
(`nvidia/cuda:12.8.1-devel`, `CUDA_ARCHITECTURES` build arg, default `75-real;80-real;86-real;89-real;90`:
Turing … Hopper as SASS + PTX for newer GPUs), headless (no GUI / OpenGL / MVS / CGAL / ONNX), and copies
only the binary, `libcudart` and the vocabulary tree into the runtime stage (+0.6 GB, mostly
OpenImageIO's dependency tree). **This image therefore needs an NVIDIA GPU for COLMAP** unless
`COLMAP_USE_GPU=0`. It also has `global_mapper` (GLOMAP, merged into COLMAP 4.x): `COLMAP_MAPPER=global`.

- **Extraction** runs on the GPU (SiftGPU) unless `COLMAP_DSP_SIFT` / `COLMAP_AFFINE_SHAPE` are on:
  COLMAP 4.2 extracts covariant (DSP / affine) SIFT on the CPU only and silently turns `use_gpu` off
  (`controllers/feature_extraction.cc`), so the worker passes `use_gpu 0` itself and says so in
  `tools.log`. `max_num_features` is a soft cap on the GPU too: 16384 gave 26.6k per 3072 px photo.
- **Matching** runs on the GPU and is planned against the free VRAM (`tuning.gpu_matching_tiers`):
  SiftGPU allocates, per matcher, a `max_num_matches`² float distance matrix plus (cross-check) a
  `max_num_matches`²/8 × 4-channel table (6 B per feature pair); guided matching adds a second matcher.
  Model: 0.7 GB + 2 × 6 B × M² (measured 8.3 GB at 26.6k features, model 8.8). M = the largest image's
  feature count, capped by `COLMAP_MAX_MATCHES` (features beyond M are **not matched**: "Clamping
  features"), lowered only to fit 90 % of the free VRAM. Tiers: GPU guided → GPU unguided + triangulate
  → CPU unguided + triangulate (all threads) when a GPU run fails. Never a CPU guided tier (the Attic
  run with 16384 features planned "guided, 1 thread", est. 21.7 GB, and stalled). No RLIMIT_AS for
  CUDA runs (the driver reserves huge virtual ranges); the RSS watchdog stays. `max_num_matches` has a
  hard SiftGPU limit of 46336 (buffers < 2³¹ elements).
- **Pairs**: `pairs` (with `vf_*` frames) already matches every photo with every photo, frames with
  their next `FRAME_NEIGHBOURS`, and every `FRAME_PHOTO_STRIDE`-th frame with every photo;
  `COLMAP_VOCAB_TREE_IMAGES` adds vocabulary-tree retrieval for the frames (loop closure).

**Measured** (RTX 4070 Ti SUPER, South Building 48 photos at 2400 px, whole job through the HTTP API,
`high` with `maxSteps` 7000, `GSPLAT_EVAL_EVERY=8` = 6 held-out views, `COLMAP_THREADS=8`, 2026-09-25):

| | CPU, 8192, DSP + affine (old settings) | **GPU, 16384** (image default) | GPU, 16384 (repeat) | GPU matching, 16384, DSP + affine (CPU extraction) | GPU, 16384, `global_mapper` |
|---|---|---|---|---|---|
| features / matching / mapping | 44 s / 209 s / 40 s | **2 s / 20 s** / 70 s | 2 s / 20 s / 76 s | 63 s / 23 s / 153 s | 2 s / 20 s / 56 s |
| matching tier | guided, 8 threads (CPU) | GPU guided, ≤ 26564 features | same | GPU guided, ≤ 29038 | GPU guided |
| registered / points | 48 / 40.9k | 48 / 79.3k | 48 / 79.1k | 48 / 94.4k | 48 / 58.5k |
| reprojection error / track length | 0.72 px / 4.43 | 0.64 px / 4.62 | 0.63 px / 4.62 | 0.79 px / 4.57 | 0.64 px / 5.16 |
| splats (MCMC grows from the points) | 237k | 459k | 458k | 546k | 339k |
| held-out PSNR / SSIM | 19.90 / 0.665 | 19.85 / 0.705 | 20.34 / 0.701 | 18.26 / 0.648 | 18.96 / 0.683 |
| peak VRAM (GPU total, 1 GB desktop) | 1.9 GB (training) | 9.3 GB | | 10.9 GB | 9.3 GB |

GPU SfM is ~10× faster in matching, doubles the sparse points at a lower reprojection error; held-out
PSNR is equal within run-to-run noise (±0.5 dB between two identical runs), SSIM +0.04. DSP + affine
costs 30× the extraction time and 2× the mapping and scored worse here, so the image leaves it off.

## 3D runner and the CPU half (`splat-prepare` / `splat-finish`)

A **3D runner** trains the photo-real view on a GPU somewhere else, pulling work from the Blocwerk app
(no inbound port; docs/3d-capture.md "3D runners" for the app side). The job is split in three:

1. `splat-prepare` (this worker, CPU is enough): the all-in-one job's own ingest, COLMAP and undistort
   (`prepare.py`), then `bundle.zip` = the undistorted, metadata-free images + sparse model, `train.json`
   (the requested profile, ultra included: the runner's GPU decides) and, only when the job opted into the
   wall zones (`SPLAT_WALL_ZONES=1` / `options.wallZones`, with a wall geometry),
   `zones.json` (the wall zones the gsplat trainer focuses on, exactly as the all-in-one job writes them,
   marked `params.wallZones`; a runner ignores a zones.json without that mark unless its own
   `SPLAT_WALL_ZONES=1`, so it trains plain by default);
   `prepared.json` (camera centres of photos AND video frames, SfM stats, options, geometry, zones,
   `anchorCentres`; stays on the server); and `sparse.zip` (below). The app rebuilds the bundle with an
   allow-list before a runner sees it.
2. The runner (`gpurunner/`): hello (GPU, VRAM, trainer, CUDA, the highest quality: `ultra` only with
   gsplat on >= 12 GB), long-poll claim, resumable bundle download (Range, sha256), training through the
   worker's own `pipeline.Run.train` (gsplat fitted to the VRAM, plain or with the opted-in zones, and one
   out-of-memory retry,
   or Brush fitted to memory; `trainers.select()` / `job_profile()`), progress heartbeats (the lease), and a
   slim `.ply` upload, gzip-compressed. SIGTERM kills the trainer and hands the job back
   (`fail` with `shutdown: true` and the newest checkpoint's step, no attempt used); 404 / 410 drop the
   job (a 410 with `reason: "over"` drops its checkpoints too); a job given up on (the server out of reach
   too long) is reported as `unreachable` (no training attempt used), a bundle that stays damaged after 3
   downloads as a retryable failure of this runner; 401 exits with code 3. A runner restarted mid-job gets
   the same job back on its next claim. Every call carries the process's claim token (`X-Blocwerk-Claim`),
   so a second process with the same key cannot train the same job.
3. `splat-finish` (this worker): the runner's scene + `prepared.json` through the all-in-one job's own
   `frame_and_crop` and `export` (`finish.py`): alignment + refinement, the wall-zone cut when the runner
   trained with the zones, the clean-up over every camera, `wall.raw.spz`. Same files as `splat`
   (tests/test_roundtrip.py checks they are byte-identical).

```
# NVIDIA (the CUDA image; runner.env holds one line BWR_KEY=bwr_...); status page on the host's 127.0.0.1:8190
docker run -d --name blocwerk-runner --restart unless-stopped --stop-timeout 30 --gpus all \
  -e RUNNER_UI_HOST=0.0.0.0 -p 127.0.0.1:8190:8190 \
  -e RUNNER_STATE_DIR=/var/lib/splat-worker/runner-state -v blocwerk-runner-state:/var/lib/splat-worker/runner-state \
  --env-file runner.env blocwerk-splat-worker-cuda:local python -m splatworker.gpurunner --server https://blocwerk.app
# AMD / Intel (Brush on Vulkan)
docker run -d --name blocwerk-runner --restart unless-stopped --stop-timeout 30 --device /dev/dri \
  --env-file runner.env ghcr.io/zannagh/blocwerk-splat-worker:latest python -m splatworker.gpurunner --server https://blocwerk.app
# Apple Silicon (Brush on Metal, natively)
set -a; . ./runner.env; set +a; caffeinate -i docker/splat-worker/run-runner-native.sh --server https://blocwerk.app
# Windows x64, NVIDIA / AMD / Intel (Brush on Vulkan or DX12, natively; PowerShell; see "Native runners per OS")
$env:BWR_KEY = 'bwr_...'; powershell -ExecutionPolicy Bypass -File docker\splat-worker\run-runner-native.ps1 --server https://blocwerk.app
# the CPU half next to the app: same images, no GPU
docker run -e SPLAT_WORKER_MODE=cpu -e COMPUTE_API_KEY=... ghcr.io/zannagh/blocwerk-splat-worker:latest
```

Plain `http://` is refused except for localhost (`--insecure-http` overrides). Exit codes: 0 stopped,
2 misconfigured (no key, trainer missing; also on a resume when the trainer turns out unusable), 3 key refused.

### Native runners per OS

Both launchers download the pinned Brush v0.3.0 release (sha256-checked) into `./.bin` (on Windows into a folder named
after the version, so a version bump downloads anew), make `./.venv` from
`requirements.txt` (uv if present; re-installed when the requirements change) and start
`python -m splatworker.gpurunner`. No COLMAP: the server's CPU half runs it. The runner picks its highest quality from
the GPU it finds (`gpuprobe.py`) and the memory budget:

| | macOS (Apple Silicon) | Windows x64 |
|---|---|---|
| launcher | `run-runner-native.sh` (bash, `set -euo pipefail`) | `run-runner-native.ps1` (PowerShell 5.1 or 7, `Set-StrictMode`) |
| Brush backend | Metal | wgpu on Vulkan or DX12 through the vendor driver (NVIDIA, AMD, Intel) |
| GPU / memory | `system_profiler`; **unified**: the machine's RAM is the GPU's memory, the host budget decides | `nvidia-smi`, else the registry's display adapters (64-bit `qwMemorySize`, AMD / Intel); a **discrete** card's VRAM caps Brush too (below) |
| quarantine | `xattr -dr com.apple.quarantine` on `.bin` | `Unblock-File` (Mark-of-the-Web / SmartScreen) on `.bin` |
| progress from Brush | POSIX pty | ConPTY via `pywinpty` (`requirements-windows.txt`); without it a pipe: training works, the progress bar does not move until the end |
| stays awake | `caffeinate -i` in front | the runner asks Windows itself (`RUNNER_KEEP_AWAKE=0` turns it off) |
| work dir | `~/Library/Caches/blocwerk-runner` | `%LOCALAPPDATA%\blocwerk-runner` |
| stop | Ctrl+C / SIGTERM | Ctrl+C / Ctrl+Break, closing the console window, log-off / shutdown (the job is handed back within Windows' ~5 s) |
| highest quality | max (Brush) | **max** (Brush); `ultra` needs the CUDA runner below |

**Quality on a discrete GPU** (Windows, Linux AMD): Brush keeps its host-memory tiers (max >= 12 GB, high >= 5 GB budget)
and is additionally capped by the card: max on >= 12 GB of VRAM, high on >= 6 GB, else draft (`caps.BRUSH_VRAM_FLOOR_MB`;
estimates, not measured yet). A card whose VRAM cannot be read counts as 4 GB (draft): set `SPLAT_VRAM_MB` to its real
size. Only Apple Silicon and known integrated GPUs (Intel UHD / Iris / HD / Arc Graphics, AMD Radeon(TM) Graphics, Vega
and 7xxM APUs) are unified memory and keep the host budget alone. `RUNNER_MAX_QUALITY` caps the result.

**The native Windows runner trains with Brush, so it tops out at `max`.** `ultra` is gsplat on CUDA (what the old
production model was trained with on the RTX 4070 Ti SUPER); gsplat does not run natively on Windows, so on an NVIDIA
PC run the CUDA runner in Docker Desktop (WSL2 backend, "Use the WSL 2 based engine" on; a current NVIDIA driver is
all WSL2 needs). From the repo root in PowerShell, with `runner.env` holding the one line `BWR_KEY=bwr_...`:

```powershell
docker build -f docker/splat-worker/Dockerfile.cuda -t blocwerk-splat-worker-cuda:local .
docker run -d --name blocwerk-runner --restart unless-stopped --stop-timeout 30 --gpus all `
  -e RUNNER_UI_HOST=0.0.0.0 -p 127.0.0.1:8190:8190 `
  -e RUNNER_STATE_DIR=/var/lib/splat-worker/runner-state -v blocwerk-runner-state:/var/lib/splat-worker/runner-state `
  --env-file runner.env blocwerk-splat-worker-cuda:local python -m splatworker.gpurunner --server https://blocwerk.app
```

It says `gsplat trainer, up to ultra` on a >= 12 GB card. Run one runner per GPU: the native one or the Docker one.

**Windows specifics.** Native Brush uses the driver's Vulkan / DX12 directly, which is not the WSL2 dzn path that
crashes (`WGPU_BACKEND=vulkan` or `dx12` forces one). The memory guard reads the working set of Brush's process tree (`winsys.py`); there is no
swap guard on Windows (its commit charge moves with the GPU driver). A bundle whose names cannot exist here (two photos
differing only in case, `CON`, a trailing dot; on macOS also NFC vs NFD spellings of one name) is handed back as a retryable failure (`portable.py`), so a Linux
runner can take it; macOS's case-insensitive APFS gets the same check. Consider excluding the work dir from Defender's
real-time scan (it scans every unpacked photo and every Brush export) and enabling long paths
(`HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\LongPathsEnabled = 1`) if your profile path is long.
To run it unattended, a Scheduled Task "at log on" with `powershell -ExecutionPolicy Bypass -File ...` and `BWR_KEY` as a
user environment variable is enough (no service wrapper: Brush needs the user's GPU session).

### Wall textures (`textures` jobs)

The server renders a capture's wall textures on its geometry worker, which has a 2 GB blend budget. A finer quality
("Render textures again" > High / Maximum) or a bigger wall would blend fewer views there, so the admin may send it to a
runner with more memory (a 48 GB Mac) instead. A runner takes such jobs when `wallgeometry` (the package in
`docker/wall-geometry`, copied into the images and put on `PYTHONPATH` by `run-runner-native.sh`) and its libraries import
and half the machine's memory is at least 3 GB; hello then says `"capabilities": ["splat", "textures"]` and
`"texturesMemoryMb": <blend budget>`. An older runner (or `RUNNER_TEXTURES=0`) says no `textures`, and the server never
offers it one: the claim filters by capability and memory.

The job (`kind: "textures"` in the claim, with `requiredMemoryMb`) has a zip bundle: `textures-job.json`
(`{"version": 1, "options": {...}}`, the wall-geometry `textures` options), `geometry.json` and `photos/<camera name>.jpg|png`
(metadata stripped). The runner unpacks it (`gpurunner/textures_bundle.py`), runs `wallgeometry.jobrender.render_job` (the
service's own job body) in a child process (`textures_child.py`) with the blend budget, reports progress (`stage: "textures"`),
and uploads a flat zip with `textures.json` (the manifest) and every `facet_*.jpg`, `facet_*_mask.png`, `facet_*_source.json`
it names, uncompressed again, to the usual `PUT .../result`. The server installs those files exactly like a render on the
host. A pause kills the child and hands the job back free; a job that needs more than the runner's budget goes back as its
(retryable) failure; inconsistent inputs fail for good.

### Hold detection (`detect-holds` jobs)

After a capture the server searches every capture photo for holds it does not know yet (the hold proposals); in the app
that is its YOLO detector on the CPU, photo after photo. A runner whose Python has ONNX Runtime (in `requirements.txt`)
advertises `"detect-holds"` in `capabilities` (`RUNNER_HOLDS=0` turns it off) and gets the job instead (`kind:
"detect-holds"`): a zip of `holds-job.json` (the app's tiling settings), `model.onnx` (the app's own model) and
`photos/<camera name>.jpg|png`. `gpurunner/holds_detect.py` replays the app's tiled detection box for box (YoloDotNet's
letterbox, decode and NMS, the server's window merge) and uploads `{"version": 1, "photos": {camera: {"width", "height",
"boxes": [[left, top, right, bottom, confidence, label], ...]}}}` (gzip) to `PUT .../result`. The server turns the boxes
into holds itself. It waits `RUNNERS__HOLDSCLAIMMINUTES` (10) for a claim and `RUNNERS__HOLDSMAXMINUTES` (180) overall,
then detects in the app; an older runner never advertises the kind, so nothing changes for it.
`RUNNER_HOLDS_THREADS` sets ONNX Runtime's threads, `RUNNER_HOLDS_MAX_IMAGE_MP` (200) the largest photo it decodes.

### Panel registration (`register-panels` jobs)

A wall's panel photos (the 2D hold overlays are drawn on them) have no camera pose. To place their holds on the photo-real
surface the server asks a runner to register them: a runner with COLMAP on its `PATH` (`COLMAP_BIN` overrides; the CUDA
image has it) advertises `"register-panels"` (`RUNNER_PANELS=0` turns it off) and gets a zip of `register-job.json`
(`{"version": 1, "cameras": [{"name", "width", "height", "K", "dist", "R", "t"}], "panels": [name]}`: the capture's solved
cameras in the wall world, mm), `photos/<camera>.jpg` and `panels/<panel id>r<photo revision>.jpg` (at most 8 GiB).
`gpurunner/panels_colmap.py` extracts SIFT, matches each photo with its 12 nearest posed photos and every panel with every
photo, triangulates with the capture poses fixed and registers the panels with the existing frames fixed, then uploads
`{"version": 1, "panels": {name: {"width", "height", "params": [f, cx, cy, k1, k2], "R", "t", "observations", "rmsPx",
"medianPx"}}}`. Nothing on the server waits for it; the poses are read when someone places holds on the surface.

### The CPU half on a runner (`splat-prepare` / `splat-finish` jobs)

So the server need not run `splat-cpu` itself, a runner can do the two CPU halves of a splat, the same `run_job` body the
HTTP worker runs (`runner.py`), through the runner API:

| capability | advertised when | job |
|---|---|---|
| `splat-prepare` | COLMAP is on the `PATH` (`COLMAP_BIN`; the CUDA and CPU images have it, a native Mac / Windows runner usually not) and `RUNNER_SPLAT_CPU` is not `0` | photos (+ anchor photos) -> `bundle.zip`, `prepared.json`, `sparse.zip` |
| `splat-finish` | `splatworker.finish` imports | `prepared.json` + a trained scene -> `wall.splat`, `wall.spz`, `frame.json` (+ the uncleaned `wall.raw.spz`) |

An older server ignores both names and never claims them; a runner without them never gets the kinds (the claim filters by
capability, and `requiredMemoryMb` against `memoryBudgetMb`).

The claim (`kind: "splat-prepare"` / `"splat-finish"`) has a **compute envelope** as its bundle: a stored zip of
`parts.json` and the part files. `parts.json` is `{"version": 1, "service": "splat", "kind": <the claim's kind>, "parts":
[{"name", "file" | "json"}, ...]}`: `name` is the multipart part of the HTTP request (`photos`, repeated, `options`,
`geometry` for prepare; `prepared`, `trainStats`, `splat` for finish), `file` an entry of the zip (its base name is the
HTTP file name: `IMG_1.jpg`, `splat.ply` / `splat.spz`), `json` the value of a JSON part inline. Nothing else may be in
the zip. `gpurunner/compute_envelope.py` builds the job directory the HTTP upload builds, through the same code
(`job_inputs.py`, `split_api.write_finish_inputs`, `SplatUpload.store`: photos are re-encoded metadata-free,
options / geometry / prepared are validated), then `gpurunner/compute_child.py` runs `run_job(kind, ...)` in a spawned
child with its own process group, as the HTTP worker's job manager does, under the stop event (pause, cancel) and a
memory watchdog over the whole tree. Progress is the job's own stages (`ingest`, `sfm-matching`, `align`, ...). The result
is one stored zip to `PUT .../result`: `status.json` (the `GET /v1/jobs/{id}` body of the finished job, `result.files`
as `{name, url}`) and the files it lists. The stats header adds `kind`, `files`, `seconds` and `peakMemoryMb`.

A job `run_job` itself rejects (too few photos, no sparse model, ...) or an envelope that is not valid goes back as a
failure that no retry fixes, with the HTTP job's `error` text; a fault of this machine (running past its memory or
`SPLAT_TIMEOUT_S`, including COLMAP over `SPLAT_MAX_MEMORY_MB`, an `internal error (ref …)` such as a full disk, a crashed child) is
this runner's (retryable) failure, so another runner may take the job. The child reads the splat worker's own variables (`SPLAT_*`, `COLMAP_*`).

### Status page and pause switch

The runner serves a small page on `http://127.0.0.1:8190/` (`gpurunner/web.py`, stdlib `http.server`;
`RUNNER_UI_PORT` / `RUNNER_UI_HOST`). It shows the runner (server, name, GPU, trainer, highest quality),
the running job (stage, progress, step, ETA from the training rate since this process started it, time per
stage, wall and capture ids, quality) and the jobs it took on, newest first: server, wall, capture, quality,
start, total time and time per stage (download, train, upload), outcome, previews uploaded and the last
error. It refreshes itself every 2 s; without JavaScript it is a plain page with plain forms.
`/status.json` has the same as JSON (never the key). Requests naming a host other than loopback (DNS
rebinding) and cross-site form posts are refused. Reading needs nothing else; the **pause switch needs a local
token**: made at first start in `<RUNNER_STATE_DIR>/ui-token` (owner-only, kept across restarts) and logged
as a link (`http://127.0.0.1:8190/?token=...`, see `docker logs blocwerk-runner`). Opening that link once sets
an HttpOnly, SameSite=Strict cookie; scripts send the token as `X-Runner-Token`. A browser on the runner's
own loopback (the native Mac runner) gets the cookie without the link. In Docker the page has to listen on
the container's interface, so without the token any container on the same network could pause the runner;
the compose service also gets its own network. Never publish the port beyond the host's loopback.

The **pause switch** keeps the container up but stops taking jobs:

- **Pause now**: the trainer is stopped and the job handed back (`fail` with `shutdown: true`,
  `pause: true` and the newest checkpoint's step). The server requeues it at no cost (a pause, up to
  `RUNNERS__MAXPAUSES` per job; an older server counts a free shutdown) and keeps the runner online; the
  next claim, here or elsewhere, resumes from the checkpoint when it is this runner's.
- **Finish this job, then pause**: no new claims; the running job ends normally first.
- **Resume**: claims again.

"Pause now" once training is done (the upload is running) acts as "finish this job, then pause": the trained
result is not thrown away. The server keeps a job handed back by a pause whose checkpoint did not advance free
only while the job had fewer than `RUNNERS__MAXSTALLEDPAUSES` (5) pauses; later ones count as shutdowns.

**Deploy the server first.** A server from before the pause switch would count a pause as a shutdown and
take a runner saying paused hellos for an idle online one (which keeps shared runners off its walls). The
runner notices (the hello answer lacks `pauseAware`): against such a server it says `paused` once and then
stays silent while paused, so it simply shows offline there.

While a wall's only runners are paused, its waiting jobs read *waiting for a 3D runner (paused)* and stay
queued until one resumes. In `RUNNERS__MODE=auto` a new capture treats a paused runner like an offline one:
its photo-real view is trained by the splat worker as before (pausing means "not this GPU now", and a capture
should not wait on it). `always` keeps queuing for the runners.

While paused the loop makes no claims, does no GPU or CPU work and never probes the trainer (the gsplat
probe imports torch in a child process; a runner that starts paused probes only on a resume). Every 30 s it
says hello with its last capabilities and `paused: true`, so the server lists it as paused instead of
offline and routes no work to it. The switch is kept in `<RUNNER_STATE_DIR>/pause.json` and survives a
restart (a pending "after this job" becomes a pause, since a new process holds no job). Two runners on one
PC (say an experimental and a production one): give each its own `RUNNER_UI_PORT` (or publish port) and its
own state directory or volume. The image's HEALTHCHECK
(`python -m splatworker.gpurunner.health`) checks the runner's `alive` file (touched every loop turn and
by the heartbeat; unhealthy after 120 s) and falls back to the worker's `/health` when there is none.
`/health` lists `splat-prepare` and `splat-finish` in `kinds` (the app uses the split only then) and, on a
worker that trains ultra itself (gsplat, >= 12 GB), `maxQuality: "ultra"`.
`prepareOutputs: ["sparse.zip", "anchors"]` says this worker's splat-prepare writes sparse.zip and takes
anchor photos (markerless captures need both).

### sparse.zip and anchor photos (markerless captures)

`splat-prepare` also returns `sparse.zip` (`sparse_export.py`) for wall-geometry's `solve-sfm`: the mapper's
**distorted** COLMAP model (`cameras.bin`, `images.bin`, `points3D.bin`) plus `stems.json`
(`{"version": 1, "images": {<COLMAP image name>: {"stem", "role": "photo" | "frame" | "anchor", "width",
"height"}}}`). Every image's intrinsics and 2D points are rescaled from the size COLMAP saw (the profile's
edge) to the photo's **stored** resolution (the size it was uploaded at, `storedWidth`/`storedHeight` of
the arrival), so hold detections and taps in the stored photos' pixels apply as they are; one camera per
(COLMAP camera, stored size); 2D points without a 3D point are dropped. No pixels, no metadata.

**Anchor photos**: `photos` named `a00.jpg`, `a01.jpg`, … (`anchors.py`; photos of the wall's active
capture whose wall-frame poses the app knows). They are extracted, matched (as photos in the pair list) and
mapped like photos, but never count towards the photo minimum. After mapping, their camera centres go to
`prepared.json` `anchorCentres` (+ `anchorStems`) and they stay in sparse.zip (role `anchor`); then COLMAP
`image_deleter` removes them from the model **before** undistortion, so anchor pixels never reach the
bundle or training. Kind `splat` refuses anchor photos (`422`).

## Exposing it safely

- The worker refuses to listen beyond loopback without `COMPUTE_API_KEY` (`ALLOW_OPEN_BIND=1`
  overrides, only for a private network). Use a long random key (`openssl rand -hex 32`); it is
  compared in constant time and never logged.
- Put **TLS** in front of it when it runs on a home machine: a reverse proxy (Caddy:
  `splat.example.org { reverse_proxy 127.0.0.1:8100 }`), or a tunnel — **Tailscale** (`tailscale serve
  --https=443 localhost:8100`, or Funnel if the app is outside the tailnet) or **Cloudflare Tunnel**
  (`cloudflared tunnel --url http://localhost:8100` with a named tunnel + hostname). Keep the worker
  bound to 127.0.0.1 behind them. Uploads are large: raise the proxy's body limit (Cloudflare's free
  plan caps request bodies at 100 MB — use fewer/smaller photos or Tailscale).
- The app → worker model is **push**: the app must be able to reach the worker's URL. Callbacks
  (worker → app) are optional; polling is primary, so the worker never needs to reach the app. A
  **worker-pulls-jobs** mode (the worker polls the app for work and uploads results, so a NAT'd machine
  needs no inbound port or tunnel at all) would be the natural next step if tunnels prove annoying.
- App side (compose): `SPLATSERVICE__URL` / `SPLATSERVICE__APIKEY` (the app polls; it takes no callback secret)
  (+ optional `SPLATSERVICE__MAXSTEPS`) from `docker/.env` (`SPLATSERVICE_URL`, `SPLAT_API_KEY`, `SPLAT_MAX_STEPS`;
  `SPLAT_CALLBACK_SECRET` is the worker's own). A set URL is the opt-in: every in-app capture then runs a
  photo-real stage after its textures (`WallCaptureProcessor.Splat.cs`; status `Splatting`, failure =
  `SucceededWithoutSplat`, the model stays live) and the 3D view offers "Photo-real (beta)". The app's
  job timeout for this worker defaults to 4 h (`SPLATSERVICE__JOBTIMEOUTMINUTES`).

## Capture recipe (from the feasibility study)

- **In the app**: add the walk (30–90 s, MP4/MOV) as the capture's optional video next to the wall
  photos; the server sends up to 120 sharp frames as `vf_*` (above). Via `submit.py`, extract frames
  yourself and name them `vf_0001.jpg`, … .
- **Video walk-along, not a few stills**: walk the wall's length slowly with the phone's **1× camera**
  (the ultra-wide's edges are soft and its distortion hurts matching), at **3 heights** (crouched,
  chest, arms up), camera roughly perpendicular to the wall, ~1–2 m away. Extract ~2–3 frames/s; use
  `matcher: sequential` (or `auto`, which switches above 150 photos).
- **Arcs at both ends**: at each end of the wall walk a quarter arc around the corner so the side walls
  and the wall's ends get oblique views; that ties the geometry together.
- **Pass under volumes and overhangs**: look up into roofs and under big volumes, otherwise they are
  holes/blobs in the splat.
- **Walls that still have ArUco markers**: keep them in some frames so the job can be aligned to the solved wall geometry (the
  geometry photos themselves can be part of the upload: their names must match the solver's cameras). New captures are markerless.
- Every spot of the wall should be in 3+ photos from different positions; avoid motion blur (good
  light, slow walk), don't change zoom mid-capture, keep people out of the frame.
- The study's 14 marker stills registered 14/14 and trained fine; more overlap only helps.

## Tests

```bash
python -m pytest docker/splat-worker/tests docker/compute-jobs-py/tests   # in a venv with requirements-dev.txt
docker build -f docker/splat-worker/Dockerfile --target test .           # the same, in the image
SPLAT_INTEGRATION_PHOTOS=/path/to/photos [SPLAT_INTEGRATION_GEOMETRY=…] BRUSH_BIN=… COLMAP_BIN=… \
  python -m pytest docker/splat-worker/tests/test_integration.py       # opt-in, real tools, tiny job
```

Unit tests cover the memory caps (COLMAP 3.9 and 4.x option names, the watchdog killing a
memory-hungry fake tool under a 200 MB ceiling, RLIMIT_AS on Linux), upload validation + auth, EXIF/GPS/XMP/ICC stripping on arrival, progress parsing on
captured COLMAP 4.2 / Brush 0.3 output (plus COLMAP 3.9 wording), failure reasons, the similarity
alignment and crop box, and the `.spz` writer against Spark's; for gsplat (no CUDA needed) the trainer
selection, the profile → gsplat mapping and `ultra` gate, the VRAM plans and the one OOM retry, the
COLMAP binary reader and views, the COLMAP-frame guard, the progress parser (captured real output) and
the subprocess contract (a fake trainer Python); the protocol itself is tested once in
`../compute-jobs-py/tests`.
