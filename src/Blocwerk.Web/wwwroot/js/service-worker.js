/*
 * Blocwerk service worker.
 *
 * HONEST SCOPE — this is a Blazor *Server* app. A service worker CANNOT render server pages
 * offline: every interactive page is produced by the server over SignalR, so there is nothing to
 * cache for them. What it does buy us:
 *   1. The static shell (CSS/JS/manifest/icons) is cached, so an installed PWA opens instantly and
 *      its chrome renders even with no network. Only the stable-path files are precached on
 *      install; the fingerprinted CSS/JS join the cache on the first online load (see below).
 *   2. The queued /api/offline/* POSTs can be attempted the moment the SW is up, independent of
 *      the SignalR circuit — though those requests are ALWAYS network-only here; the queue owns
 *      their retry/idempotency, and a cached POST would be meaningless.
 *   3. Navigations that fail offline fall back to a tidy /offline.html instead of the browser's
 *      dinosaur, or (PR 3.9) go to the offline gym client under /v/ when it is precached and covers the
 *      route: the offline client section below.
 *
 * NEVER cached: anything under /api/* and /_blazor/* (SignalR), and any non-GET request. Those are
 * strictly network-only so auth, the circuit and the offline queue always talk to the live server.
 * The one exception is the content-addressed wall assets (/api/walls/{w}/a/{sha}[/{width}]): immutable bytes,
 * cache-first per identity partition, in the wall-asset cache section below.
 *
 * Page <-> worker messages carry `proto` (PROTO below). Both sides ignore a message whose proto or type they
 * do not know, and the worker never depends on the page talking to it: skipWaiting + clients.claim means a new
 * worker can end up serving an older page's JS (and the reverse), and that pairing must stay harmless.
 *
 * NICE-TO-HAVE not implemented: the Background Sync API could flush the queue when the tab is
 * closed. The baseline here is the existing `online` event + circuit-reconnect flush in
 * offline-queue.js / blazor-boot.js, which covers the tab-open case; Background Sync would only add
 * closed-tab flushing and needs its own IndexedDB replay in the SW, so it is deferred.
 */
const CACHE = 'blocwerk-shell-v6';
const PROTO = 1;

// NO importScripts here: on Linux WebKit (WPE) it makes the first install hang now and then (the worker stays in
// 'installing' and asks for nothing, also after a reload; 6 of 50 runs with four imports, and still now and then with
// one). So everything the worker does lives in this file, above 300 lines on purpose.

/*
 * The on-device wall-asset cache (design 2026-10-21 §6.6, §6.7).
 *
 * GET /api/walls/{w}/a/{sha}, /a/{sha}/{width}, the view3d document /d/view3d/{sha} (PR 2.8) and the Phase 3 data
 * documents /d/{wall|holds|boulders|gallery|comments}/{sha} (PR 3.1) are content-addressed (their bytes never change),
 * so they are served cache-first from `bw-a1-{partition}-img` (images) or `-3d` (everything else, the JSON documents
 * included), keyed `/__bw/{sha}[/{width}]`: the
 * key drops the wall, `token`, `rev` and `bwretry`, because the bytes are fully named by the sha. A miss goes to the
 * network and only a plain 200 whose ETag names the sha is stored (a proxy's 200 error page carries none). 404s, 206s, Range requests and anything uncacheable stay network-only.
 *
 * THE PARTITION. Each page (client) gets its label from /api/me/cache-partition, once, at its first asset request:
 * that is the cookie identity the page's requests carry, with no page cooperation needed, so a page with old JS (or
 * none) is cached correctly. The newest answer from any page is the browser-wide `current` label, because the cookie
 * is shared by every tab. A request captures its page's label at fetch start and is cache-backed only while that
 * label is `current`; before the put it re-checks, and a switch in between discards the response. So:
 *   - a switch (sign-in, sign-out, a kiosk re-bind) stops serving the old partition the moment any page learns it;
 *   - a tab still showing the old identity goes network-only rather than reading or writing either partition;
 *   - `none` (or a failed lookup) is network-only.
 * Wiping the old partition is the page's job (2.7's wipe rules), never this file's.
 *
 * OFFLINE. An unreachable lookup (no network, a 5xx such as the proxy's 502 during a deploy, a body that is not the
 * endpoint's JSON) falls back to the last label, kept in `bw-sw-state` so it survives the worker being stopped. The
 * cookie cannot change while the server is unreachable, so that is still the identity on the wire. That outcome is
 * not remembered for the page, so its next asset asks again.
 *
 * SLOW LOOKUP. A page shares ONE in-flight lookup for all its requests. A request that has waited
 * ASSET_LOOKUP_TIMEOUT_MS for it goes READ-ONLY on the last known label: a hit is served from that partition's cache,
 * a miss goes to the network and is never stored. From then on the page's further requests answer read-only at once,
 * without waiting, until the lookup settles (and is remembered) or fails. The lookup itself is aborted only after
 * ASSET_LOOKUP_ABORT_MS. Reading only the last label's own cache is safe: a sign-out or switch wipes the old
 * partition page-side (rule 1, the signed-out page), and nothing is written under a label not confirmed for the page.
 *
 * STORAGE REFUSED. Any error from the cache (QuotaExceededError, a full device, a private window) leaves that asset
 * network-only, and a refused open or put posts `asset-refused` to the page. The page always gets the network
 * response; caching never fails a request.
 *
 * `unknown` (the server could not resolve the partition) is an answer like `none`: network-only, never the last label.
 */
const ASSET_ROUTE = /^\/api\/walls\/[^/]+\/(?:a\/([0-9a-f]{64})(?:\/(\d{1,5}))?|d\/(?:view3d|wall|holds|boulders|gallery|comments)\/([0-9a-f]{64}))$/;
const ASSET_PARTITION_URL = '/api/me/cache-partition';
const ASSET_LABEL = /^(anon|[uk]-[a-z2-7]{20})$/;
const ASSET_STATE_CACHE = 'bw-sw-state';
const ASSET_STATE_KEY = '/__bw/partition';
const ASSET_MAX_CLIENTS = 64;
const ASSET_LOOKUP_TIMEOUT_MS = 2500;
const ASSET_LOOKUP_ABORT_MS = 30000;

const assetPartitions = {
    current: null,
    issued: 0,
    applied: 0,
    byClient: new Map()
};

function assetRoute(url) {
    const match = ASSET_ROUTE.exec(url.pathname);
    if (!match) {
        return null;
    }
    // A document is keyed by its sha alone, like an original: one sha names one set of bytes.
    return { sha: match[1] || match[3], width: match[2] ? Number(match[2]) : null };
}

function assetKey(route) {
    return `${self.location.origin}/__bw/${route.sha}` + (route.width === null ? '' : `/${route.width}`);
}

// Only a real identity label caches. `none`, `offline` and anything malformed are network-only.
function isCachingPartition(label) {
    return typeof label === 'string' && ASSET_LABEL.test(label);
}

function readStoredPartition() {
    return caches.match(ASSET_STATE_KEY, { cacheName: ASSET_STATE_CACHE })
        .then(stored => (stored ? stored.text() : null))
        .catch(() => null);
}

// Writes the label served NOW, read after the open: of two writes under way, the later one cannot leave an older label.
// The old entry goes first: two writes at once leave WebKit with two entries, and a later put replaces only one of them,
// so the label of a person who signed out would stay beside the new one. A worker that ends in between leaves none: locked.
function storePartition() {
    return caches.open(ASSET_STATE_CACHE)
        .then(cache => cache.delete(ASSET_STATE_KEY)
            .then(() => cache.put(ASSET_STATE_KEY, new Response(assetPartitions.current))))
        .catch(() => undefined);
}

