# 3D capture: retention, services, settings, troubleshooting and privacy

Operator reference for the server's 3D capture, its compute services and 3D runners.

Photo captures use features in the photos. Queued and interrupted marker captures without an imported
model use the same process, even if a marker job was submitted before the upgrade. Existing models
and their photos remain available under the usual retention rules. They cannot be solved again.

## Retention

Capture photos are stored on disk and deleted **30 days** after the capture ends (by default).
Photos of the capture that produced the wall's **active** model are kept. A sweep runs every six
hours. Change this with `CAPTURE__PHOTORETENTIONDAYS` (0 = keep forever); see [Settings reference](#settings-reference).

The same sweep bounds the rest of the capture store:

- **Older models' 3D files.** When a new model becomes active, the one before keeps its wall textures and
  photo-real view, so **Activate** brings it back complete. Older models lose their textures and photo-real
  view (never within 14 days of being replaced) but keep their geometry: the history then offers
  **Activate (geometry only)**. Only models that were active once and still have 3D files count as "the one
  before"; a model a kept one (or the active one) carries textures from (a partial re-capture) is kept with
  it. A model that was never active (stored inactive, or awaiting your decision as "stored, not activated")
  keeps its files as long as a capture keeps its photos. Nothing is touched on a wall while a capture,
  re-render or 3D runner job is in flight.
- **Models from before this retention.** When a model was replaced was not recorded before, so the update
  counts every inactive model as replaced on the day it is deployed: all of them keep their files for the
  14-day grace first. After that the newest-created one counts as "the one before". That is the model
  replaced last unless you went back and forth earlier (activated an older model A over B, then a new one):
  then B, not A, keeps its 3D files. To keep A's instead, activate A and then the current model again
  within the grace: A then counts as replaced last.
- **3D runner results.** The trained result and its prepared state are kept 30 days after the view was
  installed (to finish the view again without training, or to export the capture for a replay), then
  deleted. The installed view stays. A result that was never installed (a failed or cancelled job) is kept:
  finishing it again is the only way to its view. It goes when a newer view of the capture is installed or
  the capture's photos expire.
- **Abandoned capture imports** (`captures/imports/`) are deleted after 3 days without activity.

**These three rules, and deleting unreferenced photo-real scene files (`.spz`), delete nothing until you
turn them on.** By default (`CAPTURE__RETENTIONDRYRUN`
unset or `true`) each sweep only logs what they would free, e.g. `Capture retention (dry run) would free
3.2 GB: the 3D files of 4 retired model(s) (1.9 GB), 1 runner result(s) (1.3 GB), 0 abandoned import(s)
(0 MB)`. Check that line in the app's log, then set `CAPTURE__RETENTIONDRYRUN=false` (in production:
`docker/.env`, then `docker compose -f docker-compose.prod.yml up -d blocwerk`) to let the next sweep delete.
Unreferenced `.spz` files are logged as `Capture retention (dry run) would delete N .spz orphan(s) (X GB)`.
Setting it back to `true` stops deleting again. See [Settings reference](#settings-reference) for the counts and ages.

## Running the services

Two helper services do the heavy lifting. Both speak the same small job protocol
(`docker/compute-jobs-protocol.md`): the app submits a job over HTTP with a bearer API key, then
**polls** for progress and fetches the results. The app knows each service only as **a URL plus an
API key**.

| Service | Needed for | Hardware | Where it runs |
|---|---|---|---|
| `wall-geometry` | Captures: solve + textures | CPU, a few hundred MB | Next to the app, same compose network |
| `splat-worker` | Photo-real view only (optional) | **GPU** | Usually another machine |

### wall-geometry

- Image: `ghcr.io/zannagh/blocwerk-geometry:latest`, built by `.github/workflows/wall-geometry.yml`.
  The CI workflow hasn't been verified on GitHub yet (to confirm).
- Internal only: no published port. The app reaches it at `http://wall-geometry:8000`.
- **Opt-in.** The service sits behind the compose profile `compute`, and the app's
  `GEOMETRYSERVICE__URL` comes from `GEOMETRYSERVICE_URL` in `docker/.env` (empty by default). With
  neither set, a plain `docker compose up` starts the app without it and the capture section is hidden.
- **`COMPUTE_API_KEY` is required to run it.** The service refuses to listen on anything beyond
  localhost without a key (exit code 2), so it never runs unauthenticated. Generate one with
  `openssl rand -hex 32` and put it in `docker/.env` (never commit that file). The app uses the same
  value as `GEOMETRYSERVICE__APIKEY`.
- Measured on the reference wall (14 photos): solve ≈ 9 s, textures ≈ 4 s.

Setup with the repo's compose file:

1. Copy `docker/.env.example` to `docker/.env` and set `COMPOSE_PROFILES=compute`,
   `GEOMETRYSERVICE_URL=http://wall-geometry:8000` and `COMPUTE_API_KEY`.
2. `docker compose pull wall-geometry && docker compose up -d wall-geometry blocwerk`.
3. `docker compose ps` should show `wall-geometry` as healthy.

**Production with a standalone compose copy (manual step).** If your server runs its own copy of the
compose file rather than the repo's (a hand-installed server may), CI publishing the image doesn't deploy it.
On the box:

1. Add the `wall-geometry` service block from `docker/docker-compose.yml` to the standalone file,
   and the `GEOMETRYSERVICE__URL` / `GEOMETRYSERVICE__APIKEY` lines to the `blocwerk` service's
   `environment`.
2. Set `COMPOSE_PROFILES=compute`, `GEOMETRYSERVICE_URL=http://wall-geometry:8000` and
   `COMPUTE_API_KEY` (and optionally `COMPUTE_CALLBACK_SECRET`) in that directory's `.env`.
3. The GHCR package is private by default. Make sure the box's GHCR login can pull it, or make the
   package public.
4. `docker compose pull wall-geometry && docker compose up -d wall-geometry blocwerk`, then check
   it's healthy.
5. The autodeploy cron (`docker/prod/autodeploy.sh`) also updates `wall-geometry` and `splat-cpu`,
   each only once it has no queued or running job.

(`docker/wall-geometry/README.md` still mentions *three* `GEOMETRYSERVICE__*` lines. The callback
secret line was removed from the app since the app polls; two are current.)

### splat-worker (optional)

The splat worker turns capture photos into the photo-real view: COLMAP works out the camera
positions, then Brush trains a Gaussian splat on the GPU. It needs a GPU, so it usually runs on a
different machine from the app. **Setting its URL is the opt-in**: once `SPLATSERVICE__URL` is set,
every capture runs a photo-real stage after its textures.

**Memory budget.** During testing, COLMAP's matching grew to a ~25 GB footprint on a 16 GB Mac and
pushed the machine deep into swap. The worker now works out a memory budget at the start of every
job from what the machine can actually give. It reads total and available memory and swap (macOS
`sysctl`/`vm_stat`, Linux `/proc/meminfo`), plus the container's cgroup limit when it runs in
Docker. **Budget = the smaller of what's available and 60 % of total memory**, at least 3 GB, and
never above `SPLAT_MAX_MEMORY_MB` when that is set. A watchdog kills any COLMAP step or Brush run that
goes above the budget. The job's progress label shows it, e.g. *"memory budget 9.6 GB (12.1 GB
available of 16.0 GB); 4 threads"*.

