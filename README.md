# Blocwerk

[![Latest](https://img.shields.io/github/v/release/zannagh/blocwerk?logo=github&label=Latest%20Release&color=green)](https://github.com/zannagh/blocwerk/releases)
[![LatestPre](https://img.shields.io/github/v/release/zannagh/blocwerk?include_prereleases&label=Latest%20(Pre)Release&logo=github)](https://github.com/zannagh/blocwerk/releases)
[![Main](https://img.shields.io/github/actions/workflow/status/zannagh/blocwerk/main.yml?label=Main&logo=github)](https://github.com/zannagh/blocwerk/actions/workflows/main.yml)
[![CodeQL](https://img.shields.io/github/actions/workflow/status/zannagh/blocwerk/codeql.yml?label=CodeQL&logo=github)](https://github.com/zannagh/blocwerk/actions/workflows/codeql.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-blue)](LICENSE)

<p align="center">
<img alt="Blocwerk" src="images/logo.png" width="112" />
</p>

<p align="center">
A self-hostable app to set, share and track boulders on a climbing wall. Photograph the wall or scan it with an iPhone, let it find the holds, pick a few of them into a line, and log your attempts, sends and flashes. It started on a home wall and is built for one wall or a few, and the people who climb on them. The server and web app live here; [Blocwerk for iPhone](https://github.com/zannagh/blocwerk-companion) is its iOS app. The official instance runs at [blocwerk.app](https://blocwerk.app).
</p>

<p align="center">
<img alt="Wall overview" src="images/wall-detail.webp" />
</p>

### Features

Blocwerk is built around the thing that makes home walls annoying to track: the wall keeps changing. Holds get stripped, moved and re-set, and everything you ever set on it should survive that. Most of the design follows from there.

* **Set your wall up from photos or a scan.** One photo for a small wall, a grid of panel photos for a big one, plus the overhang angle so grades and progression reflect what you actually climb on. With the iPhone app you can also film the wall with its LiDAR sensor; the scan becomes a 3D model of the wall and the starting point of a new wall (this part needs a 3D runner, see *Self-hosting*).
* **Holds are detected for you.** A model finds the holds and traces their outlines, and an editor lets you fix what it got wrong: move, reshape, recolour, delete, or add the ones it missed. A hold inventory page lists a wall's holds.
* **Set boulders by picking holds.** Start, normal and top holds, plus a foothold rule (all kickboard holds on, or only the ones you marked). Save as a draft or publish, name it yourself or let it name one for you.
* **Font and V grades.** Pick the system you think in and everyone else still sees theirs. If a grade is optimistic, others can propose a different one.
* **Tick attempts, sends and flashes.** Sessions start and end on their own and get grouped into activities, so you do not have to remember to press start.
* **Progression that means something.** A rolling rating with an equivalent grade, training volume, and a per-year activity grid.
* **Wall updates that do not throw your boulders away.** When you reset part of the wall, a guided update carries over the holds that stayed, links the ones that moved between panels, and flags the boulders whose holds actually changed. Old boulders stay viewable at the wall generation they were set on, and a boulder that needs a look can be compared between *Now* and *Then*.
* **The social bits.** Star ratings, favourites, comments, multiple setters per boulder, and beta videos. Anyone with an account can report a comment, video, photo, boulder or person and block people; wall admins review reports. The community rules are agreed to at sign-up.
* **Sharing.** Read-only links for a whole wall or a single boulder, and invite links for actual members. An instance can name one wall as its demo wall, which anyone can read without an account.
* **Kiosk mode.** A tablet on the wall registers itself, an admin approves it from their phone, and whoever is climbing just taps their name to log ticks. No logging in with chalky hands.
* **Training log.** Hangboard and pull-up sets, counted into the same progression.
* **Installable as a PWA.** Attempts, ratings, favourites and comments are queued offline and replayed when the wifi comes back.
* **A public REST API.** Personal and wall-scoped API keys. I use a wall key for a Raspberry Pi that posts the attic temperature and uploads a photo of the wall.
* **Sign-in.** Email and password with optional two-factor, GitHub, Google and Microsoft sign-in, and Sign in with Apple when the instance configures it.
* **The iPhone app.** [Blocwerk for iPhone](https://github.com/zannagh/blocwerk-companion) uses the same accounts and walls, scans walls, works offline and can sync sessions with Apple Health. Push notifications to the app need the instance's Apple push key ([`docs/runbooks/apns.md`](docs/runbooks/apns.md)).
* **The Android app.** [Blocwerk for Android](https://github.com/zannagh/blocwerk-companion/tree/main/android) is blocwerk.app in a small app. `BLOCWERK__ANDROIDAPP__CERTFINGERPRINTS` names its signing keys ([`docs/runbooks/android-app.md`](docs/runbooks/android-app.md)).
* **Optional extras.** Web Push notifications, SMTP for signup and password recovery, an admin dashboard, and a Prometheus endpoint.

#### Finding a boulder

Every boulder on the wall in one list, with its hold count, who set it, what people rated it and the grade in your own system. Filters narrow it down, and anything whose holds changed in the last wall update is flagged so you know it needs another look.

<p align="center">
<img alt="Boulder list" src="images/boulder-list.webp" />
</p>

#### Setting a boulder

The wall photo dims down so the line you are looking at is the only thing that stands out. Attempt, send and flash are one tap away, and the rules of the boulder are spelled out rather than implied.

<p align="center">
<img alt="Boulder detail" src="images/boulder-detail.webp" />
</p>

Creating one works the same way, except every detected hold is outlined and you tap the ones you want. Multi-panel walls get a panel switcher, so a big wall does not turn into one unusable photo.

<p align="center">
<img alt="Creating a boulder" src="images/boulder-create.webp" />
</p>

#### On the phone

The whole thing is mobile first, because that is what you actually have on you between attempts. It installs as a PWA, and ticks you log while the wifi is down get replayed once it comes back.

<p align="center">
<img alt="Boulder detail on a phone" src="images/boulder-detail-mobile.webp" width="320" />
</p>

#### Progression

<p align="center">
<img alt="Activity and progression" src="images/activity.webp" />
</p>

### Self-hosting

The published image is `ghcr.io/zannagh/blocwerk`, multi-arch for `linux/amd64` and `linux/arm64`. There is a working compose file at [`docker/docker-compose.yml`](docker/docker-compose.yml) with Postgres, the app, the hold-recognition worker and an OpenTelemetry dashboard. Start from that one, it has the reasoning behind each setting in comments. On Kubernetes there is a Helm chart, `oci://ghcr.io/zannagh/charts/blocwerk`, described in [`deploy/chart/README.md`](deploy/chart/README.md).

```bash
cp docker/appsettings.template.json docker/appsettings.json
# edit docker/appsettings.json, then
docker compose -f docker/docker-compose.yml up -d
```

The app listens on port 5050 over plain HTTP and expects a reverse proxy in front of it for TLS. Mine is Caddy. Forwarded headers are honoured.

A few things worth knowing before you run it:

* **`appsettings.json` wins over environment variables, key by key.** A key that is present in the JSON is used; the env var is the fallback for that key. If you set `WALLIMAGE__STORAGEPATH` but the mounted JSON also has `Blocwerk:WallImage:StoragePath`, the JSON wins and your volume mount quietly does nothing. Leave the key out of the JSON if you want to drive it from the environment.
* **Mount `./dpkeys:/app/keys`.** That is the DataProtection key ring. Without it, every redeploy logs everyone out and makes kiosk registrations and TOTP secrets unreadable.
* **The detection model is not in the repository.** It is large, so it is gitignored. Put `climbingcrux.onnx` in a `models/` folder next to the app (for `dotnet run`, `src/Blocwerk.Web/models/`), or point `HOLDDETECTION__MODELPATH` at wherever you keep it. The model comes from [climbingcrux_model](https://github.com/mkurc1/climbingcrux_model) by Michał Kurcewicz. That repository is under the MIT licence; the model file itself names Ultralytics YOLOv9c and AGPL-3.0. See [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
* **A second detector, `blocwerk-holds-2026-12-29-l.onnx` (or a later `blocwerk-holds-<date>-l.onnx`), can be used instead** (LibreYOLO, start weights under Apache-2.0; it marks volumes less reliably). Nothing changes unless you choose it: put the file into the same `models/` folder and set the environment variable `BLOCWERK__HOLDDETECTION__MODELPATH` to `models/blocwerk-holds-2026-12-29-l.onnx` (it wins over `appsettings.json`; the shorter `HOLDDETECTION__MODELPATH` does not, if the file has `Blocwerk:HoldDetection:ModelPath`, as one made from an `appsettings.template.json` does). With the compose files, set it and `RECOGNITION__WARMMODEL` in `.env`; `docker/docker-compose.prod.yml` mounts the model by name, so also add the new file to the volumes of `blocwerk` and `recognition` there. The Helm chart mounts the whole folder. The recognition worker takes its own setting for the file it loads at start, `RECOGNITION__WARMMODEL` (the file name only); see [the chart's notes](deploy/chart/README.md#choosing-the-hold-detector). The log line `[Hold Detection] YOLO model loaded from <path>` says which file detection loaded; a file that cannot be loaded only logs a warning and detection falls back to colour search. To go back, set the old values again.
* **Suggested pull directions need their own model file, `pull-direction-2026-12-30.onnx`.** Put it into the same `models/` folder (with `docker/docker-compose.prod.yml`, add it to the volumes of `blocwerk` there); the app takes only exactly this file. Without it nothing is suggested, and one log line says so. See [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
* **Email and push are optional.** Leave `SMTP__*` and `VAPID__*` empty and those features stay dormant instead of breaking.
* **Signing in with a personal API key is off by default.** It exists for automation (Playwright) against an instance you control. See [`docs/api-key-login.md`](docs/api-key-login.md) before setting `BLOCWERK__AUTH__APIKEYLOGIN__ENABLED`. It also needs an allow-list of user ids, and the same page covers `Blocwerk:Server:TrustedProxies` for the forwarded-headers trust.
* **Wall roles.** The owner and admins run a wall, moderators may edit holds, members climb, and a **guest** is read-only. Admins change roles in the wall's members list.
* **Hidden accounts.** `BLOCWERK__HIDDENUSERIDS` (comma-separated user ids) hides accounts, such as an app store review account, from everyone but themselves. See [`docs/hidden-accounts.md`](docs/hidden-accounts.md).
* **Contact address and community rules.** The legal pages name `info@blocwerk.app` as the operator's address (`BlocwerkContact`) and show the community rules in `src/Blocwerk.Core/Legal/CommunityRules.md`. If you run your own instance, replace both before you open it to other people.
* **Demo wall.** `BLOCWERK__DEMOWALLID` names a wall marked as the demo, which anyone can read without an account (`GET /api/v1/demo`). It can't be joined or shared. See *Demo wall* in [`docs/companion-api.md`](docs/companion-api.md).
* **Landing page.** `BLOCWERK__OFFICIALINSTANCE=true` is for the project's own server: a signed-out visitor at `/` then sees a landing page (with Features, Docs and a page for gym owners) instead of "Get Started". Off by default, so your instance looks as it always did. `BLOCWERK__APPSTOREURL` (https) adds an App Store badge to it. Helm: `web.env.BLOCWERK__OFFICIALINSTANCE` and `web.env.BLOCWERK__APPSTOREURL`.
* **Public walls.** `BLOCWERK__PUBLICWALLS__ENABLED=true` lets a wall's owner make the wall readable by anyone without an account (name, photos, holds and published boulders; visitors change nothing). The same switch opens the gyms to somebody signed out: `/public/gyms` lists the gyms that are not hidden, with their maps, sections and public walls. Off by default. The app refuses to start with it on while `Blocwerk:Server:TrustedProxies` is empty, unless `BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY=true`.
* **Database connections.** The app opens at most 60 connections and closes unused ones after 30 seconds. `POSTGRES__MAXPOOLSIZE` and `POSTGRES__IDLELIFETIMESECONDS` (at least 10) change that; keep the first below Postgres' own `max_connections` (100 by default).
* Wall photos, panel photos and avatars live in Postgres. Gallery uploads, beta video clips and the derived image cache live on disk, so give them volumes.

#### 3D scans and the optional runner

Everything above works with only the app and Postgres. Turning an iPhone scan into a 3D model of the wall, and the photo-real 3D view, need a **runner**: a machine with a GPU that connects out to your server, claims jobs and posts the results. Without one, scans still upload and are stored, but *Process this scan* waits with "none online"; new walls cannot be started from a scan; the 3D view falls back to the splat worker if you run one, and is otherwise absent.

To use a runner:

* Set `RUNNERS__MODE` to `auto` or `always` (the application default is `auto`; the Helm chart and the production compose file default to `off`, which closes the runner routes).
* Give the runner a key: a wall admin creates one under the wall's 3D runners, or set `RUNNERS__DEPLOYMENT__ENABLED=true` and `RUNNERS__DEPLOYMENT__KEY` for a runner that serves the whole instance. The runner connects to your server's public HTTPS address.
* Set `SCAN__CREATEENABLED=true` if new walls should be started from a scan (default off).
* Scans are large (a 30-minute scan is about 12 GB; a package may be up to 14 GB by default, `SCAN__MAXPACKAGEGB`). Allow request bodies of 2 GiB on the reverse proxy and keep disk free (`SCAN__MINFREEDISKGB`, default 10).
* `RUNNERS__WAKE__*` can wake a sleeping machine when there is a job.

The photo-real 3D training runner is in this repository (`docker/splat-worker`, `python -m splatworker.gpurunner`). 3D scans need a runner that runs the scan pipeline (`process-scan`). That is a project of its own, [blocwerk-3d-generation](https://github.com/zannagh/blocwerk-3d-generation), under the same license. Its `scan-runner` needs Linux, Python, `ffmpeg`, Docker with an NVIDIA GPU, and a CUDA image of COLMAP that you pull yourself. By default it takes no job with less than 60 GB of free disk. There is no release or ready-made image of it yet: you install it from the source, as its [README](https://github.com/zannagh/blocwerk-3d-generation/blob/main/scan-pipeline/README.md) describes. What it exchanges with the server is specified in [`docs/scan-processing.md`](docs/scan-processing.md). [`docs/scan-package.md`](docs/scan-package.md) and [`docs/3d-capture.md`](docs/3d-capture.md) describe the rest.

<p align="center">
<img alt="Administration dashboard" src="images/admin.webp" />
</p>

### Building from source

Needs the .NET 10 SDK and a Postgres to talk to. Hold recognition comes as NuGet packages (`Blocwerk.Recognition.Abstractions`, `Blocwerk.HoldDetection`) from [zannagh/blocwerk-recognition](https://github.com/zannagh/blocwerk-recognition) on GitHub Packages, which needs a token even to read. `nuget.config` names the feed; give NuGet the credentials from your environment:

```bash
export NuGetPackageSourceCredentials_zannagh="Username=<github user>;Password=<token with read:packages>"
```

```bash
# Postgres
docker compose -f docker/docker-compose.yml up -d postgres

# Run it
dotnet run --project src/Blocwerk.Web

# Tests
dotnet test
```

It runs on port 5050 because 5000 is taken by AirPlay on macOS. Migrations are applied automatically at startup, so there is no separate database setup step.

**On a Mac, hold recognition runs in the worker container.** OpenCV's native library ships for Linux only, so in-process recognition cannot work on macOS and the tests that need OpenCV skip there (CI runs them on Linux). Run the app in queue mode and the recognition worker's arm64 image next to it, with the same instance key on both sides:

```bash
export RECOGNITION__INSTANCEKEY="$(openssl rand -hex 32)"
RECOGNITION__MODE=queue dotnet run --project src/Blocwerk.Web

# second terminal, same RECOGNITION__INSTANCEKEY; docker/models holds the ONNX models
docker run --rm --platform linux/arm64 \
  -e RECOGNITION__SERVER=http://host.docker.internal:5050 \
  -e RECOGNITION__INSTANCEKEY \
  -v "$PWD/docker/models:/models:ro" \
  ghcr.io/zannagh/blocwerk-recognition:0.1.1
```

The main projects are `Blocwerk.Core` (entities, services, EF Core), `Blocwerk.Authentication`, `Blocwerk.Contracts` and `Blocwerk.Client` (the API's types and a client), `Blocwerk.Shared.Ui` and `Blocwerk.Web` (Blazor Server, the REST API and everything user-facing). Hold recognition (ONNX detection, the OpenCV outlines and matcher) and the recognition worker live in [zannagh/blocwerk-recognition](https://github.com/zannagh/blocwerk-recognition).

Two honest limitations while you are in there: outlines come from a segmentation step that is switched on by default (`HoldDetection:Outlines:Enabled`) and still needs the editor now and then, and the colour classification is bad enough that recolouring with the paint tool is part of the normal workflow.

### Versioning and releases

Versioning is handled by [GitVersion](https://gitversion.net/) and the images are published to GHCR by the `Main` workflow.

The version follows the type of each commit on `main` since the last release, read from a [conventional commit](https://www.conventionalcommits.org/) subject, `type(optional-scope)!: subject` (`GitVersion.yml`):

| Commit | Next version |
|---|---|
| any type with `!` before the colon, as in `feat!:` or `fix(api)!:`, or a body line that starts with `BREAKING CHANGE: ` | major |
| `feat` | minor |
| `fix`, `perf` | patch |
| `refactor`, `chore`, `ci`, `docs`, `build`, `test`, `style`, `revert`, and any subject that is not a conventional commit | patch |

The highest bump since the last release wins: after `1.4.1`, fixes and chores build `1.4.2-N`, and from the first `feat` on the builds are `1.5.0-N`. `N` counts the commits since that release, so each build of `main` has a version of its own.

* **Prereleases** are created automatically on every push to `main` that changes code. What counts is the files, not the commit type: a commit that only touches Markdown, YAML or HTML files outside `.github/workflows/` builds no image and gets no prerelease (`build/push-has-code.sh`).
* **Releases** are created manually through GitHub Releases.
* Only a release pushes the plain version tag (`ghcr.io/zannagh/blocwerk:0.1.1`), which the release's Helm chart points at. A push to `main` pushes `0.1.2-17` and `latest` (a release pushes `latest` too); a push to `staging` pushes `0.1.2-preview.3` and `staging`.
* Versions look like `0.1.1` for releases and `0.1.2-17` for prereleases.

### Pull request titles

Pull requests are squash-merged, so the title becomes the commit on `main`. The `PR title` workflow fails a pull request whose title is not a [conventional commit](https://www.conventionalcommits.org/):

```
type(optional-scope)!: subject
```

For example `feat(gyms): log climbs by grade` or `fix: blank 404 on public pages`. The title is one line of at most 72 characters, and a space follows the colon.

| Type | Use it for | Version |
|---|---|---|
| `feat` | something a user or an API client can newly do | minor |
| `fix` | a bug fix | patch |
| `perf` | the same behaviour, faster | patch |
| any type with `!`, as in `feat!:` or `fix(api)!:` | a change that breaks an API client, a deployment or stored data | major |
| `refactor`, `chore`, `ci`, `docs`, `build`, `test`, `style`, `revert` | everything users do not notice | none |

The version column is what a type asks for, and GitVersion follows it. `none` asks for nothing, but every build of `main` counts on from the last release by at least a patch.

Two titles that GitHub writes are rejected and need a new title: `Revert "…"` from the revert button (use `revert: …`) and Dependabot's `Bump x from 1 to 2` (use `chore(deps): …`).

Production pulls new images by polling GHCR on a schedule rather than exposing an inbound webhook, and it waits on `/health/ready-to-deploy` so a deploy never lands in the middle of somebody's wall update.

### Issues and feature requests

Open an issue on the [GitHub repository](https://github.com/zannagh/blocwerk/issues). This is a hobby project, so I make no promises about turnaround, but bugs do get fixed. Problems with the hosted instance at blocwerk.app, or with its content, can also go to info@blocwerk.app (the page at `/support`). For a security problem, write to info@blocwerk.app rather than opening a public issue.

### License

Blocwerk is licensed under the [GNU AGPL v3](LICENSE), and so is [Blocwerk for iPhone](https://github.com/zannagh/blocwerk-companion).