// The server's answer for the cookie this request carries, as `{ label, settled }`. Only a real answer is settled
// (remembered for the page); a fallback is not. Answers apply in the order they were asked, so a slow lookup never
// overwrites a newer one.
function lookupPartition() {
    const seq = ++assetPartitions.issued;
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), ASSET_LOOKUP_ABORT_MS);
    return fetch(ASSET_PARTITION_URL, { credentials: 'same-origin', cache: 'no-store', signal: controller.signal })
        .then(readPartitionAnswer, () => undefined)
        .then(answer => {
            if (controller.signal.aborted) {
                return { label: 'none', settled: false };
            }
            if (answer === undefined) {
                return lastKnownPartition().then(label => ({ label, settled: false }));
            }
            const label = isCachingPartition(answer) ? answer : 'none';
            if (seq > assetPartitions.applied) {
                assetPartitions.applied = seq;
                if (label !== assetPartitions.current) {
                    assetPartitions.current = label;
                    storePartition();
                }
            }
            return { label, settled: true };
        })
        .catch(() => ({ label: 'none', settled: false }))
        .finally(() => clearTimeout(timer));
}

// The endpoint's `partition`, or undefined when the server could not answer: a 5xx, status 0, an opaque or
// redirected response, or a body that is not its JSON. A 4xx is an answer and means `none`.
function readPartitionAnswer(response) {
    if (!response || response.type !== 'basic' || response.status === 0 || response.status >= 500) {
        return undefined;
    }
    if (!response.ok) {
        return 'none';
    }
    return response.json().then(
        body => (body && typeof body === 'object' && 'partition' in body ? body.partition : undefined),
        () => undefined);
}

function lastKnownPartition() {
    if (assetPartitions.current !== null) {
        return Promise.resolve(assetPartitions.current);
    }
    return readStoredPartition().then(stored => {
        const label = isCachingPartition(stored) ? stored : 'none';
        if (assetPartitions.current === null) {
            assetPartitions.current = label;
        }
        return assetPartitions.current;
    });
}

// The page's entry: its one shared lookup, and once settled its label.
function entryFor(clientId) {
    const byClient = assetPartitions.byClient;
    let entry = byClient.get(clientId);
    if (!entry) {
        entry = { label: null, slow: false };
        entry.lookup = lookupPartition().then(result => {
            if (result.settled) {
                entry.label = result.label;
            } else if (byClient.get(clientId) === entry) {
                byClient.delete(clientId);
            }
            return result;
        });
        byClient.set(clientId, entry);
        if (byClient.size > ASSET_MAX_CLIENTS) {
            byClient.delete(byClient.keys().next().value);
        }
    }
    return entry;
}

// The page's label as `{ label, readOnly }`; see SLOW LOOKUP above for `readOnly`.
function partitionFor(clientId) {
    if (!clientId) {
        return Promise.resolve({ label: 'none', readOnly: false });
    }
    const entry = entryFor(clientId);
    if (entry.label !== null) {
        return Promise.resolve({ label: entry.label, readOnly: false });
    }
    const readOnly = () => lastKnownPartition().then(label => ({ label, readOnly: true }));
    if (entry.slow) {
        return readOnly();
    }
    let timer;
    const waited = new Promise(resolve => { timer = setTimeout(() => resolve(null), ASSET_LOOKUP_TIMEOUT_MS); });
    return Promise.race([entry.lookup.then(result => ({ label: result.label, readOnly: false, fallback: !result.settled })), waited])
        .then(answer => {
            clearTimeout(timer);
            if (answer !== null) {
                return answer;
            }
            entry.slow = true;
            return readOnly();
        });
}

// `sw-refresh-partition` from a page that saw the worker serve another label than its own (sw-info's `partition`):
// forget what that page was told and ask the server again, so `current` follows the cookie even on a page that loads
// no /a/ image (which is otherwise the only thing that makes the worker look). Resolves with the fresh label.
// An answer of the server is written again even when `current` has it already: an earlier write can have failed, and
// the offline client goes by what is written (asset-mirror.js). Resolves only once it is.
function refreshPartition(clientId) {
    forgetLockedPartition();
    if (!clientId) {
        return lookupPartition().then(writtenLabel);
    }
    assetPartitions.byClient.delete(clientId);
    return entryFor(clientId).lookup.then(writtenLabel);
}

function writtenLabel(result) {
    return result.settled ? storePartition().then(() => result.label) : result.label;
}

function assetCacheNames(partition) {
    return [`bw-a1-${partition}-img`, `bw-a1-${partition}-3d`];
}

function matchAsset(partition, key) {
    const [img, view3d] = assetCacheNames(partition);
    const find = cacheName => caches.match(key, { cacheName, ignoreVary: true });
    return find(img)
        .then(hit => hit || find(view3d))
        .catch(() => undefined);
}

// A no-store answer is never kept: the /a/ route sends one where the bytes must not outlive the request (a kiosk
// session asking for a kind outside the tablet's cacheable class).
function isStorableAsset(response, route) {
    return !!response
        && response.status === 200
        && response.type === 'basic'
        && (response.headers.get('etag') || '').includes(route.sha)
        && !/no-store/i.test(response.headers.get('cache-control') || '');
}

function storeAsset(clientId, copy, route, key, partition) {
    if (assetPartitions.current !== partition || assetLock.label === partition) {
        return Promise.resolve();
    }
    const type = copy.headers.get('content-type') || '';
    const [img, view3d] = assetCacheNames(partition);
    const length = Number(copy.headers.get('content-length'));
    return caches.open(type.startsWith('image/') ? img : view3d)
        .then(cache => {
            // Re-read the label after the await: a switch while the bytes were in flight discards them.
            if (assetPartitions.current !== partition) {
                return undefined;
            }
            return cache.put(key, copy).then(
                () => announce(clientId, 'asset-cached', route, length),
                () => announce(clientId, 'asset-refused', route, length));
        })
        // An open that throws is the browser refusing storage too.
        .catch(() => announce(clientId, 'asset-refused', route, length));
}

// `asset-cached` after a put, `asset-refused` when the browser refused it (quota, a full device): only a refusal the
// worker saw counts as one on the page, never a slow write.
function announce(clientId, type, route, length) {
    return self.clients.get(clientId)
        .then(client => {
            if (client) {
                client.postMessage({
                    proto: PROTO,
                    type,
                    sha: route.sha,
                    width: route.width,
                    bytes: Number.isFinite(length) && length > 0 ? length : null
                });
            }
        })
        .catch(() => undefined);
}

// The miss skips the browser's HTTP cache (`no-store`): that cache is one per browser, not per identity, so a copy the
// previous identity loaded would otherwise answer this one without a request, and be stored in its partition.
function fetchAndStoreAsset(event, route, key, partition) {
    return fetch(event.request, { cache: 'no-store' }).then(response => {
        if (isStorableAsset(response, route)) {
            event.waitUntil(storeAsset(event.clientId, response.clone(), route, key, partition));
        }
        return response;
    });
}

// The fetch handler's entry point. Never rejects on a cache problem: only a failing network fetch reaches the page.
function respondFromAssetCache(event, route) {
    return partitionFor(event.clientId).then(({ label, readOnly, fallback }) => isLockedPartition(label, readOnly || fallback).then(locked => {
        // A locked partition (service-worker.js, the 401 lock) is never served nor stored: network-only, like `none`.
        if (locked || !isCachingPartition(label) || label !== assetPartitions.current) {
            return fetch(event.request);
        }
        const key = assetKey(route);
        // Read-only (a slow lookup): a hit is served, a miss streams from the network and is not stored.
        const miss = readOnly ? () => fetch(event.request, { cache: 'no-store' }) : () => fetchAndStoreAsset(event, route, key, label);
        return matchAsset(label, key).then(cached => cached || miss());
    }));
}