COLMAP is then fitted to the budget: fewer extraction threads when memory is short, and for matching
the best of three tiers that fits (guided matching with as many threads as fit, guided with one
thread, then a cheap unguided match plus an extra triangulation pass). If the watchdog kills a step
anyway, the step runs again one tier down instead of failing the job. The job only fails when the
cheapest tier is killed too, e.g. *"sfm-matching: COLMAP exceeded the 3.9 GB memory limit …"*. The
worker also stops a tool once the system's swap has grown by `SPLAT_MAX_SWAP_GROWTH_MB` while it
ran, and steps down the same way.

| Variable | Default | Effect |
|---|---|---|
| `SPLAT_MAX_MEMORY_MB` | 0 (unset) | Hard upper bound on the budget. Unset = the budget comes from the machine alone. |
| `SPLAT_MAX_SWAP_GROWTH_MB` | 2048 | Stop a tool once system swap grew this much while it ran. `0` = no swap check. |
| `COLMAP_MAX_IMAGE_SIZE` | 2400 | Longest photo edge COLMAP's feature extraction sees. |
| `COLMAP_MAX_FEATURES` | 8192 | Upper bound on features per photo. |
| `COLMAP_MAX_MATCHES` | 8192 | Matches per photo pair. |
| `COLMAP_THREADS` | 4 | Upper bound on threads for extraction, matching and mapping; the budget may use fewer. Raise it on a big machine for speed. |
| `FRAME_NEIGHBOURS` / `FRAME_PHOTO_STRIDE` | 6 / 4 | Only with a walk-along video: each video frame is matched with its next 6 frames, and every 4th frame with every photo, instead of matching every image with every other one. |

The repo's compose file and `docker/.env.example` pass the memory and COLMAP variables through;
`docker/splat-worker/README.md` has the details and the measurements behind the tiers. If a job
still fails on memory, use fewer or smaller photos, or run the worker on a machine with more memory.

**Video uploads through a reverse proxy.** The walk-along video goes to the **app**, not the worker,
at `POST /api/captures/{id}/video`, as one streamed request of up to `CAPTURE__MAXVIDEOMB` (2 GB by
default). If a reverse proxy sits in front of the app, it must allow a request body of about **2 GB**
on that route (and a read timeout of up to 2 hours), or uploads fail partway. Other routes can keep
their normal limit. While the upload streams, and later while the capture worker extracts the
video's frames, `/health/ready-to-deploy` reports busy, so the autodeploy waits instead of
restarting the app underneath it.

**Captures from a script.** Everything the upload panel does is also on the machine API under
`/api/walls/{wallId}/captures` (see the in-app API docs): `POST …/draft`, `POST …/{captureId}/photos`
(multipart/form-data, many files, streamed one at a time), `POST …/{captureId}/start` (notes and
quality are optional; the marker fields of older clients are accepted and ignored) and `GET …/{captureId}` to poll. The outline upgrade and "refine 3D hold
shapes" are under `/api/walls/{wallId}/holds/outline-upgrade[/preview|/{runId}/revert]` and
`/api/walls/{wallId}/holds/refine-shapes`. Use a personal API key created with write access (or a
wall key for that wall, also created with write access); its owner must be an admin of the wall. Kiosk tablets are refused. A photo
batch can be large (up to `CAPTURE__MAXPHOTOS` photos, 200 by default, at `CAPTURE__MAXPHOTOMB` each), so a reverse proxy must allow
that body size on `/api/walls/*/captures/*/photos` too.

**On a Mac (native).** Docker on macOS has no GPU access, so on a Mac the worker runs natively and
trains through Metal:

```bash
brew install colmap
COMPUTE_API_KEY=$(openssl rand -hex 32) docker/splat-worker/run-native.sh   # listens on 127.0.0.1:8100
```

Keep the Mac awake while it works (`caffeinate -i` in front of the command). Measured on an M4 with
16 GB, 14 photos, 5000 steps: about 17 minutes. The default of 15000 steps takes roughly 50 minutes.

**On Linux with an NVIDIA GPU (Docker).** Install the NVIDIA Container Toolkit, then either use the
compose file's `gpu` profile (`docker compose --profile gpu up -d splat-worker`, app URL
`http://splat-worker:8100`) or run the image `ghcr.io/zannagh/blocwerk-splat-worker` with
`--gpus all`. Check with `vulkaninfo --summary` inside the container that your GPU is listed, not
only `llvmpipe`. The image is linux/amd64 only. It has **not yet been run on a real GPU host (to
confirm)**. Without a GPU it falls back to CPU rendering, which is far too slow to be useful.

