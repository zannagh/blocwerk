/*
 * bwAssetCache — the page side of the on-device wall-asset cache (design 2026-10-21 §6.6, §6.8; PR 2.7).
 *
 * The service worker (service-worker.js) stores and serves the hashed `/a/` assets on its own; this module decides
 * what the device should hold and when to let go of it:
 *   start: the page's partition decision and wipes (asset-session.js) → ledger reconcile against the caches → the
 *          viewer's walls from /api/me/cache-summary → each wall's manifest, 3 at a time (asset-manifest.js), and
 *          after a current one its docs index (asset-data.js) and the viewer's own marks (asset-mine.js) → eviction
 *          (asset-budget.js) → the background fill (asset-plan.js, asset-fill.js).
 *   on a wall page: that wall's manifest is fetched (with the page's share token), it goes first in the fill, and
 *          leaving it runs eviction again.
 *   on `asset-cached` / `asset-refused` from the worker: the ledger records the asset / the fill learns of a refusal.
 *   a fill that stopped resumes: on visibilitychange (hidden), on `online` (a network failure), on a timer (another
 *          tab held the lock, or the worker was too slow to confirm).
 *   a worker that stays silent is worker-watch.js's: it asks again, and reloads the page when the worker is gone.
 *   storage that failed is tried again, and the start with it (asset-retry.js).
 *
 * WALL DATA IS ALWAYS CACHED for the viewer's walls (no setting turns it off). 3D is cached only when the viewer opted
 * in (bwPrefs.getCache3d(), default off), and background-filled only on an unmetered desktop. A kiosk tablet (`k-`)
 * keeps its wall's 3D with no setting and background-fills it whatever the device and connection, Save-Data included:
 * it is the gym's own screen, and offline it has nothing else to show. Its images follow the device's plan as anyone's
 * (a tablet's gallery fills the 640 grid only). An old worker that
 * does not answer `sw-info` (a missing reply is normal) gets no background fill; the wipe rules still run. Every
 * failure here leaves the page streaming, never broken.
 */