// The worker's half of the 401 lock (Phase 3 PR 3.5): a `u-` partition the page locked after its session expired
// (asset-lock.js) is kept for the same user's return but never served. The page writes the locked label to
// `bw-sw-state` (ASSET_LOCK_KEY) and removes it on unlock or wipe; respondFromAssetCache and storeAsset
// (above) never serve from, nor store into, a partition of that label. Online the served label is the
// cookie's, never the locked one, so this is a second guard there; on the OFFLINE path (the last known label) it is the
// only one, so that path reads the marker fresh, while the online path uses the copy read once per worker start and
// again on every `sw-refresh-partition`. A worker that WebKit restarts with
// the network down must never lack it, one more reason against an imported file.
const ASSET_LOCK_KEY = '/__bw/locked';

const assetLock = { label: null, read: null };

// The locked label, or null. `fresh` reads the marker again instead of the copy.
function lockedPartition(fresh) {
    if (fresh || !assetLock.read) {
        assetLock.read = caches.match(ASSET_LOCK_KEY, { cacheName: ASSET_STATE_CACHE })
            .then(stored => (stored ? stored.text() : null))
            .then(label => {
                assetLock.label = typeof label === 'string' && label ? label : null;
                return assetLock.label;
            })
            .catch(() => assetLock.label);
    }
    return assetLock.read;
}

// The next request reads the marker again (a page changed the lock).
function forgetLockedPartition() {
    assetLock.read = null;
}

// True when `label` must not be served or stored: it is the locked partition.
function isLockedPartition(label, fresh) {
    return lockedPartition(fresh).then(locked => locked !== null && locked === label);
}


// Stable-path assets only. The app's own CSS/JS are referenced from BlocwerkApp.razor through
// @Assets[...], so the page requests them under a build-specific fingerprinted name that this file
// cannot know. They are picked up by the runtime cache below on the first online load instead, and
// listing their unfingerprinted names here would only cache copies nothing ever asks for.
const PRECACHE = [
    '/offline.html',
    '/manifest.webmanifest',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/fonts/bricolage-latin.woff2',
    '/fonts/bricolage-latin-ext.woff2',
    '/fonts/manrope-latin.woff2',
    '/fonts/manrope-latin-ext.woff2'
];

self.addEventListener('install', event => {
    event.waitUntil(
        addNetworkRoutes(event)
            .then(() => caches.open(CACHE))
            // addAll is atomic; tolerate a missing optional asset so install never wedges.
            .then(cache => Promise.allSettled(PRECACHE.map(url => cache.add(url))))
            .then(() => self.skipWaiting())
    );
});

// What the fetch handler never answers (isBypassed) goes past the worker entirely where the browser can route
// statically (Chromium's ServiceWorker static routing API). Returning early from the handler is not enough: the
// request is still dispatched to the worker first, and Chromium loses a keepalive request that way while the page
// unloads. Blazor's disconnect beacon on pagehide is one, so the circuit stayed and kept an editor's lease, holding
// the deploy gate for the whole circuit retention. Each group is registered on its own, since a condition one engine
// does not know rejects the whole call; a browser without the API keeps the fetch handler's bypass.
const NETWORK_ROUTES = [
    [{ condition: { urlPattern: '/_blazor/*' }, source: 'network' }],
    ['POST', 'PUT', 'PATCH', 'DELETE'].map(method => ({ condition: { requestMethod: method }, source: 'network' })),
];

function addNetworkRoutes(event) {
    if (typeof event.addRoutes !== 'function') {
        return Promise.resolve();
    }
    return Promise.allSettled(NETWORK_ROUTES.map(routes => {
        try {
            return Promise.resolve(event.addRoutes(routes));
        } catch (error) {
            return Promise.reject(error);
        }
    }));
}

// The precache again, file by file, for whatever the install missed (it tolerates failures, so a flaky connection at
// install time used to leave offline.html out until the next worker version). Run once activation is done (never inside
// it: a fetch hanging on a dead host would hold every navigation back) and on every page's sw-info; a file already cached
// costs one match, and it never keeps anything waiting longer than TOP_UP_MS.
const TOP_UP_MS = 10000;

function topUpShell() {
    const topUp = caches.open(CACHE)
        .then(cache => Promise.allSettled(PRECACHE.map(url => cache.match(url).then(hit => hit || cache.add(url)))))
        .catch(() => undefined);
    return Promise.race([topUp, new Promise(resolve => setTimeout(resolve, TOP_UP_MS))]);
}

// What a navigation gets when nothing else answers and offline.html is not cached either: never no answer at all, which
// an installed app on Android shows as its splash logo, or the browser's own error page.
const OFFLINE_FALLBACK_HTML = '<!DOCTYPE html><html lang="en"><head><meta charset="utf-8" />'
    + '<meta name="viewport" content="width=device-width, initial-scale=1" /><title>Blocwerk · offline</title></head>'
    + '<body style="font-family:system-ui,sans-serif;text-align:center;padding:48px 16px">'
    + '<h1>You\'re offline</h1><p>Blocwerk can\'t be reached right now.</p>'
    + '<button type="button" onclick="location.reload()">Try again</button></body></html>';

function offlinePage() {
    return caches.match('/offline.html')
        .catch(() => undefined)
        .then(page => page || new Response(OFFLINE_FALLBACK_HTML, { headers: { 'content-type': 'text/html; charset=utf-8' } }));
}

self.addEventListener('activate', event => {
    event.waitUntil(
        caches.keys()
            // Only this worker's own older shells, the retired asset-cache schema 'bw-a0-*', and the storage
            // probe's size-ladder scratch (up to 1.5 GB a crashed run can leave behind). Every other cache on
            // the origin (the probe's markers in 'bw-storage-probe', on-device wall data in 'bw-a1-*') is not
            // the shell's to delete. Keeping 'bw-a1-*' here, before anything writes it, is what makes rolling
            // back to this worker or any later one safe once the asset cache ships. The offline client's
            // 'blocwerk-client-*' are not this handler's either: only a completed fill deletes old versions.
            .then(keys => Promise.all(keys.filter(isDisposableCache).map(k => caches.delete(k))))
            .then(() => self.clients.claim())
            // Not awaited: activation is done without it (see topUpShell).
            .then(() => { topUpShell(); })
    );
});

function isDisposableCache(name) {
    return (name.startsWith('blocwerk-shell-') && name !== CACHE)
        || name.startsWith('bw-a0-')
        || name === 'bw-storage-probe-ladder';
}