**Reaching a worker on another machine.**

- Always set `COMPUTE_API_KEY` on the worker (it refuses to listen beyond localhost without one) and
  use the **same value** as the app's `SPLAT_API_KEY`.
- Keep the worker bound to `127.0.0.1` and put **HTTPS** in front of it. The app refuses plain
  `http://` to anything but localhost or a single-word internal host name. Options:
  - **Tailscale**: `tailscale serve --https=443 localhost:8100` (use Funnel if the app server isn't
    on your tailnet);
  - **Cloudflare Tunnel**: `cloudflared tunnel` with a named tunnel. The free plan caps uploads at
    100 MB, so use fewer or smaller photos, or Tailscale;
  - a reverse proxy such as Caddy, with a raised body size limit.
- The app must be able to reach the worker. The worker never needs to reach the app.

In `docker/.env` on the app server:

```
SPLATSERVICE_URL=https://your-worker.example.ts.net
SPLAT_API_KEY=<same as the worker's COMPUTE_API_KEY>
SPLAT_MAX_STEPS=            # optional, e.g. 5000 for faster, softer results
```

Without a splat worker, leave all three empty. `SPLAT_API_KEY` is only sent when `SPLATSERVICE_URL`
is set.

### 3D runners (GPU training on another machine)

A **3D runner** is a machine with a GPU (a gaming PC, a rented GPU box, an Apple Silicon Mac) that
takes the photo-real training off the server. It **connects out** to Blocwerk, so it works behind a
home router with no open ports and no tunnel. It never sees the database or any other wall: it only
downloads the training bundle of the one job it claimed (metadata-free images at the quality's size,
the COLMAP camera model, the training options and, on a wall with a geometry, the wall zones: the
facets' planes and outlines the trainer focuses on) and uploads the trained splat.

Runners are **optional**. Without one nothing changes: the capture behaves exactly as before.

**What runs where**

| Step | Where |
|---|---|
| Photos, video frames, colour matching, COLMAP (camera positions), undistort | Server: the splat worker (`splat-prepare`, CPU is enough) |
| Training (gsplat on CUDA, Brush on Vulkan/Metal): the GPU part | **The runner** |
| Alignment to the wall model, crop, clean-up, `.spz` export, level-of-detail ladder | Server: the splat worker (`splat-finish`) and the app |

**A capture never waits for a runner.** When the photo-real training goes to a runner, the server
prepares it, queues it and the capture **completes as "Model ready"** right away (model, textures,
holds and the post-capture steps are all done). The capture history then shows a quiet line such as
*"Photo-real view pending: waiting for a 3D runner (none online)"* or *"… 3D runner “Cellar PC” is
training (step 1200/30000) (4 %)"*, with **Cancel it**. The job waits as long as it takes; when a
runner delivers, the capture briefly shows *Model ready · making the photo-real view* while the
server finishes it, the new view replaces the old one, the photo-real post-capture steps run again
for it, and the wall gets the usual "photo-real view ready" notification. If a runner's training
fails for good, the capture reads *Model ready (no photo-real view)* exactly like a failed training
on the splat worker; the model stays as it is.

**When a runner is used** (`RUNNERS__MODE`):

- `auto` (default): only when a runner that may train this wall at the chosen quality is **online
  right now** (or, for Ultra, when an ultra runner exists at all: the splat worker would only train
  Max). Otherwise the splat worker trains itself, as before.
- `always`: every photo-real view is queued for a runner (the splat worker then needs no GPU,
  `SPLAT_WORKER_MODE=cpu`).
- `off`: never.

Both need a splat worker whose `/health` lists the kinds `splat-prepare` and `splat-finish`; a worker
without them keeps training all-in-one, whatever the mode. Without any splat worker nothing is
prepared or queued at all.

**Set one up** (wall admin, not from a kiosk tablet):

1. Open the wall's settings → **Wall Shape** → **3D runners (photo-real view)**.
2. **Create runner** with a name. The key (`bwr_…`) is shown **once**, together with ready-to-copy
   commands. It serves this wall and every wall you own; **Walls it serves…** narrows that down.
3. On the runner machine, put the key into a file `runner.env` (one line: `BWR_KEY=bwr_…`, readable
   only by you). The commands read it with `--env-file`, so the key never shows up in the shell
   history or the process list:
   - NVIDIA GPU (Linux, or Windows with Docker Desktop; the NVIDIA container toolkit is needed). The
     CUDA image is **built from a Blocwerk checkout** for now (it is not published):

     ```
     docker build -f docker/splat-worker/Dockerfile.cuda -t blocwerk-splat-worker-cuda:local .
     docker run -d --name blocwerk-runner --restart unless-stopped --gpus all --env-file runner.env \
       blocwerk-splat-worker-cuda:local python -m splatworker.gpurunner --server https://blocwerk.app
     ```

   - AMD or Intel GPU on Linux (the published Brush image):

     ```
     docker run -d --name blocwerk-runner --restart unless-stopped --device /dev/dri --env-file runner.env \
       ghcr.io/zannagh/blocwerk-splat-worker:latest python -m splatworker.gpurunner --server https://blocwerk.app
     ```

   - Apple Silicon Mac, from a Blocwerk checkout (Docker on a Mac has no GPU):

     ```
     set -a; . ./runner.env; set +a; caffeinate -i docker/splat-worker/run-runner-native.sh --server https://blocwerk.app
     ```
4. The runner appears as **online** (a green dot, seen within the last minute) with its GPU, memory,
   trainer and the highest quality it can train. It picks up waiting jobs within seconds.

**Status page and pause.** On the runner machine, the runner serves a small page on
`http://127.0.0.1:8190` (loopback only; in Docker add `-e RUNNER_UI_HOST=0.0.0.0 -p 127.0.0.1:8190:8190`)
with the jobs it took on, the running job's progress and ETA, and a **pause switch** (open the link with the
token from the runner's log once): *Pause now* hands the running job back at no cost (it resumes from its
checkpoint later), *Finish this job, then pause* stops claiming after it, *Resume* takes jobs again. A paused
runner stays up, does no GPU work and keeps telling the server it is paused, so no work is routed to it (a
wall's shared runner may help meanwhile). The runner list shows it as paused (offline wins when it stops
answering); its wall's waiting jobs read *waiting for a 3D runner (paused)*, and in `auto` mode new captures
train their photo-real view on the splat worker, as when the runner is offline. The switch survives a
restart. **Update the server before the runners**: an older server would count a pause as a shutdown. Details and settings: `docker/splat-worker/README.md`, "Status page and
pause switch".