window.bwAssetCache = (function (win) {
    'use strict';

    const WALL_PATH = /^\/walls\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})(?:\/|$)/i;
    const REAL_LABEL = /^(anon|[uk]-[a-z2-7]{20})$/;
    const KIOSK_LABEL = /^k-[a-z2-7]{20}$/;
    const MANIFEST_PARALLEL = 3;

    const Wipe = () => win.bwAssetWipe;
    const Budget = () => win.bwAssetBudget;
    const Plan = () => win.bwAssetPlan;
    const Fill = () => win.bwAssetFill;
    const Manifest = () => win.bwAssetManifest;
    const Store = () => win.bwAssetStore;
    const Data = () => win.bwAssetData;
    const Mine = () => win.bwAssetMine;

    const state = {
        env: null, active: null, capable: false, summary: null, budget: null, context: null,
        openWallId: null, tokens: new Map(), waiters: new Map(), seen: new Map(), runner: null, filling: null, refill: false,
        pendingTimers: new Map(), pendingRuns: new Map(), retry: null, fresh: new Set(), started: null, summaryLoaded: null
    };
    let summaryResolve = () => undefined;
    state.summaryLoaded = new Promise(resolve => { summaryResolve = resolve; });

    const now = () => Date.now();
    const suspect = (reason, silent) => win.bwWorkerWatch && win.bwWorkerWatch.suspect(reason, silent);
    const kiosk = () => KIOSK_LABEL.test(state.active || '');
    const keep3d = () => kiosk() || !!(win.bwPrefs && typeof win.bwPrefs.getCache3d === 'function' && win.bwPrefs.getCache3d() === true);
    // A kiosk keeps the device's image plan (a tablet fills the gallery's 640 grid only); only its 3D ignores them.
    const mobile = () => Plan().isMobile(win.navigator, win.matchMedia ? query => win.matchMedia(query) : null);
    const metered = () => Plan().isMetered(win.navigator);
    // A degraded ledger (storage refused, or a pending v2 upgrade) knows nothing of the device: such a page decides
    // and wipes (asset-session.js) but never reconciles, evicts or fills, so it cannot delete what it does not know of.
    // The worker keeps serving and storing the partition's caches.
    const caching = () => typeof state.active === 'string' && REAL_LABEL.test(state.active) && !(state.env && state.env.ledger.degraded);
    const snapshot = async () => ({ walls: await state.env.ledger.wallsOf(state.active), assets: await state.env.ledger.assetsOf(state.active) });

    function wallOfPage() {
        const match = WALL_PATH.exec(win.location.pathname || '');
        return match ? match[1].toLowerCase() : null;
    }

    const onWorkerMessage = event => (caching() ? Store().record(win, state, event.data, now()) : undefined);
    const dropWall = wallId => Wipe().dropWall(state.env, state.active, wallId);
    const refreshData = wallId => Data().refresh(state.env, state.active, wallId, { token: state.tokens.get(wallId) || null, dropWall });
    const refreshMine = wallId => Mine().refresh(state.env, state.active, wallId);

    async function refreshWall(wallId, opened) {
        const member = !!(state.summary && state.summary.walls.includes(wallId));
        const token = state.tokens.get(wallId) || null;
        if (state.active === 'anon' && !token) { return; }
        const result = await Manifest().refresh(state.env, state.active, wallId, { token, member, opened, dropWall });
        if (result.outcome === 'updated' || result.outcome === 'unchanged') {
            state.fresh.add(wallId);
            await Promise.all([refreshData(wallId), refreshMine(wallId)]);
        }
        win.clearTimeout(state.pendingTimers.get(wallId));
        const runs = result.pending > 0 && result.outcome !== 'dropped' ? (state.pendingRuns.get(wallId) || 0) + 1 : 0;
        state.pendingRuns.set(wallId, runs);
        if (runs > 0) {
            state.pendingTimers.set(wallId, win.setTimeout(() => {
                refreshWall(wallId, false).then(() => scheduleFill());
            }, Manifest().pendingDelayMs(runs)));
        }
        return result;
    }

    async function refreshAll(wallIds) {
        const queue = wallIds.slice();
        const worker = async () => {
            while (queue.length > 0) {
                const wallId = queue.shift();
                await refreshWall(wallId, wallId === state.openWallId);
            }
        };
        await Promise.all(Array.from({ length: Math.min(MANIFEST_PARALLEL, queue.length) }, worker));
    }

    async function evict() {
        await Data().settle(state.env, state.active);
        const { walls, assets } = await snapshot();
        // An orphan is only an orphan when every manifest it could be in was read on this page.
        const orphans = !!state.summary && walls.every(w => state.fresh.has(w.wallId));
        const keys = Budget().planEviction({ walls, assets, budget: state.budget, openWallId: state.openWallId, keep3d: keep3d(), orphans, now: now() });
        await Wipe().deleteKeys(state.env, state.active, keys);
    }

    async function freeOneWall() {
        const { walls, assets } = await snapshot();
        const keys = Budget().oneWallToFree({ walls, assets, openWallId: state.openWallId });
        await Wipe().deleteKeys(state.env, state.active, keys);
        return keys.length > 0;
    }

    async function fillOnce() {
        // A worker serving another identity's label would store nothing for this page: wait, backing off.
        const info = await Store().askWorker(win, 'sw-info', 'sw-info', Store().PATIENT_MS);
        if (!info) {
            return 'unsure'; // nobody would store what this run downloads
        }
        const served = info.partition; // an older worker answers without it
        if (served && REAL_LABEL.test(served) && served !== state.active) {
            // Have the worker look again; when its fresh label is this page's, fill now instead of after the backoff.
            const refreshed = await Store().refreshWorkerPartition(win);
            if (refreshed !== state.active) {
                return 'mismatch';
            }
        }
        const { walls, assets } = await snapshot();
        const classified = Budget().classify(walls, assets);
        const bytesIn = test => classified.filter(test).reduce((sum, item) => sum + (item.asset.bytes || 0), 0);
        const tasks = Plan().planFill({
            walls, cachedKeys: new Set(assets.map(a => a.key)), openWallId: state.openWallId, keep3d: keep3d(),
            metered: metered(), mobile: mobile(), kiosk: kiosk(), budget: state.budget,
            usedImages: bytesIn(item => item.tier === 'core' || item.tier === 'lazy'), used3d: bytesIn(item => item.tier === 'view3d'),
            width: Plan().fitWidth(win.innerWidth, win.devicePixelRatio), tokens: state.tokens
        });
        if (tasks.length === 0) {
            return 'done';
        }
        const result = await state.runner.run(tasks);
        await evict();
        return result;
    }

    // One fill at a time; a request during a run reruns once it ends (the plan is rebuilt from the ledger).
    function scheduleFill() {
        if (!state.capable || !caching() || !state.runner || state.runner.streaming || state.stopped || state.gaveUp) {
            return Promise.resolve();
        }
        if (state.filling) {
            state.refill = true;
            return state.filling;
        }
        state.filling = (async () => {
            let result = 'done';
            do {
                state.refill = false;
                try {
                    result = await fillOnce();
                } catch (e) {
                    result = 'offline';
                }
            } while (state.refill && result === 'done');
            state.filling = null;
            Fill().resumeAfter(win, result, scheduleFill, state);
            if (result === 'unsure') {
                suspect('fill');
            }
        })();
        return state.filling;
    }

    function createRunner() {
        return Fill().createRunner({
            fetch: (url, init) => win.fetch(url, init),
            verify: task => Store().verify(win, state.seen, state.waiters, state.active, task),
            partition: () => state.active, hidden: () => !!state.stopped || win.document.visibilityState === 'hidden',
            online: () => win.navigator.onLine !== false, forget: task => state.seen.delete(task.key),
            concurrency: () => Fill().concurrencyOf(win.navigator), freeOneWall, lock: fn => Fill().lock(win.navigator, fn)
        });
    }

    // A share link's token, held in memory only (never in the ledger), for that wall's manifest and fill URLs.
    function rememberToken(wallId) {
        const token = Wipe().tokenOf(win.location);
        if (wallId && token) {
            state.tokens.set(wallId, token);
        }
    }

    // A wall page opened, left, or swapped for another.
    async function onLocation() {
        if (!caching()) {
            return;
        }
        const wallId = wallOfPage();
        rememberToken(wallId);
        if (wallId === state.openWallId) {
            return;
        }
        state.openWallId = wallId;
        if (wallId) {
            await refreshWall(wallId, true);
        }
        await evict();
        await scheduleFill();
    }

    // Rule 5 on start: every wall not in the viewer's list goes, a share-opened one included (its token is not kept
    // past the page that had it, so it could not be refreshed anyway), except the wall open right now.
    async function dropStaleWalls(walls) {
        const kept = [];
        for (const wall of walls) {
            if (state.summary && !state.summary.walls.includes(wall.wallId) && wall.wallId !== state.openWallId) {
                await dropWall(wall.wallId);
            } else {
                kept.push(wall.wallId);
            }
        }
        return kept;
    }

    async function startCaching() {
        state.context = await Budget().detect(win);
        state.budget = Budget().budgetFor(state.context);
        if (Budget().shouldRequestPersist(state.context) && win.navigator.storage && win.navigator.storage.persist) {
            win.navigator.storage.persist().catch(() => undefined);
        }
        await Store().reconcile(win, state.env.ledger, state.active, now());
        state.summary = await Store().loadSummary(win);
        summaryResolve(state.summary);
        state.openWallId = wallOfPage();
        rememberToken(state.openWallId);
        const known = await dropStaleWalls(await state.env.ledger.wallsOf(state.active));
        await refreshAll([...new Set([state.openWallId, ...(state.summary ? state.summary.walls : []), ...known].filter(Boolean))]);
        await evict();
        const probed = await state.probe;
        state.capable = probed === true;
        state.nextLoad = probed === false;
        state.runner = createRunner();
        if (probed === null) {
            suspect('start', true);
        }
        // Not awaited: `ready` means "decided and reconciled", not "filled".
        scheduleFill();
    }

    // `again`: storage that failed works again (asset-retry.js), so everything a start decides is decided on it.
    async function start(again) {
        win.bwAssetSession.arriving(win); // before the first wait
        const ledger = await win.bwAssetLedger.open();
        state.env = { caches: win.caches, ledger: win.bwAssetSession.guard(ledger), origin: win.location.origin, fetch: (u, i) => win.fetch(u, i), now, partition: () => state.active,
            signedOut: response => win.bwAssetLock.refused(state, response) }; // a 401/410 of the manifest, docs or marks
        if (!again && win.navigator.serviceWorker && win.navigator.serviceWorker.addEventListener) {
            win.navigator.serviceWorker.addEventListener('message', onWorkerMessage);
        }
        state.probe = Store().probeWorker(win);
        state.active = await win.bwAssetSession.begin(win, ledger, again);
        state.identity = win.bwAssetSession.own();
        state.beganAt = now(); // after begin's own stamp: only a later page of the label is newer (asset-lock.js refused())
        if (caching() && win.caches) {
            await startCaching();
        }
    }

    function restart() {
        state.started = start(true).catch(() => undefined).then(() => {
            state.summaryLoaded = Promise.resolve(state.summary);
            win.dispatchEvent(new win.CustomEvent('bw:asset-cache-restarted')); // client-precache.js skipped the first start
        });
        return state.started;
    }

    function boot() {
        if (!state.started) {
            state.started = start().catch(() => undefined).then(() => summaryResolve(state.summary));
            Wipe().installLogout(win, () => win.bwAssetLedger.open());
            const retry = win.bwAssetRetry.create(win, state, restart);
            const recheck = () => { state.started.then(onLocation).catch(() => undefined).then(retry); };
            state.started.then(retry);
            win.addEventListener('popstate', recheck);
            if (win.Blazor && win.Blazor.addEventListener) {
                win.Blazor.addEventListener('enhancedload', recheck);
            }
            win.setInterval(recheck, 2000);
        }
        return state.started;
    }

    // The worker answers (worker-watch.js, which checked the lock). `again`: it had been lost, so what the page gave up
    // starts afresh; otherwise the count and the backoff stay. Never touches the label or the ledger. A page that began
    // without such a worker (a first visit) lost nothing: it fills from its next load, however often it is asked.
    function workerAnswers(info, again) {
        if (state.nextLoad) {
            return Promise.resolve();
        }
        const before = state.capable;
        state.capable = Store().routes(info);
        if (!again) {
            return before ? Promise.resolve() : scheduleFill();
        }
        state.gaveUp = false;
        state.unsureRuns = 0;
        win.clearTimeout(state.retry);
        state.retry = null;
        return scheduleFill();
    }

    const whenStarted = fn => (state.started || Promise.resolve()).then(() => (caching() ? fn() : undefined));

    return {
        boot,
        get ready() { return state.started; },
        state: () => state,
        workerAnswers,
        // Rule 5's hook for a pushed access.revoked; also the manifest's 404.
        dropWall: wallId => whenStarted(() => dropWall(String(wallId).toLowerCase())),
        // A `wall.manifest` / `wall.resync` for a wall: refetch it and fill what changed.
        manifestChanged: wallId => whenStarted(() => refreshWall(String(wallId).toLowerCase(), false).then(() => scheduleFill())),
        // A data document of the wall may have changed (bwAssetData.changed, debounced): its docs index, then the fill.
        dataChanged: wallId => whenStarted(() => refreshData(String(wallId).toLowerCase()).then(() => scheduleFill())),
        // A tick.mine / favorite.changed of the wall (bwAssetMine.changed, debounced): the viewer's own marks, `u-` only.
        mineChanged: wallId => whenStarted(() => refreshMine(String(wallId).toLowerCase())),
        // The 3D opt-in (2.9's settings) and the high-storage notice's way out. A kiosk keeps 3D whatever this says.
        setKeep3d: function (on) {
            if (win.bwPrefs && typeof win.bwPrefs.setCache3d === 'function') {
                win.bwPrefs.setCache3d(!!on);
            }
            return whenStarted(() => (on ? scheduleFill() : evict()));
        },
        keep3d,
        // An eviction pass now (bwAsset3d.unsave: a wall that is no longer kept offline).
        evict: () => whenStarted(() => evict()),
        // Whether this device background-fills 3D (2.8's data-volume warning on opening 3D reads it): never on a phone
        // or tablet (bwAssetPlan.isMobile), nor on a metered connection, nor without the 3D opt-in; always on a kiosk.
        fills3dInBackground: () => keep3d() && (kiosk() || (!mobile() && !metered())),
        summary: () => state.summaryLoaded,
        // The running fill, for tests and 2.9's progress: resolves when the queue is drained.
        filled: () => state.filling || Promise.resolve()
    };
})(window);

if (!window.__bwAssetCacheManual) {
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', () => window.bwAssetCache.boot(), { once: true });
    } else {
        window.bwAssetCache.boot();
    }
}