// The messages this protocol version answers: a page asking which worker it is talking to, asking it to look the
// partition up again, or (PR 3.9) to precache the offline client or hold its hand-off for a deploy. The reply goes to
// the sender's MessagePort when it passed one, otherwise back to the sending client.
self.addEventListener('message', event => {
    const data = event.data;
    if (!data || typeof data !== 'object' || data.proto !== PROTO) {
        return;
    }
    if (data.type === 'sw-info') {
        // `partition`: the label the asset cache serves right now, null before any lookup.
        // `client`: the offline client's complete version whose shell is in its cache, else null. Read before answering,
        // so a worker that just started never reports null for a version it has.
        // `filling`: a precache of it is running. Read before the record, so a fill that ends in between is never missed.
        // Every page asks this, so it also tops up what the install missed of the shell (offline.html above all).
        const filling = !!clientState.filling;
        lifetime(event, Promise.all([presentClient().then(record => reply(event,
            { proto: PROTO, type: 'sw-info', shell: CACHE, partition: assetPartitions.current, client: record ? record.version : null, filling })), topUpShell()]));
    } else if (data.type === 'deploy-pending' || data.type === 'deploy-done') {
        // An announced deploy holds the offline client's hand-off until the new instance is seen (the offline client section).
        lifetime(event, data.type === 'deploy-pending' ? holdForDeploy() : endDeployHold());
    } else if (data.type === 'client-target') {
        // PR 3.14: where "Continue offline" goes for the page's path, the hand-off rules without the deploy hold (the user
        // asked), `target` null when the client cannot take it.
        lifetime(event, clientTarget(data.path).then(target => reply(event, { proto: PROTO, type: 'client-target', target })));
    } else if (data.type === 'client-precache') {
        const group3d = CLIENT_3D_GROUP.includes(data.group3d) ? data.group3d : 'none';
        lifetime(event, precacheClient(group3d).then(result => reply(event, { proto: PROTO, type: 'client-precached', ...result })));
    } else if (data.type === 'client-store-3d') {
        // A 3D view opened on a Server page of this device (asset-3d.js): the client's 3D code joins its cache,
        // never for a device whose page says `none` (the 3D opt-out, no wall saved for 3D) or sends no choice.
        const allowed = data.group3d === 'precache' || data.group3d === 'opened';
        lifetime(event, (allowed ? storeClient3d() : Promise.resolve(false))
            .then(complete => reply(event, { proto: PROTO, type: 'client-stored-3d', complete })));
    } else if (data.type === 'sw-refresh-partition') {
        // Answers `partition-refreshed` with the label served once the lookup is done, so the page can fill at once.
        const clientId = event.source && event.source.id;
        const done = refreshPartition(clientId)
            .then(() => reply(event, { proto: PROTO, type: 'partition-refreshed', partition: assetPartitions.current }))
            .catch(() => undefined);
        lifetime(event, done);
    }
});

function lifetime(event, promise) {
    if (typeof event.waitUntil === 'function') {
        event.waitUntil(promise);
    }
}

function reply(event, message) {
    const target = (event.ports && event.ports[0]) || event.source;
    if (target && typeof target.postMessage === 'function') {
        target.postMessage(message);
    }
}

function isBypassed(url, request) {
    if (request.method !== 'GET') {
        return true;
    }
    // Live server only: the offline queue, auth and the SignalR circuit must never be intercepted.
    return url.pathname.startsWith('/api/') || url.pathname.startsWith('/_blazor');
}

// Our own CSS/JS/icons, and the shared UI library's (/_content/Blocwerk.Shared.Ui/). The fingerprinted
// ones are immutable under a given name, and the ones that keep a stable path (icons, the manifest)
// change on every deploy, so network-first is right for both: it can never let a stale cache mask a
// fresh deploy — the exact trap that made a re-composed image still serve the old front-end — and for
// a fingerprinted URL the `immutable` response is already in the browser's HTTP cache, so the
// "network" leg costs no round trip.
function isOwnAsset(url) {
    return url.pathname.startsWith('/css/')
        || url.pathname.startsWith('/js/')
        || url.pathname.startsWith('/_content/')
        || url.pathname.startsWith('/icons/')
        || url.pathname === '/manifest.webmanifest';
}

function fetchAndCache(request) {
    return fetch(request).then(response => {
        if (response && response.ok && response.type === 'basic') {
            const copy = response.clone();
            caches.open(CACHE).then(cache => cache.put(request, copy));
        }
        return response;
    });
}

// The web fonts, from this worker's own shell cache first; only a file missing there is fetched, and then kept. Every page
// asks for them, and network-first fetched and stored each one again on every load. So a changed font never reaches a device
// that has the old one, unless its file gets a new name or CACHE does (a new shell starts empty, and activate deletes the
// old one). test/js/sw-fonts.test.mjs fails when neither happened.
function respondWithFont(request) {
    return caches.match(request, { cacheName: CACHE, ignoreVary: true })
        .catch(() => undefined)
        .then(cached => cached || fetchAndCache(request));
}

self.addEventListener('fetch', event => {
    const request = event.request;
    const url = new URL(request.url);

    // Wall assets first: they live under /api/, which the bypass below would otherwise hand to the network.
    // A Range request (splats) is never cache-backed, and the worker never stores a 206.
    const asset = url.origin === self.location.origin && request.method === 'GET' ? assetRoute(url) : null;
    if (asset) {
        if (!request.headers.has('range')) {
            event.respondWith(respondFromAssetCache(event, asset));
        }
        return;
    }

    if (url.origin !== self.location.origin || isBypassed(url, request)) {
        return; // Let the network handle it untouched.
    }

    // Navigations (server-rendered): the network, falling back to the offline client or the offline page when it
    // fails (the offline client section below); a /v/ navigation is the client's shell.
    if (request.mode === 'navigate') {
        event.respondWith(url.pathname.startsWith(CLIENT_SHELL_PATH)
            ? respondWithClientShell(request, offlinePage)
            : navigateWithHandoff(request, offlinePage));
        return;
    }

    // The offline client's files, and what its pages load: cache-first from the client caches, then the network.
    if (isClientFile(url, request)) {
        event.respondWith(respondWithClientFile(request));
        return;
    }

    // Fingerprinted framework files never change under a given name: cache-first is safe and fast.
    if (url.pathname.startsWith('/_framework/')) {
        event.respondWith(
            caches.match(request).then(cached => cached || fetchAndCache(request))
        );
        return;
    }

    if (url.pathname.startsWith('/fonts/')) {
        event.respondWith(respondWithFont(request));
        return;
    }

    // Own shell assets: network-first so a deploy takes effect immediately, cache is the offline
    // fallback only. This is also what populates the offline shell — every fingerprinted CSS/JS
    // file the page loads is cached here on the first online visit, in place of the precache list
    // that used to name them.
    if (isOwnAsset(url)) {
        event.respondWith(
            fetchAndCache(request).catch(() => caches.match(request))
        );
    }
});

// ===== The offline client (PR 3.9) =====