**Quality.** A runner claims only jobs up to the quality it reported (draft < high < max < ultra; a
runner that never said counts as high). **Ultra** (50000 steps on the photos at up to 4096 px, up
to 6 M splats) is only offered in the capture panel and the retrain button when something can train
it: a runner with gsplat on a CUDA GPU with at least 12 GB that may serve the wall, or a splat worker
whose `/health` says `maxQuality: ultra`. The server caps a runner's claim at Max unless it reports
gsplat and 12 GB.

**Sharing.** Only a **site admin** can offer a runner to other walls (**Administration → 3D runners** →
*Offer to other walls*; anyone can create a wall, so a runner's owner alone cannot). A wall then uses
that runner only when **its own admin** ticked *Let this runner work on this wall's photos* on
**that runner** in its 3D runners card: the consent names one machine, a runner offered later needs
its own, and it lapses when the approving admin loses the wall (that wall's photos, without
metadata, go to a machine someone else owns). Scans do not follow this approval: see "Who may do what" in
[scan-processing.md](scan-processing.md). Un-offering a runner drops all its approvals. A wall's own runners always go first; a shared
runner only helps a wall none of whose own runners that can train the job is online. A runner only
ever serves walls its owner **still administers**, and does nothing at all once its owner is deleted
or locked out. All of this is re-checked on every call of the runner, not only when it claims: a
runner that lost its right gets 410 and the job goes back to the queue. A runner holds one job at a
time; a restarted runner gets its job back when it claims again (once the job has been silent for 45
seconds), so it resumes from its checkpoint; 10 such re-attaches per job are free, each further one costs a
lost lease. Each runner process sends its own claim token, so a second process with the same key never
trains the same job. A user may own at most 10 runner keys. Site admins see every runner under
**Administration → 3D runners** and can revoke any.

**Leases, failures, shutdowns.** A claimed job is leased for 5 minutes and every progress report
extends it, but never past 6 hours after the claim (`RUNNERS__MAXJOBHOURS`; then the claim costs an
attempt). Three budgets, counted separately:

- a runner that **reports a training failure** (e.g. out of memory) uses one of 3 attempts
  (`RUNNERS__MAXATTEMPTS`), and the next try goes to another idle runner of the wall that can train it
  (for up to 15 minutes; with none, the same runner tries again); a failure no retry can fix (a bad
  bundle, or one missing on the server) fails the job at once; a runner that gives up because the server
  or the network stayed out of reach costs a lost lease, not an attempt;
- a runner that **vanishes** (crash, sleep, network) loses the job when its lease runs out; after
  10 lost leases (`RUNNERS__MAXLOSTLEASES`) the job fails;
- a runner that **shuts down** (it says so) or is **revoked** gives the job back at once, free (a
  shutdown whose checkpoint got further than any before is always free; other shutdowns 5 times per
  job, after that each one costs an attempt).

The 6-hour cap is extended by the upload limit (2 hours) once the runner uploads the trained view. A
job that is over for good tells its last runner so (410 `over`), which then drops its checkpoints.

A job nobody claims within 14 days (`RUNNERS__QUEUEDJOBDAYS`) is cancelled and its bundle deleted (an
installed preview stays, to finish again); so
is a job whose capture's photos expire (`CAPTURE__PHOTORETENTIONDAYS`), and with `RUNNERS__MODE=off`
every waiting job is cancelled at startup (the runner API is then not served at all).

A delivered result the splat worker cannot finish (the worker unreachable) is handed back every 15
minutes and given up after a day.

**Uploads.** Runners upload a slim float `.ply` (about 340 MB for an Ultra scene) or an `.spz`,
optionally with `Content-Encoding: gzip` (decoded while streaming; the cap, `RUNNERS__MAXRESULTMB`,
counts the decoded bytes, and a body that inflates more than 50x is stopped). One upload per job and
2 server-wide stream at once (409 / 429), only while the capture store keeps 5 GB free (507), at
least 16 KB/s and at most 2 hours. The result must be a PLY of known float 3DGS columns whose
length matches its header exactly (finite values, at most 12 M splats) or an `.spz` whose
decompressed size matches its header. Nothing is held in memory on the server: the bundle from the splat worker,
the upload and the hand-over to `splat-finish` all stream through files.

**Server settings.**

| Setting | Env var | Default | What |
|---|---|---|---|
| `Runners:Mode` | `RUNNERS__MODE` | `auto` | `auto`, `always` or `off` (above). |
| `Runners:MaxResultMb` | `RUNNERS__MAXRESULTMB` | 2048 | Largest trained splat a runner may upload (decoded). |
| `Runners:MaxBundleMb` | `RUNNERS__MAXBUNDLEMB` | 6144 | Largest training bundle taken from the splat worker. |
| `Runners:MaxAttempts` | `RUNNERS__MAXATTEMPTS` | 3 | Training failures a job may have. |
| `Runners:MaxLostLeases` | `RUNNERS__MAXLOSTLEASES` | 10 | Vanished runners a job may survive. |
| `Runners:MaxJobHours` | `RUNNERS__MAXJOBHOURS` | 6 | Longest one claim may run, heartbeats or not (then it costs an attempt). |
| `Runners:QueuedJobDays` | `RUNNERS__QUEUEDJOBDAYS` | 14 | A job nobody claimed by then is cancelled and its bundle deleted. |
| `Runners:MaxConcurrentUploads` | `RUNNERS__MAXCONCURRENTUPLOADS` | 2 | Result uploads streaming at once, server-wide (one per job always). |
| `Runners:MaxUploadMinutes` | `RUNNERS__MAXUPLOADMINUTES` | 120 | Longest one result upload may stream. |
| `Runners:MinFreeDiskMb` | `RUNNERS__MINFREEDISKMB` | 5120 | Free space the capture store keeps; uploads are refused or stopped below it. |
| `Runners:MaxResultSplats` | `RUNNERS__MAXRESULTSPLATS` | 12000000 | Most splats an uploaded result may have. |
| `Runners:MaxRunnersPerUser` | `RUNNERS__MAXRUNNERSPERUSER` | 10 | Active runner keys one user may own. |
| `Runners:Deployment:Enabled` | `RUNNERS__DEPLOYMENT__ENABLED` | `false` | The deployment's own runner (below): `true`/`1`/`yes`/`on` or `false`/`0`/`no`/`off`; anything else keeps it off and logs a warning. |
| `Runners:Deployment:Name` | `RUNNERS__DEPLOYMENT__NAME` | `Deployment 3D runner` | Its name in the runner lists (at most 100 characters). |
| `Runners:Deployment:Key` | `RUNNERS__DEPLOYMENT__KEY` | | Its key, from a secret. Only its hash is kept. |

The splat worker (`SPLATSERVICE__URL`) is still needed for the CPU steps; with `always` it no longer
needs a GPU.

### The deployment's own runner

An operator can give the whole server one runner of its own, for every wall, without any wall admin setting it up:
set `RUNNERS__DEPLOYMENT__ENABLED=true` and `RUNNERS__DEPLOYMENT__KEY` (from a secret), and start the runner client on the
GPU machine with that key instead of a `bwr_…` key. The machine stays outside the server; nothing else is installed.

- **The key.** At least as strong as the recognition instance key, and never shaped like a user's key (`bwr_…`); it must
  differ from `RECOGNITION__INSTANCEKEY`. A refused key keeps the runner off and the log says why (never the key).
  Changing the key re-keys the runner at the next start; turning it off revokes it at the next start, and a job it held
  goes back to the queue at no cost.
- **Order.** It always comes last. A photo-real view, texture, hold detection or other 3D job goes to it only while none
  of the wall's own runners and none of the shared runners the wall approved could take the job now (online, not paused,
  idle, able, within its download size, and not one that just failed the job). A scan goes to it as the installation's
  fallback, a peer of a site admin's shared runner: only while no own runner of the wall that processes scans is online,
  not paused and idle, and a create scan only if it advertises `process-scan-create`.
