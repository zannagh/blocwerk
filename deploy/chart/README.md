# Blocwerk Helm chart

The app as it runs today in `docker/docker-compose.prod.yml`, for Kubernetes: the same images, environment variables
and volumes. Published as `oci://ghcr.io/zannagh/charts/blocwerk` by `.github/workflows/main.yml` when a release is
published, after that release's image is pushed; the chart version equals the app version (the bundle), and the web
image defaults to it.

```sh
helm install blocwerk oci://ghcr.io/zannagh/charts/blocwerk --version X.Y.Z -n blocwerk -f my-values.yaml
```

Every value is documented in [values.yaml](values.yaml); [values.schema.json](values.schema.json) enforces the rules.

| Part | Objects | Off switch |
|---|---|---|
| web (Blazor Server, API, background services, in-process ONNX) | Deployment `<release>`, Service :5050, optional Ingress, PVC `<release>-data` | none |
| Postgres 17 (`pg_stat_statements` preloaded) | StatefulSet + Service `<release>-postgres`, PVC, stats-reset CronJob | `postgres.enabled` (then `postgres.external`) |
| wall-geometry | Deployment + Service `<release>-geometry` :8000 | `geometry.enabled` |
| recognition worker (hold detection and matching, pulls jobs from the app; on the web pod's node) | Deployment `<release>-recognition`, its NetworkPolicy (`recognition.networkPolicy.enabled`) | `recognition.enabled` (then the app recognises in-process) |
| splat-cpu (COLMAP prepare/finish, never trains) | Deployment + Service `<release>-splat-cpu` :8100 | `splatCpu.enabled` (off by default) |
| Aspire dashboard (anonymous: keep the UI private) | Deployment + Service `<release>-aspire` :18888/:18889 | `aspire.enabled` |
| deploy gate | hook Jobs, their ConfigMap, ServiceAccount and Role | `deployGate.enabled` |

Not in the chart, because they are environment-specific: network policies (except the recognition worker's), the legacy-domain redirect, private
ingresses for the dashboard, backups, and every Secret (referenced by name in `secrets.*`).

## Rules

- **One web replica.** The app keeps circuits, edit leases, the feed signal and job queues in its process;
  `web.replicas` is 0 or 1 (0 only for a cutover). The later web/worker split changes this chart, not the rule's reason.
- **Secrets by name only.** `secrets.app` (envFrom), `secrets.postgres`, `secrets.compute`, optional
  `secrets.appsettings`, `secrets.deploy` and `secrets.appleSignin` (a second, optional envFrom on the web container
  with the four `APPLE_SIGNIN_*` keys; unset = Sign in with Apple stays off), and `secrets.recognition` while the
  recognition worker is on. `BLOCWERK__ENCRYPTIONKEY` and the key ring in `keys/` on the data volume
  must be carried over verbatim when moving an installation.
- **splat-cpu is optional** and nothing assumes it. `splat.onRunners: true` (`SPLATSERVICE__ONRUNNERS`) sends
  splat-prepare and splat-finish to 3D runners as jobs (needs `web.env.RUNNERS__MODE` other than `off`; the render
  fails otherwise); with splat-cpu off, `SPLATSERVICE__URL`/`__APIKEY` are not set. Rollback: `splat.onRunners: false`
  plus `splatCpu.enabled: true`.
- **3D scan uploads are large** ([docs/scan-package.md](../../docs/scan-package.md#hosting)). The chart sets nothing
  on the ingress, so the environment must: request bodies up to 2 GiB (a video piece is at most 512 MiB; a scan's
  result zip uploaded by hand or by a runner at most 2 GiB), preferably unbuffered, and no short limit on how long reading
  a request may take. ingress-nginx: `nginx.ingress.kubernetes.io/proxy-body-size: "2g"` (its default is 1m), `proxy-request-buffering: "off"`, `proxy-read-timeout` and `proxy-send-timeout: "600"`. Traefik: no body limit
  by default, but raise the entry point's `transport.respondingTimeouts.readTimeout` (60 s by default). Size
  `web.persistence.data.size` (20Gi by default) for the scans: about 12 GB each, up to 3 waiting per wall. The limits
  are `web.env` entries (`SCAN__MAXPACKAGEGB`, …). A scan must also leave `SCAN__MINFREEDISKGB` (10 GiB by default)
  free on that volume; where the node evicts pods under disk pressure, set it and `RUNNERS__MINFREEDISKMB` above that
  threshold ([docs/3d-capture.md](../../docs/3d-capture.md#free-disk-space)).
- **Publishing:** a GitHub release `vX.Y.Z` (not a prerelease) runs `.github/workflows/main.yml`: its build job pushes
  the image `ghcr.io/zannagh/blocwerk:X.Y.Z` for amd64 and arm64, then its publish-chart job checks that image exists
  for both and pushes chart `X.Y.Z`. If the build fails, no chart is published. Only a release run pushes a plain
  `X.Y.Z` image tag; pushes to main push `X.Y.Z-N` and `latest`, staging `X.Y.Z-preview.N` and `staging`.
  The package `charts/blocwerk` is private on its first push; make it public once in its settings (no API exists for
  that); until then the job's last step (anonymous pull) warns but does not fail. The chart can also be installed from
  git (`deploy/chart` at the release tag), which needs no package at all.

## Recognition worker

`recognition.enabled` (on by default) runs `ghcr.io/zannagh/blocwerk-recognition` next to the app and sets the app's
`RECOGNITION__MODE` (`recognition.mode`, default `queue+fallback`: the app recognises itself while no worker is alive)
and `RECOGNITION__INSTANCEKEY`. Before installing, create the secret both read:

```sh
kubectl -n blocwerk create secret generic blocwerk-recognition \
  --from-literal=RECOGNITION__INSTANCEKEY="$(openssl rand -hex 32)"
```

- The worker pulls jobs from the app (`http://<release>:5050`, runner API) one at a time and serves only `/health`
  (liveness) and `/health/ready` (readiness) on 8080. A job it drops when replaced goes back to the queue when its
  lease expires, so the compute gate does not wait for it.
- `recognition.replicas` is 0 or 1 (the schema refuses more). The app can split a big hold outline batch into one job per
  worker process seen lately, at most `RECOGNITION__OUTLINEMAXCHUNKS` (default 4, at most 8, 1 turns it off) and at least
  `RECOGNITION__OUTLINEMINCHUNKSEEDS` (default 40) seeds each, which only matters when workers run elsewhere; the chart
  does not let `web.env` set `RECOGNITION__*`, so these two come through `secrets.app` if you need them. The worker needs
  ~1.5Gi requested / 3Gi limit and a 2 CPU limit.
- It reads `models/` of the data volume read-only at `/models` and runs on the web pod's node (the volume is
  ReadWriteOnce). Memory: `JOB_MAX_MEMORY_MB` (`recognition.env`) stays ~450 MB under the memory limit.
- Its NetworkPolicy has no ingress rule (probes come from the node) and egress only to the web pods and kube-dns
  (`k8s-app: kube-dns` in `kube-system`). A namespace-wide policy that also selects the worker widens that; exclude
  it there (`app.kubernetes.io/component NotIn [recognition]`).

## Choosing the hold detector

Both pods read the same `models/` folder of the data volume, under different paths: `/app/models` in the web pod,
`/models` in the recognition pod. To switch to another model file (here `blocwerk-holds-2026-12-29-l.onnx`), put it
into that folder and set both:

```yaml
web:
  env:
    BLOCWERK__HOLDDETECTION__MODELPATH: models/blocwerk-holds-2026-12-29-l.onnx   # the file the app detects with and names in every job
recognition:
  env:
    RECOGNITION__WARMMODEL: blocwerk-holds-2026-12-29-l.onnx            # the file name only, loaded when the worker starts
```

- **The web setting decides.** A job names its model by SHA-256; the worker takes the file with that hash from
  `/models`, or fetches it from the app into `/tmp`.
- **Only the web setting switched:** detection uses the new file. The worker still loads the old one at its start and
  replaces it at the first job, which therefore takes longer.
- **Only the worker setting switched:** detection stays on the old file; the worker just loads the wrong one first.
- Use this full name: it wins over a `Blocwerk:HoldDetection:ModelPath` in your `appsettings.json` (the
  `appsettings.template.json` files have that key). The shorter `HOLDDETECTION__MODELPATH` does nothing then.
- **Check which file was loaded.** The web pod logs `[Hold Detection] YOLO model loaded from <path>` when detection
  loads it. A file that cannot be loaded does not stop anything: detection falls back to colour search and only warns
  (`Model not found at …, using color-based detection` or `YOLO failed (…)`). The worker logs
  `Model <name> (<sha256>) loaded`.
- The chart does not derive one setting from the other.
- To go back, set both to the old file again (the defaults: `models/climbingcrux.onnx` and `climbingcrux.onnx`).

## Deploy gate

The in-cluster form of `docker/prod/autodeploy.sh` (ArgoCD hooks; `helm upgrade` runs them as pre-upgrade hooks):

1. **PreSync, web** (`files/deploy-gate.sh`): reads the running web pods' `blocwerk.app/rollout` fingerprint (a hash of
   the pod spec: image, env, volumes, resources) from the kube API and compares it with this sync's. Unchanged or not
   running: done. Otherwise it waits while `/health/ready-to-deploy` says `busy` (`maxDefer` polls, then on while
   `/health/busy-eta` reports an end, up to `etaMaxDefer`), announces the maintenance, waits `announceGraceSeconds`,
   forces `POST /api/v1/maintenance/flush-edits`, and lets the sync replace the pod.
2. **Sync wave 1, workers** (`files/compute-gate.sh`): for each enabled worker whose fingerprint changed, two
   consecutive idle polls of `/v1/info`, at most `computeMaxDefer` busy polls. The workers are wave 2.

The gate pods are the only ones with a kube API token (get/list pods in the namespace); with a NetworkPolicy, they
need egress to the API server.

## Optional: power management for a runner machine

If your runner machine is switched off when nobody needs it, Blocwerk can ask for it to be switched on when a job
is waiting, and say so again when it is no longer needed. A wake happens only for the job kinds in `kinds` (default
`process-scan`) and only when no shared instance runner is online at all. This is off by default; with
`runners.wake.enabled: false` nothing is rendered and nothing is called. You provide a small webhook; the chart only
points Blocwerk at it:

```yaml
runners:
  wake:
    enabled: true
    url: https://power.example.net/blocwerk
    secret: {name: blocwerk-wake, key: token}   # an existing Secret; the token is never set in values
    # timeoutSeconds: 10, retries: 3, bootMinutes: 10, idleMinutes: 10, cooldownMinutes: 30,
    # kinds: ["process-scan"], allowHttp: false
```

The render fails when it is enabled without `url` or `secret`. The token reaches the pod only as a `secretKeyRef`
(`RUNNERS__WAKE__TOKEN`); the other values become `RUNNERS__WAKE__*` variables of the web pod.

**The webhook contract.** Blocwerk sends `POST` with a JSON body and `Authorization: Bearer <token>`:

- Wake: `{"action": "wake", "instance": "...", "requestId": "...", "reason": "...", "jobs": ...}`
- Release: `{"action": "release", "instance": "...", "requestId": "..."}`

Any 2xx answer means accepted. Each try has its own timeout (`timeoutSeconds`). On a network error or a 5xx answer
Blocwerk tries up to 3 times, at 0 s, 30 s and 2 min; a 4xx answer is not tried again. A wake that is not followed by a
runner calling within `bootMinutes` counts as failed, and no new wake is made for `cooldownMinutes`. A release is sent
only for a wake Blocwerk itself requested, and only once the machine has had nothing to do for `idleMinutes`. The URL
must be https unless `allowHttp` is true (a trusted network only).

A neutral example hook (any small web service or serverless function will do; the command is whatever switches your
machine on or off):

```sh
#!/bin/sh
# Called with the request body on stdin; the web server in front of it has already checked the bearer token.
case "$(jq -r .action)" in
  wake)    /usr/local/bin/power-on-machine ;;
  release) /usr/local/bin/power-off-machine ;;
esac
```

## Tests

`tests/chart-test.sh` (lint, render every `ci/*-values.yaml`, kubeconform, the rules above) and
`tests/compare-compose.sh` (environment names and mounts against the compose file; every difference listed with its
reason). Both run in CI.