/*
 * The offline gym client's half of the worker (plan 2026-10-22 §1, PR 3.9). It reads the asset cache's partition
 * and state cache.
 *
 * PRECACHE (the fill is the section after this one). A Server page posts `client-precache` once its core fill is
 * done (client-precache.js: not with Save-Data unless the device is a kiosk tablet, once per client version). The worker then fetches the rendered shell `/v/` of the deploy it reaches,
 * reads the version and the declared routes from the shell's metas, and fills `blocwerk-client-{version}` with every
 * file the shell names (its scripts and stylesheets, the import map's runtime modules) and every eagerly loaded file of
 * dotnet.js's boot manifest, then the shell itself. Every one of those URLs is fingerprinted, so a URL names one set of
 * bytes and one version never mixes with another. Only then is `{version, routes}` written to `bw-sw-state`
 * (CLIENT_STATE_KEY): the completeness record, and the older versions are deleted. A fill that fails anywhere writes no
 * record; the next request resumes it (what is already in that version's cache is not fetched again).
 *
 * HAND-OFF. A Server-page navigation that fails (no response, a proxy's 502/503/504 or a CDN's 52x, or none within
 * CLIENT_HANDOFF_MS) is redirected to the client (`/v` + path + query; the landing pages / and /home to its wall list)
 * when clientHandoff allows it. Otherwise a network error or a proxy's error gets offline.html (an announced deploy keeps
 * the proxy's answer), and a server that answers within NAVIGATE_GIVE_UP_MS is never cut off: the 4 s timer only ever
 * adds the redirect; past NAVIGATE_GIVE_UP_MS a navigation with no answer at all gets offline.html.
 *
 * WHO MAY BE HANDED OVER (clientServable): a complete version whose shell is really in its cache (a record alone is not
 * enough: the browser, or a fill racing a deletion, can leave a record without its cache), no locked partition on the
 * device (the 401 lock: a locked partition is never shown), and a last known partition that is a person's (`u-…`),
 * `anon`, or a kiosk tablet's (`k-…`, PR 3.15: the client then shows only the bound wall's kiosk-class data, whoever
 * the tablet acts as, and only within 7 days of its last online fill: CLIENT_KIOSK_MAX_AGE_MS). `none` or no label has
 * nothing offline to show (a kiosk that may keep nothing is `none`). Paths that are
 * auth, kiosk, dev, admin or the client itself (CLIENT_NEVER) are never handed over, whatever a route says.
 *
 * DEPLOYS. A deploy is announced to the pages about 5 s before the restart; the page posts `deploy-pending` and the
 * worker holds every hand-off until `deploy-done` (the page saw the new instance) or CLIENT_DEPLOY_MAX_MS, so a deploy
 * keeps today's answers (offline.html, or the proxy's error). An outage nobody announced still hands over.
 *
 * THE 3D CODE (PR 3.13). The import map's modules outside /v/ (wall3d.js's graph, three.js, Spark: ~920 KiB) are a group
 * of their own. The page says which (client-precache.js, `group3d`): `precache` (a desktop with 3D kept) fills them with
 * the rest; `opened` (a phone or tablet: no background 3D there) fills them only once a 3D view was opened online on this
 * device (`client-store-3d` stores them into the complete version at once and leaves CLIENT_3D_OPENED_KEY, so later
 * versions carry them, copying the unchanged files from the version they replace); `none` (the 3D opt-out) never does.
 * The 3D code is best effort: a version completes without it when one of its files fails (client-3d.js then shows no
 * 3D offline), and the reply's `with3d` says whether it is all there. Its modules are part of the client version, so a
 * change to the 3D graph is a new version for every device (decided for 0.3.0: deploys come with tagged releases only;
 * a version of its own for the 3D code is a follow-up).
 *
 * Old versions are deleted only by a fill that completes a newer one (commitClient), never by activate: an activate
 * could otherwise delete a version another worker is still filling.
 *
 * The client's files are answered cache-first from the client caches, for a /v/ page also its /_content/, /js/ and /lib/
 * files and the imports of the fingerprinted modules it loads (the 3D view, PR 3.13): the server may be down or
 * hanging, and those files are immutable under their names.
 */
const CLIENT_CACHE_PREFIX = 'blocwerk-client-';
// A fingerprinted /js/ or /lib/ module: one the client's import map resolved (isClientFile).
const CLIENT_MODULE_REFERRER = /^\/(?:js|lib)\/[\w./-]*\.[a-z0-9]{10}\.js$/;
const CLIENT_STATE_KEY = '/__bw/client';
const CLIENT_SHELL_PATH = '/v/';
const CLIENT_HANDOFF_MS = 4000;
// A navigation from a /v/ page waits this long instead (the client saw the server answer; see navigateWithHandoff).
const CLIENT_HANDOFF_FROM_CLIENT_MS = 20000;
const CLIENT_VERSION = /^[0-9a-f]{16}$/;
const CLIENT_FILL_PARALLEL = 4;
// The 3D code's precache choices (the 3D code paragraph above), and the mark a 3D view opened online leaves.
const CLIENT_3D_GROUP = ['precache', 'opened', 'none'];
const CLIENT_3D_OPENED_KEY = '/__bw/client-3d-opened';
// An announced deploy (maintenance.js, via sw-guard.js) holds the hand-off for at most this long: the 502s of a restart
// are not an outage. Persisted with its end in bw-sw-state, so a restarted worker keeps it, and never longer than this.
const CLIENT_DEPLOY_KEY = '/__bw/deploy';
const CLIENT_DEPLOY_MAX_MS = 3 * 60 * 1000;
// Only a proxy's "the app is not there" hands over; a 500 is the app's own answer. 502–504 are Caddy's (and any reverse
// proxy's); 520–524 and 530 are a CDN's origin errors (Cloudflare), should one ever sit in front. The app itself never
// answers a navigation with any of them, so one that the client cannot take gets offline.html, not the proxy's page.
const CLIENT_HANDOFF_STATUS = [502, 503, 504, 520, 521, 522, 523, 524, 530];
// A navigation still unanswered after this long is the server not answering at all (a host that drops packets): the
// client, or offline.html, instead of the browser's own minutes-long wait (an installed app on Android shows only its
// splash logo meanwhile). Well past the first byte of any page the app renders.
const NAVIGATE_GIVE_UP_MS = 15000;
// Endpoints that are no page (health, metrics, the liveness beacon, OAuth's token endpoint, the well-known documents,
// robots.txt, the favicon and the manifest): opened in a tab, they get the network's own answer, a 5xx included, and
// offline.html only when there is no answer at all, as before the hand-off.
const NOT_A_PAGE = /^\/(?:health|metrics|alive|token|\.well-known|robots\.txt|favicon\.ico|manifest\.webmanifest)(?:\/|$)/i;
// The Server's landing pages, which redirect to a wall or the wall list: offline they open the client's wall list.
const CLIENT_LANDING = /^\/(?:home\/?)?$/i;
// The installed apps' start, which the Server redirects: offline it is answered as /walls is.
const APP_START = /^\/open\/?$/i;
// First segments never handed to the client: sign-in, sign-out and OAuth flows, account and settings, kiosk pairing,
// the dev and admin tools, and /v itself.
const CLIENT_NEVER = /^\/(?:account|signin[^/]*|signout[^/]*|signing-in|signed-out|signup|login|logout|oauth[^/]*|forgot-password|reset-password|access-denied|join|kiosk|dev|settings|administration|v)(?:\/|$)/i;
// The boot manifest's eager resources (dotnet.js, between /*json-start*/ and /*json-end*/); build/check-client-bundle.mjs
// reads the same kinds. Lazy assemblies, satellites and symbols are loaded on demand only, so they are left out.
const CLIENT_BOOT_KINDS = ['jsModuleNative', 'jsModuleRuntime', 'jsModuleWorker', 'wasmNative', 'icu', 'coreAssembly', 'assembly'];

const clientState = { record: null, read: null, filling: null, storing3d: null };

// The complete version's record `{ version, routes }`, or null. `fresh` reads the state cache again.
function completeClient(fresh) {
    if (fresh || !clientState.read) {
        clientState.read = caches.match(CLIENT_STATE_KEY, { cacheName: ASSET_STATE_CACHE })
            .then(stored => (stored ? stored.json() : null))
            .then(record => {
                const valid = record && CLIENT_VERSION.test(record.version) && Array.isArray(record.routes);
                clientState.record = valid ? { version: record.version, routes: record.routes.filter(r => typeof r === 'string') } : null;
                return clientState.record;
            })
            .catch(() => clientState.record);
    }
    return clientState.read;
}

const clientCacheName = version => CLIENT_CACHE_PREFIX + version;
const clientUrl = path => new URL(path, self.location.origin).href;
const clientFileOk = response => !!response && response.status === 200 && response.type === 'basic' && !response.redirected;