- **Recognition.** It also takes recognition jobs (finding holds and their shapes in photos) of the kinds it advertises and
  within its memory budget, again last: only while neither the recognition instance runner nor one of the wall's own or
  approved shared runners could take the job now. The instance runner counts as busy while one of its processes holds a job.
- **Opt-out.** A wall admin can keep it away from one wall: the wall's **3D runners** card → *Never use this server's
  own runner for this wall* (companion API: `deploymentRunnerOptOut` in `PATCH /api/v1/walls/{w}/settings`). Off by
  default, so the runner serves every wall. Turning it on takes effect at the runner's next call: a job of that wall it
  holds goes back to the queue.
- **Waking.** The scan computer's wake (`RUNNERS__WAKE__*`) never counts the deployment runner as the scan computer: a
  scan still wakes the computer unless the deployment runner serves its wall and can take it now (online, not paused,
  `process-scan`); its calls and its jobs neither answer a wake nor keep a woken computer on.
- **Where it shows.** On the runner overview and on every wall's 3D runners card, read-only (name and state); it cannot
  be revoked, shared, approved or assigned there, and it does not count toward `RUNNERS__MAXRUNNERSPERUSER`.

### Runner overview

*3D runners → Overview* (`/administration/runners`, linked from a wall's runner panel and the
administration page) lists every runner you may see: its state (online, paused by its owner,
offline, revoked; a runner that stopped calling is offline even if it was paused), owner, GPU and
version, the walls it serves, what it trains now (wall, stage, step, remaining time, lease) and its
recent failed trainings. Site admins see every runner and may revoke or share any; wall admins see the
runners that serve their walls and their own (they may revoke their own). A runner busy with a wall
you do not administer only says "busy with another wall's job", and its failures there carry no
reason; on your own runner you see its jobs and the walls it serves, and another wall's failure
reads "a job of another wall (wall name)". Failures are each runner's own (kept 30 days). The page
refreshes every 5 s while it is visible.

### Watching long-running work (progress API)

Everything slow shows up in one list: captures (per stage), photo-real training on a 3D runner
(step, total steps, previews, loss and splat count when the trainer prints them), the server's
finish of a trained view, each follow-up step, texture re-renders, capture imports.
Each job has a state (`queued`, `running`, `succeeded`, `skipped`, `failed`, `cancelled`), a
percentage, the time it has left, when it started and last moved, and its last error. A GPU training
also says when its runner is paused (`runnerPaused`), or, while it waits, when every online runner that
may take it is paused.

- **In the app:** *Administration → Background jobs* lists every wall's jobs (app admins). A wall's
  settings have a compact *Background jobs* panel for its admins. Both refresh every 4 s while they
  are open and the tab is visible.
- **For scripts:** `GET /api/v1/admin/jobs` with a personal API key (*Settings → API keys*; read
  access is enough, the route never changes anything). An app admin's key sees every wall, a wall
  admin's key only their walls; wall, kiosk and installation keys get 403. Optional query
  parameters: `wallId` (one wall) and `recentHours` (how far back ended jobs are listed, default 24,
  at most 168, `0` for running jobs only).