// True when a template (relative to /v/, `{name}` one segment, `{name:guid}` one GUID segment, `{*name}` the rest)
// covers the path. The `:guid` constraint is honoured as the client's router honours it, so `walls/{WallId:guid}` never
// covers /walls/create (an edit page the client has no view of).
const CLIENT_GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
function clientRouteCovers(template, pathname) {
    const want = template.split('/').filter(Boolean);
    const have = pathname.split('/').filter(Boolean);
    for (let i = 0; i < want.length; i++) {
        if (/^\{\*{1,2}[^}]+\}$/.test(want[i])) {
            return true;
        }
        const parameter = /^\{[^}]+\}$/.test(want[i]);
        if (i >= have.length || !(parameter || want[i].toLowerCase() === have[i].toLowerCase())) {
            return false;
        }
        if (parameter && /:guid\}$/i.test(want[i]) && !CLIENT_GUID.test(have[i])) {
            return false;
        }
    }
    return want.length === have.length;
}

// A kiosk tablet's copy is handed over only within this long of its last successful online fill (client-precache.js
// writes the stamp), as long as a `u-` lock is kept; past it, or with no stamp of its own label, it is treated like `none`.
const CLIENT_KIOSK_FRESH_KEY = '/__bw/kiosk-fresh';
const CLIENT_KIOSK_MAX_AGE_MS = 7 * 24 * 60 * 60 * 1000;
// A stamp this far ahead of the clock still counts (clock skew between page and worker is none, so this is small).
const CLIENT_KIOSK_SKEW_MS = 5 * 60 * 1000;

function clientServable(record, partition, locked, kioskFresh) {
    if (!record || locked !== null) {
        return false;
    }
    if (/^k-[a-z2-7]{20}$/.test(partition || '')) {
        return kioskFreshFor(kioskFresh, partition, Date.now());
    }
    return partition === 'anon' || /^u-[a-z2-7]{20}$/.test(partition || '');
}

function kioskFreshFor(stamp, partition, now) {
    return !!stamp && stamp.label === partition && Number.isFinite(stamp.at)
        && now - stamp.at <= CLIENT_KIOSK_MAX_AGE_MS && stamp.at - now <= CLIENT_KIOSK_SKEW_MS;
}

function kioskStamp() {
    return caches.match(CLIENT_KIOSK_FRESH_KEY, { cacheName: ASSET_STATE_CACHE })
        .then(stored => (stored ? stored.json() : null))
        .catch(() => null);
}

// What may serve the client right now: the complete record when the device's state allows it, else null.
// The complete record when its version's shell is in its cache, else null.
function presentClient() {
    return completeClient(false)
        .then(record => (record
            ? caches.match(clientUrl(CLIENT_SHELL_PATH), { cacheName: clientCacheName(record.version) }).then(hit => (hit ? record : null))
            : null))
        .catch(() => null);
}

// True while an announced deploy holds the hand-off. Read from the state cache each time (failures are rare): a worker
// restarted mid-deploy keeps it, and an end in the past, unreadable, or further away than the maximum (a clock that
// jumped back) ends it at once, so it can never stay on.
function deployHolding() {
    return caches.match(CLIENT_DEPLOY_KEY, { cacheName: ASSET_STATE_CACHE })
        .then(stored => (stored ? stored.text() : null))
        .then(text => {
            if (text === null) {
                return false;
            }
            const until = Number(text);
            const now = Date.now();
            if (Number.isFinite(until) && until > now && until <= now + CLIENT_DEPLOY_MAX_MS) {
                return true;
            }
            return endDeployHold().then(() => false);
        })
        .catch(() => false);
}

function holdForDeploy() {
    return caches.open(ASSET_STATE_CACHE)
        .then(cache => cache.put(CLIENT_DEPLOY_KEY, new Response(String(Date.now() + CLIENT_DEPLOY_MAX_MS))))
        .catch(() => undefined);
}

function endDeployHold() {
    return caches.open(ASSET_STATE_CACHE).then(cache => cache.delete(CLIENT_DEPLOY_KEY)).catch(() => undefined);
}

// `{ record, wall }` when the client may serve: `wall` is a kiosk tablet's own wall from its stamp (client-precache.js),
// else null. Null when the client may not serve.
function servableClient() {
    return Promise.all([presentClient(), lastKnownPartition(), lockedPartition(true), kioskStamp()])
        .then(([record, partition, locked, fresh]) => (clientServable(record, partition, locked, fresh)
            ? { record, wall: fresh && fresh.label === partition && CLIENT_GUID.test(String(fresh.wall)) ? fresh.wall : null }
            : null))
        .catch(() => null);
}

// The client URL for a Server path the client covers on this device, or null (the deploy hold aside).
function clientTarget(path) {
    let url;
    try {
        url = new URL(typeof path === 'string' && path.startsWith('/') && !path.startsWith('//') ? path : '/', self.location.origin);
    } catch (e) {
        return Promise.resolve(null);
    }
    if (CLIENT_NEVER.test(url.pathname)) {
        return Promise.resolve(null);
    }
    return servableClient().then(servable => clientPathFor(servable, url)).catch(() => null);
}

// The /v/ twin of `url` when the record's routes cover it, else null. A landing page is the kiosk tablet's own wall when
// its stamp names one the routes cover (the Server's `/` sends a tablet there), else the wall list.
function clientPathFor(servable, url) {
    if (!servable) {
        return null;
    }
    const covers = pathname => servable.record.routes.some(route => clientRouteCovers(route, pathname));
    let pathname = APP_START.test(url.pathname) ? '/walls' : url.pathname;
    if (CLIENT_LANDING.test(pathname)) {
        const wall = servable.wall ? `/walls/${servable.wall}` : null;
        pathname = wall && covers(wall) ? wall : '/walls';
    }
    return covers(pathname) ? `/v${pathname}${url.search}` : null;
}

// The client URL that takes over a failed navigation to `url`, or null.
function clientHandoff(url) {
    if (CLIENT_NEVER.test(url.pathname)) {
        return Promise.resolve(null);
    }
    return Promise.all([servableClient(), deployHolding()]).then(([servable, holding]) => (holding ? null : clientPathFor(servable, url)));
}

const clientRedirect = path => Response.redirect(new URL(path, self.location.origin).href, 302);

// A Server-page navigation: the network's answer, unless it fails and the client can take over (see HAND-OFF). A
// navigation from a /v/ page (the client's hand-back, PR 3.14) gets a 20 s timer, not 4 s: the client saw the server answer,
// so a slow page is waited for and a tap does not bounce straight back into the client; but a connection that hangs
// (no error) still ends in the client, not the browser's own minutes-long timeout.
// What the client cannot take: a network error gets offline.html; a proxy's error page (CLIENT_HANDOFF_STATUS) gets it
// too, except while an announced deploy holds (its 502s are today's answer); and a navigation that hangs gets it after
// NAVIGATE_GIVE_UP_MS, unless a deploy holds, when it keeps waiting for the new instance.
function navigateWithHandoff(request, offlinePage) {
    const url = new URL(request.url);
    if (NOT_A_PAGE.test(url.pathname)) {
        return fetch(request).catch(() => offlinePage());
    }
    let target = null;
    const handoff = () => target || (target = clientHandoff(url).catch(() => null));
    const fromClient = typeof request.referrer === 'string' && request.referrer.startsWith(self.location.origin + CLIENT_SHELL_PATH);
    const orOffline = fallback => deployHolding().then(holding => (holding ? fallback : offlinePage()));
    return new Promise(resolve => {
        const timers = [];
        const settle = answer => {
            timers.forEach(clearTimeout);
            resolve(answer);
        };
        const handoffMs = fromClient ? CLIENT_HANDOFF_FROM_CLIENT_MS : CLIENT_HANDOFF_MS;
        // The give-up never comes before the hand-off timer (a hand-back from /v/ waits its 20 s, and the give-up then
        // is its one timer), and never on a CLIENT_NEVER route: a slow sign-in or OAuth callback is waited for, its
        // one-time code is not thrown away.
        const givesUp = !CLIENT_NEVER.test(url.pathname);
        if (!givesUp || handoffMs < NAVIGATE_GIVE_UP_MS) {
            timers.push(setTimeout(() => handoff().then(path => {
                if (path) {
                    settle(clientRedirect(path));
                }
            }), handoffMs));
        }
        if (givesUp) {
            timers.push(setTimeout(() => handoff().then(path => (path ? settle(clientRedirect(path)) : deployHolding().then(holding => {
                if (!holding) {
                    offlinePage().then(settle);
                }
            }))), Math.max(NAVIGATE_GIVE_UP_MS, handoffMs)));
        }
        fetch(request).then(
            response => (CLIENT_HANDOFF_STATUS.includes(response.status)
                ? handoff().then(path => (path ? clientRedirect(path) : orOffline(response))).then(settle)
                : settle(response)),
            () => handoff().then(path => settle(path ? clientRedirect(path) : offlinePage())));
    });
}

// A /v/ navigation: the complete version's shell when the client may be served, else the network (offline.html when
// it fails). The shell's base is /v/, so this one copy opens every client route.
function respondWithClientShell(request, offlinePage) {
    return servableClient()
        .then(servable => (servable ? caches.match(clientUrl(CLIENT_SHELL_PATH), { cacheName: clientCacheName(servable.record.version) }) : undefined))
        .catch(() => undefined)
        .then(cached => cached || fetch(request).catch(() => offlinePage()));
}