```bash
curl -s -H "Authorization: Bearer $BLOCWERK_KEY" \
  "https://blocwerk.example.com/api/v1/admin/jobs?recentHours=6" \
  | jq '.jobs[] | select(.state == "running") | {kind, stage, percent, etaSeconds, updatedAt, lastError}'
```

The JSON field names are stable (fields may be added, never renamed); the in-app API reference
(*Settings → API keys*) shows a full example. Every value is derived when it is read, from the rows
that already track the work plus a few facts stored for it: a capture's stage timeline (when each
stage and re-render started and ended), the runner's latest step and the step its current
claim started at, and when each follow-up step started.

**Remaining time** (`etaSeconds`) comes from the job's own rate when it has one (`etaSource:
"rate"`: training steps, or bytes of an import, per second since the current claim started),
otherwise from the median duration of the same stage over the last 60 runs (`"history"`). It is
`null` when neither is known, or once a stage has run longer than its median; it is never guessed.

**Telemetry.** The same numbers go to the OpenTelemetry exporter (meter `Blocwerk`), every 15 s:

| Instrument | Kind | Tags |
|---|---|---|
| `blocwerk.jobs.active` | gauge `{job}` | `kind`, `stage`, `state` (queued/running) |
| `blocwerk.jobs.progress` | gauge `%` (mean of the running jobs) | `kind`, `stage` |
| `blocwerk.jobs.eta` | gauge `s` (the longest known remaining time) | `kind`, `stage` |
| `blocwerk.jobs.stage.duration` | histogram `s` | `kind`, `stage`, `outcome` |
| `blocwerk.jobs.failures` | counter `{failure}` | `kind`, `stage` |

Each stage that ends is also exported as a span (`job <kind> <stage>`, activity source `Blocwerk`)
with its real start and end, so a capture shows up in the trace view as its stages one after the
other. Metrics carry no wall or job ids; spans carry the job id and the anonymized wall tag.

### Polling vs callbacks

The app **polls** each job (starting at 1 s, backing off to 10 s). The services can also send
signed callbacks (`COMPUTE_CALLBACK_SECRET`), but the app doesn't use them, so leave the secret empty
unless you need callbacks for another client.

### When a service is down

| Situation | What happens |
|---|---|
| `GEOMETRYSERVICE__URL` not set | The capture section says the service isn't configured. Everything else is unaffected. |
| `wall-geometry` unreachable during a capture | The app tolerates a run of errors while polling, then fails that attempt. A capture is tried up to 3 times, then marked **Failed** with the reason. |
| Service restarted mid-job | Services keep jobs in memory only, so the job is lost. The app resubmits it (it counts as an attempt). |
| Splat worker down or failing | The capture ends as **Model ready (no photo-real view)**. The model and textures stay live. |
| Any service down during a wall update | No effect. Updates use the active model stored in the app and never call the services. |
| App restarted mid-capture | The capture resumes when the app comes back. |

## Settings reference

Every key can be set in `appsettings.json` under `Blocwerk:` (left column) or as an environment
variable (right column). **When both are set, the appsettings value wins.** Remember this when an
environment variable seems to be ignored.

### Kill switches

| appsettings (`Blocwerk:…`) | Environment | Default | Effect |
|---|---|---|---|
| `HoldDetection:Outlines:Enabled` | `HOLDDETECTION__OUTLINES__ENABLED` | `true` | Outline + fingerprint tracing at photo upload, on every wall. Also disables the outline upgrade. Only an explicit `false` turns it off. |
| `HoldDetection:Markers:Enabled` | `HOLDDETECTION__MARKERS__ENABLED` | `true` | Marker detection, marker observations and millimetre hold data at photo upload. Even when on, it only runs for walls that already have markers switched on; the app no longer offers to switch them on. |

There's no per-wall setting for outlines; they're server-wide.

### Compute services (app side)

| appsettings (`Blocwerk:…`) | Environment | Default | Effect |
|---|---|---|---|
| `GeometryService:Url` | `GEOMETRYSERVICE__URL` | empty | The `wall-geometry` base URL. Empty = in-app capture off. Must be `https://`, or `http://` to localhost or a single-word host such as `wall-geometry`. |
| `GeometryService:ApiKey` | `GEOMETRYSERVICE__APIKEY` | empty | Bearer key; must equal the service's `COMPUTE_API_KEY`. |
| `GeometryService:RequestTimeoutSeconds` | `GEOMETRYSERVICE__REQUESTTIMEOUTSECONDS` | 300 | Timeout for a single HTTP request (photo uploads take a while). |
| `GeometryService:JobTimeoutMinutes` | `GEOMETRYSERVICE__JOBTIMEOUTMINUTES` | 60 | How long the app waits for one job (a textures job over 200 full-size photos takes long; keep it above wall-geometry's `TEXTURES_TIMEOUT_S`). |
| `SplatService:Url` | `SPLATSERVICE__URL` | empty | The splat worker's base URL. **Setting it turns the photo-real view on.** Same URL rules. |
| `SplatService:ApiKey` | `SPLATSERVICE__APIKEY` | empty | Must equal the worker's `COMPUTE_API_KEY`. |
| `SplatService:RequestTimeoutSeconds` | `SPLATSERVICE__REQUESTTIMEOUTSECONDS` | 300 | As above. |
| `SplatService:JobTimeoutMinutes` | `SPLATSERVICE__JOBTIMEOUTMINUTES` | 240 | Training is slow; 4 h by default. |
| `SplatService:MaxSteps` | `SPLATSERVICE__MAXSTEPS` | the quality profile's | Training steps per job, overriding the capture's quality profile (Draft 5000, High 15000, Max 30000). Leave it unset. |
| `Runners:*` | `RUNNERS__*` | | 3D runners; see *3D runners* for all settings. |

The compose file maps `docker/.env` values onto these: `GEOMETRYSERVICE_URL` → `GEOMETRYSERVICE__URL`,
`COMPUTE_API_KEY` → `GEOMETRYSERVICE__APIKEY`,
`SPLATSERVICE_URL` → `SPLATSERVICE__URL`, `SPLAT_API_KEY` → `SPLATSERVICE__APIKEY`, `SPLAT_MAX_STEPS`
→ `SPLATSERVICE__MAXSTEPS`.

### iPhone scans

The `SCAN__…` settings (size limits and how long received scans are kept) are in
[scan-package.md](scan-package.md#instance-settings).

### Free disk space

Two margins keep uploads from filling the data volume. They are separate settings with different units:

| Uploads | Environment | Default |
|---|---|---|
| iPhone scans | `SCAN__MINFREEDISKGB` (GiB) | 10 |
| 3D runner results and previews | `RUNNERS__MINFREEDISKMB` (MiB) | 5120 (5 GiB) |

The defaults suit a small volume. Where the host acts on a full disk, set both above that point: a Kubernetes node
evicts pods under disk pressure. Our node does so below about 47 GB free, so our production sets 60 GiB for both
(`SCAN__MINFREEDISKGB=60`, `RUNNERS__MINFREEDISKMB=61440`). A margin larger than the free space refuses every such
upload.

### Capture

| appsettings (`Blocwerk:…`) | Environment | Default | Effect |
|---|---|---|---|
| `Capture:PhotoRetentionDays` | `CAPTURE__PHOTORETENTIONDAYS` | 30 | Days after a capture ends before its photos are deleted. `0` = keep forever. The active model's capture is always kept. A capture's video frames follow its photos. |
| `Capture:KeepSupersededModels` | `CAPTURE__KEEPSUPERSEDEDMODELS` | 1 | Retired models per wall (newest first) that keep their wall textures and photo-real view for a revert; older ones keep their geometry only. `-1` = keep all (0–100). The active model and its corrections are always kept. |
| `Capture:SupersededModelGraceDays` | `CAPTURE__SUPERSEDEDMODELGRACEDAYS` | 14 | A retired model keeps its 3D files at least this many days, whatever the count above (0–3650). |
| `Capture:RunnerLeftoverRetentionDays` | `CAPTURE__RUNNERLEFTOVERRETENTIONDAYS` | 30 | Days after a 3D runner's view was installed before its trained result and prepared state are deleted (no more "finish again" or replay export). Results that were never installed are not affected. `0` = keep forever. |
| `Capture:ImportStagingDays` | `CAPTURE__IMPORTSTAGINGDAYS` | 3 | Days without activity before an abandoned capture import folder is deleted (1–365). |
| `Capture:RetentionDryRun` | `CAPTURE__RETENTIONDRYRUN` | true | The three rules above, and deleting unreferenced `.spz` files, only log what they would free ("Capture retention (dry run) would free …"). `false` turns deleting on. Photo retention and the other orphan files are not affected. |
| `Capture:MaxVideoMb` | `CAPTURE__MAXVIDEOMB` | 2048 | Largest walk-along video (streamed to disk, 1–16384). A reverse proxy in front of the app must allow bodies this big on `/api/captures/*/video` ([Running the services](#running-the-services)). |
| `Capture:MaxVideoFrames` | `CAPTURE__MAXVIDEOFRAMES` | 120 | Most frames taken from the video (3–400). |
| `Capture:VideoFramesPerSecond` | `CAPTURE__VIDEOFRAMESPERSECOND` | 2.5 | Target frame rate (ffmpeg decodes 3 candidates per kept frame; the sharpest wins); lowered for long videos to stay under the cap. |
| `Capture:MaxPhotos` | `CAPTURE__MAXPHOTOS` | 200 | Photos per capture (2–1000; the upload form says so). Every step uses all of them. Keep it within wall-geometry's `MAX_PHOTOS` (200) and `MAX_REQUEST_MB` (4096: the textures request carries every photo, ~15–22 MB each at 48 MP), and the splat worker's `MAX_PHOTOS` (600, which also counts the video frames and ~15 anchors). |

**Many photos.** The textures and splat requests stream the photos from disk (each one metadata-stripped on its
own), so the app never holds a capture's photos in memory at once. Run time grows about linearly with the photo
count: hold proposals take ~7–9 s per photo on 4 CPUs (145 photos: ~20 min), footprints and textures likewise
scale ~2.5× from 60 to 145 photos. None of the follow-ups has a time limit; the textures job has
wall-geometry's `TEXTURES_TIMEOUT_S` (2700 s) and the app's `GEOMETRYSERVICE__JOBTIMEOUTMINUTES` (60).

Fixed limits (not configurable): 3 attempts per capture,
drafts removed after 1 day, sweep every 6 hours. Capture photos are stored under the wall-image
storage path (`WALLIMAGE__STORAGEPATH`), in `captures/`.

### Service side (`docker/.env` and container environment)

| Variable | Service | Default | Effect |
|---|---|---|---|
| `COMPUTE_API_KEY` | both | unset | Bearer key. **Required** by both services to listen beyond localhost (they exit with code 2 without it). Compose doesn't demand it: the services are opt-in profiles (`compute`, `gpu`). |
| `COMPUTE_CALLBACK_SECRET` | both | unset | Signs optional callbacks. The app doesn't use them. |
| `ALLOW_OPEN_BIND` | both | unset | `1` = start without a key. Only on a private network. |
| `MAX_IMAGE_MEGAPIXELS` | both | 100 | Photos above this are refused before decoding. |
| `MAX_PHOTOS` | both | 200 / 600 | Images per job (geometry / splat: photos + video frames + anchors). |
| `SOLVE_TIMEOUT_S` / `TEXTURES_TIMEOUT_S` | geometry | 1800 / 2700 | Per-job limit (sized for 200 photos). |
| `TEXTURES_MAX_MEGAPIXELS` | geometry | 200 | Total output size of one textures job. |
| `SPLAT_TIMEOUT_S` | splat | 14400 | Per-job limit (4 h). |
| `MAX_QUEUED_JOBS` | both | 16 / 4 | Queue length. The splat worker runs one job at a time. |
| `RESULT_TTL_S` | both | 3600 | Finished jobs and their files are deleted after this. |

The service READMEs (`docker/wall-geometry/README.md`, `docker/splat-worker/README.md`) list the
rest.

## Troubleshooting

Captures are started under **Wall settings → Wall Shape → 3D model → Compute from photos**, and their results are
listed under **Capture history** there.

### The capture failed

Open **Capture history**; the error is shown with the capture. A capture is tried up to 3 times before it is marked
**Failed**. Common causes:

- A compute service is unreachable. See [When a service is down](#when-a-service-is-down).
- The photos don't overlap enough, e.g. *"sfm-mapping: only 3/14 images registered … shoot more overlap"*.
- *"this photo couldn't be read"* at upload: re-export the photo as JPEG.

A model that was computed but **not activated** is kept, and the message says why. Hold positions stay as they are.

*"3D capture is not available right now"* when starting a capture or adding a video means the server can't measure
this wall without markers: both `GEOMETRYSERVICE__URL` and `SPLATSERVICE__URL` must be set, and both services must be
up and recent enough.

### "No focal length in the photo's EXIF"

Upload the original from the camera roll, not a screenshot, a messenger copy or an edited export.

### The splat worker slows the whole machine down

See "Memory budget" under [splat-worker](#splat-worker-optional). The worker sizes itself to the memory that's free
when a job starts, so other work started later can still squeeze it. Set `SPLAT_MAX_MEMORY_MB` to cap the budget below
what the machine offers, lower `COLMAP_THREADS` (default 4), or run the worker on a machine with more memory.

### Photos with GPS locations

New photos, capture and panel photos alike, are stripped of their location data when they're uploaded. Photos stored
before that can be cleaned under **Wall settings → Wall Shape → Photo location data**; see [Privacy](#privacy).

## Privacy

Phone photos usually contain the GPS location where they were taken, and often more (camera serial
data, depth maps, embedded "live photo" videos).

**Capture photos.** When a capture photo is uploaded, the app reads the two facts it needs (image
size and focal length), then **removes all metadata before storing it**: EXIF including GPS and
orientation, XMP, ICC profiles, comments, and **everything appended after the image itself**
(iPhone gain and depth maps with their own GPS data, Motion Photo videos, vendor trailers). The image
pixels aren't re-encoded, so pixel positions stay exact.

**What's sent to the services:**

| Service | Receives |
|---|---|
| `wall-geometry`, solve | The splat worker's sparse reconstruction (3D points, camera poses, pixel coordinates), image sizes, the phone's gravity direction, hold centres, the wall's declared angles, a measured distance if you gave one, and the current model to line up with. **No photos**. |
| `wall-geometry`, textures | The solved model and the capture photos, already stripped. The service strips metadata again on arrival and never writes the uploaded bytes to disk. |
| `splat-worker` | The capture photos (stripped) and, once there is one, the solved model. The worker decodes, re-encodes and strips each photo while it's still uploading, so the original bytes never reach its disk (COLMAP would otherwise read GPS as a position hint). |

Nothing is forwarded anywhere else. The services keep job results only until `RESULT_TTL_S`
(1 hour by default) and lose everything on restart. When the splat worker runs on someone else's
machine, that person's machine sees your wall photos, so only point the app at workers you trust,
and always over HTTPS with an API key.

**Retention.** Capture photos are deleted 30 days after the capture ends, except for the capture
behind the active model ([Retention](#retention), `CAPTURE__PHOTORETENTIONDAYS`).

**Panel and wall photos.** Every other photo upload is now cleaned before it's stored too: a new
panel (`WallPanelService.StagePanelAsync`), the photos of a full wall update
(`WallBigUpdateService.StageAsync`), the wall photo (`WallService.UploadPhotoAsync`) and gallery
images uploaded through the API, e.g. by a Pi camera (`WallImagesController.Upload`). All of them go through
`StoredPhotoSanitizer`, which removes GPS and all other metadata like the capture path, with two
differences: the EXIF **orientation** is kept (holds are stored in the raw pixel grid, so dropping it
would turn the photo under its holds) and so is the **colour profile**. WebP images (gallery
uploads) are cleaned the same way: their EXIF and XMP go, the colour profile and a non-default
orientation stay. Other formats are stored unchanged. Using a capture photo as a panel photo goes through the same new-panel path,
so it's stored stripped as well.

**Photos stored before this.** Wall Settings → Wall Shape → **Photo location data** →
**Check stored photos** counts the wall's stored photos that still carry a location or other
metadata (wall and panel photos of every generation, gallery snapshots, the copies in the change
history). **Remove location data** then cleans them. Pixels and orientation aren't changed, so holds
stay where they are.

**Scans.** The server erases the place (GPS block and XMP) from a scan's photos when the scan is complete, and from
older scans before a runner gets their files. The time, the camera's and the lens's names and a serial number stay in
the photos. A scan with a photo it cannot clean is not sent to a runner. Videos, depth and raw streams go out as uploaded.
Who started the job is not sent. The scan runner deletes a scan when its job is done. What a failed or interrupted job
leaves on that machine goes once nothing in it changed for 3 days (`--keep-days`) and the server says that no job needs
it; runners from before that keep it until somebody deletes it. Details: [scan-processing.md](scan-processing.md).

**Beta videos.** Phones write the recording location into the video file. Every uploaded beta video
now goes through the background normalizer, which strips the container and per-stream metadata
(including the location tags), chapters, and data and subtitle tracks, whether it re-encodes the clip
or only remuxes it. The rotation is kept, so portrait clips stay upright. Videos stored before this
still carry their metadata. To clean them, open **Administration** (`/administration`) → **Beta
videos** → **Re-encode all** and confirm with **Yes, re-encode all**. "Re-encode not-ready" only
re-queues clips that aren't playable yet, so it skips most old clips. The clips are processed one at
a time in the background.