// True for a request the client caches answer first: the client's own files, and the shared files a /v/ page loads,
// including the 3D view's modules (PR 3.13): a module's imports carry the importing module as their referrer, and only
// the client's import map resolves /js/ and /lib/ modules to fingerprinted URLs (the Server pages import plain paths).
function isClientFile(url, request) {
    if (url.pathname.startsWith(CLIENT_SHELL_PATH)) {
        return true;
    }
    const origin = self.location.origin;
    const referrer = typeof request.referrer === 'string' && request.referrer.startsWith(origin + '/') ? request.referrer.slice(origin.length) : '';
    const fromClient = referrer.startsWith(CLIENT_SHELL_PATH) || CLIENT_MODULE_REFERRER.test(referrer.split(/[?#]/)[0]);
    return fromClient && /^\/(?:_content|js|lib)\//.test(url.pathname);
}

function respondWithClientFile(request) {
    return caches.keys()
        .then(names => names.filter(name => name.startsWith(CLIENT_CACHE_PREFIX)))
        .then(names => names.reduce((found, cacheName) => found.then(hit => hit
            || caches.match(request.url, { cacheName, ignoreVary: true })), Promise.resolve(undefined)))
        .catch(() => undefined)
        // A failed network leg still finds a copy the shell cache keeps (/js/, /_content/), as the own-asset rule does.
        .then(hit => hit || fetch(request).catch(error => caches.match(request).then(copy => copy || Promise.reject(error))));
}

completeClient(false);

// ----- The offline client's precache -----

const clientMeta = (html, name) => {
    const match = new RegExp(`<meta name="${name}" content="([^"]*)"`).exec(html);
    return match ? match[1] : null;
};

// The shell of the deploy the worker reaches: its markup, version and routes. A redirect (a kiosk session is sent
// elsewhere) or any other answer than the shell's 200 fails the fill.
function readClientShell() {
    return fetch(CLIENT_SHELL_PATH, { credentials: 'same-origin', cache: 'no-store', redirect: 'error' }).then(response => {
        if (!clientFileOk(response)) {
            throw new Error('client shell: ' + response.status);
        }
        return response.text().then(html => {
            const version = clientMeta(html, 'bw-client-version');
            const routes = clientMeta(html, 'bw-client-routes');
            if (!CLIENT_VERSION.test(version || '') || routes === null) {
                throw new Error('client shell: no version');
            }
            // Only the type: the body is decoded text now, so the network's encoding and length no longer apply.
            const headers = { 'content-type': response.headers.get('content-type') || 'text/html; charset=utf-8' };
            return { html, version, routes: routes.split(/\s+/).filter(Boolean), headers };
        });
    });
}

// Every root-relative file the shell names: script and stylesheet URLs, and the import map's modules, those outside
// /v/ apart (`modules3d`, the 3D code: the client's own runtime is all under /v/).
function clientShellFiles(html) {
    const files = [];
    const tag = /<(?:script|link)\b[^>]*?\s(?:src|href)="(\/(?!\/)[^"]*)"/g;
    for (let match = tag.exec(html); match; match = tag.exec(html)) {
        files.push(match[1]);
    }
    const map = /<script type="importmap"[^>]*>([\s\S]*?)<\/script>/.exec(html);
    const imports = map ? (JSON.parse(map[1]).imports || {}) : {};
    const modules3d = [];
    for (const [name, url] of Object.entries(imports)) {
        if (typeof url === 'string' && /^\/(?!\/)/.test(url)) {
            (name.startsWith(CLIENT_SHELL_PATH) ? files : modules3d).push(url);
        }
    }
    return { files, modules3d, dotnet: imports['/v/_framework/dotnet.js'] || null };
}

// The eager files of dotnet.js's boot manifest, beside dotnet.js. An SDK that changes the layout fails the fill.
function clientBootFiles(dotnetUrl, source) {
    const start = source.indexOf('/*json-start*/');
    const end = source.indexOf('/*json-end*/');
    if (start < 0 || end < start) {
        throw new Error('client boot manifest: not found');
    }
    const resources = JSON.parse(source.slice(start + 14, end)).resources || {};
    const base = dotnetUrl.slice(0, dotnetUrl.lastIndexOf('/') + 1);
    return CLIENT_BOOT_KINDS
        .flatMap(kind => (Array.isArray(resources[kind]) ? resources[kind] : []))
        .map(resource => resource && resource.name)
        .filter(name => typeof name === 'string' && /^[\w.-]+$/.test(name))
        .map(name => base + name);
}

// One file into the version's cache, unless it is already there (a resumed fill), copied from `previous` (the version
// being replaced) when that holds the same fingerprinted URL, else fetched. Resolves with its response.
function storeClientFile(cache, path, previous = null) {
    const key = clientUrl(path);
    return cache.match(key).then(hit => hit || Promise.resolve(previous && previous.match(key)).then(copy => (copy
        ? cache.put(key, copy.clone()).then(() => copy)
        : fetch(key, { credentials: 'same-origin' }).then(response => {
            if (!clientFileOk(response)) {
                throw new Error('client file: ' + path);
            }
            return cache.put(key, response.clone()).then(() => response);
        }))));
}

// `reuse(path)`: the cache to copy that file from instead of fetching it (storeClientFile's `previous`), or null.
function storeClientFiles(cache, paths, reuse = () => null) {
    const queue = [...new Set(paths)];
    const next = () => (queue.length > 0 ? storeClientFile(cache, queue[0], reuse(queue.shift())).then(next) : Promise.resolve());
    return Promise.all(Array.from({ length: Math.min(CLIENT_FILL_PARALLEL, queue.length) }, next));
}

// Whether this version's fill takes the 3D code (the 3D code paragraph above).
function clientWants3d(group3d) {
    return group3d === 'precache' || (group3d === 'opened'
        && caches.match(CLIENT_3D_OPENED_KEY, { cacheName: ASSET_STATE_CACHE }).then(hit => !!hit, () => false));
}

// The 3D code into a version's cache, best effort: resolves whether all of it is there.
function storeClient3dFiles(cache, modules3d, previous = null) {
    return storeClientFiles(cache, modules3d, () => previous).then(() => true, () => false);
}

// The files first, the shell last: a version's cache holds a shell only when everything it names is there, the 3D code
// apart. That comes after, only when `with3d`, best effort, the files `previous` (the version being replaced) holds under
// the same URL copied, not fetched. Resolves whether the 3D code is all there.
function fillClientVersion(cache, shell, with3d, previous) {
    const { files, modules3d, dotnet } = clientShellFiles(shell.html);
    if (!dotnet) {
        throw new Error('client shell: no dotnet.js');
    }
    return storeClientFile(cache, dotnet)
        .then(response => response.text())
        .then(source => storeClientFiles(cache, [...files, ...clientBootFiles(dotnet, source)]))
        .then(() => cache.put(clientUrl(CLIENT_SHELL_PATH), new Response(shell.html, { status: 200, headers: shell.headers })))
        .then(() => with3d && storeClient3dFiles(cache, modules3d, previous));
}

// The complete version's cache, when its shell is there (never creates one).
function presentClientCache(record) {
    return !record ? Promise.resolve(null)
        : caches.match(clientUrl(CLIENT_SHELL_PATH), { cacheName: clientCacheName(record.version) })
            .then(hit => (hit ? caches.open(clientCacheName(record.version)) : null));
}

// The completeness record, then every other version goes.
function commitClient(shell) {
    const record = { version: shell.version, routes: shell.routes };
    return caches.open(ASSET_STATE_CACHE)
        .then(cache => cache.put(CLIENT_STATE_KEY, new Response(JSON.stringify(record), { headers: { 'content-type': 'application/json' } })))
        .then(() => {
            clientState.record = record;
            clientState.read = Promise.resolve(record);
            return caches.keys();
        })
        .then(names => Promise.all(names
            .filter(name => name.startsWith(CLIENT_CACHE_PREFIX) && name !== clientCacheName(record.version))
            .map(name => caches.delete(name))))
        .then(() => record.version);
}

// Save-Data refuses the client's precache and 3D code, except on a kiosk tablet (`k-`): without them it has nothing to
// show offline, and it is the gym's own screen, not a member's data plan.
function saveDataRefuses() {
    const connection = self.navigator && self.navigator.connection;
    if (!(connection && connection.saveData)) {
        return Promise.resolve(false);
    }
    return lastKnownPartition().then(partition => !/^k-[a-z2-7]{20}$/.test(partition || ''), () => true);
}

function fillClient(group3d) {
    return saveDataRefuses().then(refused => (refused ? Promise.reject(new Error('client precache: Save-Data')) : fillClientNow(group3d)));
}

function fillClientNow(group3d) {
    return Promise.all([readClientShell(), completeClient(true), clientWants3d(group3d)])
        .then(([shell, record, with3d]) => caches.open(clientCacheName(shell.version)).then(cache => cache.match(clientUrl(CLIENT_SHELL_PATH))
            .then(present => (record && record.version === shell.version && present
                // Complete already: a desktop that skipped the 3D code before (the opt-out was on) gets it now.
                ? Promise.resolve(with3d && storeClient3dFiles(cache, clientShellFiles(shell.html).modules3d))
                : presentClientCache(record).then(previous => fillClientVersion(cache, shell, with3d, previous))
                    .then(stored => commitClient(shell).then(() => stored)))
                .then(stored => ({ version: shell.version, with3d: stored === true })))));
}

// `client-precache`: one fill at a time; resolves `{ version, complete, with3d }` (version null when it is unknown).
function precacheClient(group3d) {
    if (!clientState.filling) {
        clientState.filling = fillClient(group3d)
            .then(done => ({ ...done, complete: true }), () => ({ version: clientState.record ? clientState.record.version : null, complete: false }))
            .then(result => {
                clientState.filling = null;
                return result;
            });
    }
    return clientState.filling;
}

// `client-store-3d`: marks that a 3D view was opened online here, then stores the 3D code into the complete version
// (after a running fill, so it lands in the version that fill completes). Resolves whether the code is all there.
function storeClient3d() {
    return saveDataRefuses().then(refused => (refused ? false : storeClient3dNow()));
}

function storeClient3dNow() {
    if (!clientState.storing3d) {
        clientState.storing3d = caches.open(ASSET_STATE_CACHE)
            .then(state => state.put(CLIENT_3D_OPENED_KEY, new Response(String(Date.now()))))
            .then(() => clientState.filling)
            .then(() => completeClient(true))
            .then(presentClientCache)
            .then(cache => cache && cache.match(clientUrl(CLIENT_SHELL_PATH))
                .then(shell => shell.text())
                .then(html => storeClient3dFiles(cache, clientShellFiles(html).modules3d)))
            .then(done => !!done, () => false)
            .then(done => {
                clientState.storing3d = null;
                return done;
            });
    }
    return clientState.storing3d;
}

// ===== Web Push and notification taps =====

// Web Push (RFC 8291 / VAPID). The server sends a small JSON payload with lowercase fields
// (title, body, url, tag, icon); anything missing falls back to a sensible default so a payload the
// server trims can still surface a usable notification. showNotification must run inside
// waitUntil — the SW may be a one-shot wake with no page attached, and the browser terminates it the
// moment this handler's returned promise settles.
self.addEventListener('push', event => {
    let payload = {};
    if (event.data) {
        try {
            payload = event.data.json() || {};
        } catch (e) {
            // Empty or non-JSON push: fall back to a generic notice rather than dropping it.
            payload = {};
        }
    }

    const title = payload.title || 'Blocwerk';
    const options = {
        body: payload.body || '',
        icon: payload.icon || '/icons/icon-192.png',
        badge: '/icons/icon-192.png',
        tag: payload.tag,
        data: { url: payload.url || '/' }
    };

    event.waitUntil(self.registration.showNotification(title, options));
});

// Tapping a notification should land the user on its deep link, reusing an already-open Blocwerk
// window rather than stacking another one. An installed PWA is usually already open somewhere on
// some other URL, so matching on an exact URL would miss it and spawn a second window; instead we
// reuse the first window we find, steer it to the deep link, and only open a fresh one when nothing
// is open at all. Same waitUntil rule as above.
self.addEventListener('notificationclick', event => {
    event.notification.close();

    const targetUrl = (event.notification.data && event.notification.data.url) || '/';
    const targetHref = new URL(targetUrl, self.location.origin).href;

    event.waitUntil(
        self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(clientList => {
            if (clientList.length > 0) {
                const client = clientList[0];
                // navigate() may be undefined (older engines); fall back to a plain focus so the tap
                // still surfaces an existing window instead of opening a duplicate.
                if (typeof client.navigate === 'function') {
                    return client.navigate(targetHref)
                        .then(navigated => (navigated || client).focus())
                        .catch(() => client.focus());
                }
                if ('focus' in client) {
                    return client.focus();
                }
            }
            if (self.clients.openWindow) {
                return self.clients.openWindow(targetUrl);
            }
            return undefined;
        })
    );
});
