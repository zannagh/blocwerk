/*
 * bwAssetWipe — the wipe rules of the wall-asset cache (design 2026-10-21 §6.6, rules 1–6).
 *
 * Partitions are labels, not a boundary: a cache hit never reaches the server, so privacy on the device rests on
 * wiping. A wipe deletes every `bw-a1-*` cache and every ledger row outside the partition it keeps. It never touches
 * `blocwerk-offline` (unsent ticks), `bw-sw-state` (the worker's last label) or the shell cache.
 *
 *   1. A server-rendered page whose `bw-partition` meta is missing, `none`, or differs from the ledger's
 *      `activePartition` wipes, and its label becomes active. `offline` (offline.html only) decides nothing.
 *      `unknown` (the server could not resolve it) caches nothing on that page and wipes only if the acting user
 *      changed. A changed acting user (`data-bw-user`, which also covers a kiosk member's release) or a change of
 *      the label's class (u- / k- / anon / none) fires `bw:identity-changed` and clears the deploy drafts
 *      (`bwDeployDrafts.clearAll`, when loaded). A new label of the same class and user (a partition-key rotation)
 *      wipes but announces nothing.
 *   2. Logout (the /account/logout form) wipes everything first, then goes on, and fires the identity change. The
 *      signed-out page (Clear-Site-Data: "cache") calls signedOut() itself, so a sign-out the interceptor missed wipes
 *      too. A kiosk release does NOT wipe: the tablet's `k-` partition is shared by every identity on it.
 *   3. A server-forced sign-out is caught by rule 1 on the next page.
 *   4. A manifest 403/404 drops that wall: its assets that no other wall lists go (dropWall).
 *   5. Revoked access does the same: dropWall is the hook, and a wall that left the viewer's /api/me/cache-summary
 *      list is dropped on the next start.
 *   6. `anon` hygiene: a page in the `anon` partition without a share token in its URL wipes `anon` too; it
 *      announces only when the device was not anonymous before.
 * KEEP SETS (PR 3.5). A wipe spares the active label plus a `u-` partition locked after its session expired: it survives
 * `anon` wipes for up to 7 days and goes with the lock (dropPartition). The client's own-rows cursor goes with its label.
 * NOTED FIRST. dropPartition and a sign-out write their labels into the mirror's `cleared` (asset-mirror.js) before they
 * wait for anything, and take them off once a ledger with storage has deleted them. Without storage (a degraded ledger),
 * or when the page is closed half way through, they stay, and the next start with storage deletes them.
 */
window.bwAssetWipe = (function () {
    'use strict';

    const PREFIX = 'bw-a1-';
    const CACHE_NAME = /^bw-a1-(.+)-(img|3d)$/;
    const LOGOUT_PATH = '/account/logout';
    const LOGOUT_WAIT_MS = 1500;
    const REAL_LABEL = /^(anon|[uk]-[a-z2-7]{20})$/;

    /** The share token in a page URL: `/…/shared/{token}[/…]` or `?token=`. */
    function tokenOf(location) {
        const match = /\/shared\/([^/?#]+)/.exec(location.pathname || '');
        if (match) {
            return decodeURIComponent(match[1]);
        }
        try {
            return new URLSearchParams(location.search || '').get('token');
        } catch (e) {
            return null;
        }
    }

    /**
     * What a page load means. `previous`: the ledger's activePartition (null on a first run). `label`: the page's
     * meta content, null when the meta is missing. `userChanged`: the acting user differs from the last page's.
     * Returns { wipe, keep, active, page, identityChanged }: `keep` the labels a wipe spares (an array; [] spares none;
     * the session adds a locked label), `active` what the ledger records, `page` the label this page caches under (only
     * a real label caches).
     *   offline  offline.html: decides nothing.
     *   unknown  the server could not resolve the partition: trust nothing, cache nothing on this page, keep the
     *            ledger's label; but a changed acting user still wipes everything.
     */
    function decide(previous, label, hasToken, userChanged) {
        if (label === 'offline') {
            return { wipe: false, keep: listOf(previous), active: previous, page: 'offline', identityChanged: false };
        }
        if (label === 'unknown') {
            return userChanged
                ? { wipe: true, keep: [], active: 'none', page: 'unknown', identityChanged: true }
                : { wipe: false, keep: listOf(previous), active: previous, page: 'unknown', identityChanged: false };
        }
        const real = typeof label === 'string' && REAL_LABEL.test(label);
        const active = real ? label : 'none';
        const changed = active !== previous;
        // A label is not an identity: a server restarting on a run-only partition key (Development, or after an I/O
        // fault) gives the same user a new label. That wipes the cache, but announces nothing, so the drafts a deploy
        // kept for this very reload survive. Only a changed acting user or a change of class (u- / k- / anon / none)
        // is an identity change; anon→anon (rule 6 on every tokenless load) is not.
        const known = previous !== null && previous !== undefined;
        const identityChanged = !!userChanged || (known && classOf(active) !== classOf(previous));
        if (!real || (active === 'anon' && !hasToken)) {
            return { wipe: true, keep: [], active, page: active, identityChanged };
        }
        return { wipe: changed, keep: [active], active, page: active, identityChanged };
    }

    const listOf = label => (typeof label === 'string' ? [label] : []);

    // A keep argument as a Set of labels: an array, one label, or null (none).
    const keepSetOf = keep => new Set((Array.isArray(keep) ? keep : [keep]).filter(label => typeof label === 'string'));

    function classOf(label) {
        const value = String(label);
        return value.startsWith('u-') ? 'u' : value.startsWith('k-') ? 'k' : value;
    }

    function cacheUrl(origin, key) {
        return `${origin}/__bw/${key}`;
    }

    /** Deletes every bw-a1-* cache outside the keep set (labels: an array, one label, or null for none), then the ledger rows outside it. */
    async function wipe(env, keep) {
        const kept = keepSetOf(keep);
        try {
            const names = await env.caches.keys();
            for (const name of names) {
                const match = CACHE_NAME.exec(name);
                if (name.startsWith(PREFIX) && (!match || !kept.has(match[1]))) {
                    await env.caches.delete(name);
                }
            }
        } catch (e) {
            /* storage unavailable: nothing to wipe there */
        }
        await env.ledger.deleteAllExcept([...kept]);
        window.bwAssetSession && window.bwAssetSession.forgetMeCursor && window.bwAssetSession.forgetMeCursor(window, p => kept.has(p));
    }

    /** Deletes one partition: its two caches, then its wall, asset and mine rows (a dropped lock, Clear offline data). */
    async function dropPartition(env, partition) {
        const Mirror = window.bwAssetMirror;
        if (Mirror) {
            Mirror.owe(window, [partition]);
        }
        for (const suffix of ['img', '3d']) {
            try {
                await env.caches.delete(`${PREFIX}${partition}-${suffix}`);
            } catch (e) {
                /* storage unavailable: the reconcile on the next start catches up */
            }
        }
        for (const wall of await env.ledger.wallsOf(partition)) {
            await env.ledger.deleteWall(partition, wall.wallId);
        }
        for (const asset of await env.ledger.assetsOf(partition)) {
            await env.ledger.deleteAsset(partition, asset.key);
        }
        for (const mine of await env.ledger.mineOf(partition)) {
            await env.ledger.deleteMine(partition, mine.wallId);
        }
        window.bwAssetSession && window.bwAssetSession.forgetMeCursor && window.bwAssetSession.forgetMeCursor(window, p => p !== partition);
        // Asked after the deletes: the storage can fail in the middle of them.
        if (Mirror && !env.ledger.degraded) {
            Mirror.settle(window, [partition]);
        }
    }

    /** Deletes `keys` (`{sha}[/{width}]`) from a partition's caches and its ledger. */
    async function deleteKeys(env, partition, keys) {
        if (keys.length === 0) {
            return;
        }
        for (const suffix of ['img', '3d']) {
            try {
                if (!(await env.caches.has(`${PREFIX}${partition}-${suffix}`))) {
                    continue;
                }
                const cache = await env.caches.open(`${PREFIX}${partition}-${suffix}`);
                for (const key of keys) {
                    await cache.delete(cacheUrl(env.origin, key));
                }
            } catch (e) {
                /* a refused open: the reconcile on the next start catches up */
            }
        }
        for (const key of keys) {
            await env.ledger.deleteAsset(partition, key);
        }
    }

    /**
     * Rules 4 and 5: the wall's row and its `mine` row go, and its assets that no other wall of the partition lists
     * (bwAssetLedger.listed: manifest entries, view3d and data documents).
     */
    async function dropWall(env, partition, wallId) {
        const walls = await env.ledger.wallsOf(partition);
        const dropped = walls.find(w => w.wallId === wallId);
        await env.ledger.deleteWall(partition, wallId);
        await env.ledger.deleteMine(partition, wallId);
        if (!dropped) {
            return;
        }
        const others = new Set();
        const listed = w => window.bwAssetLedger.listed(w);
        walls.filter(w => w.wallId !== wallId).forEach(w => listed(w).forEach(e => others.add(e.sha)));
        const mine = new Set(listed(dropped).map(e => e.sha).filter(sha => sha && !others.has(sha)));
        const assets = await env.ledger.assetsOf(partition);
        await deleteKeys(env, partition, assets.filter(a => mine.has(a.sha)).map(a => a.key));
    }

    /**
     * A short tag of the page's acting user (`data-bw-user` on <body>, empty when anonymous): a 32-bit FNV-1a hash, enough
     * to see a change without keeping the id in the ledger.
     */
    function userTagOf(doc) {
        const id = (doc.body && doc.body.getAttribute('data-bw-user')) || '';
        let h = 0x811c9dc5;
        for (let i = 0; i < id.length; i++) {
            h = Math.imul(h ^ id.charCodeAt(i), 0x01000193) >>> 0;
        }
        return id ? h.toString(36) : '';
    }

    // `bw:identity-changed` is what deploy-drafts.js listens for; clearAll() is also called directly (idempotent) so the
    // kept copies go even if that listener is missing. Both are feature-detected.
    function announceIdentityChange(win) {
        try {
            win.dispatchEvent(new win.CustomEvent('bw:identity-changed'));
        } catch (e) {
            /* no listeners can break the page */
        }
        try {
            if (win.bwDeployDrafts && typeof win.bwDeployDrafts.clearAll === 'function') {
                win.bwDeployDrafts.clearAll();
            }
        } catch (e) {
            /* the drafts module's own failure is not ours */
        }
    }

    function pathOf(win, href) {
        try {
            return new win.URL(href, win.location.href).pathname;
        } catch (e) {
            return '';
        }
    }

    // A sign-out is noted before the ledger is even opened: that can take longer than the page stays.
    function noteSignOut(win) {
        if (win.bwAssetMirror) {
            win.bwAssetMirror.signOut(win, null);
        }
    }

    // Logout (`leaving`) and the signed-out page: everything goes, a locked partition and its lock included.
    async function wipeAll(win, ledger, leaving) {
        const Mirror = win.bwAssetMirror;
        const owed = Mirror ? Mirror.signOut(win, await ledger.getMeta()) : [];
        await ledger.setMeta({ activePartition: null, locked: null });
        await wipe({ caches: win.caches, ledger, origin: win.location.origin }, null);
        if (Mirror && !ledger.degraded) {
            Mirror.settle(win, owed);
        }
        if (win.bwAssetLock && typeof win.bwAssetLock.forget === 'function') {
            await win.bwAssetLock.forget(ledger, leaving);
        }
    }

    /**
     * The signed-out page (SignedOutMarkup.cs, PR 2.5) calls this, so an account sign-out wipes even when no
     * interceptor below ran (a forced load of /account/logout, a link outside the app's pages, a kiosk unregister). It
     * fires nothing: that page dispatches `bw:identity-changed` itself. A second wipe after the interceptor's finds
     * nothing to delete.
     */
    function signedOut(win) {
        noteSignOut(win);
        if (win.bwAssetMirror) {
            win.bwAssetMirror.askWorker(win); // the cookie is gone by now, and the ledger may never open
        }
        return win.bwAssetLedger.open().then(ledger => wipeAll(win, ledger)).catch(() => undefined);
    }

    // A kiosk tablet: the body's data-bw-kiosk (set for every identity on it), or a `k-` label. The attribute matters
    // when the meta is `unknown` (a resolver fault) on a tablet.
    function isKioskPage(doc) {
        const body = doc.body;
        if (body && body.dataset && body.dataset.bwKiosk) {
            return true;
        }
        const meta = doc.querySelector('meta[name="bw-partition"]');
        return !!meta && String(meta.getAttribute('content')).startsWith('k-');
    }

    const isPlainClick = event => (event.button === undefined || event.button === 0)
        && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey;

    /**
     * Rule 2: signing out (the /account/logout form, or a plain click on a link to it) wipes first, then leaves. The
     * timer is armed before anything is awaited, so a ledger that never opens cannot hold it; a modified click is left to
     * the browser. A kiosk (data-bw-kiosk, or a `k-` meta) keeps its cache: sign-out there only ends a member's session.
     */
    function installLogout(win, getLedger) {
        const hold = (event, leave) => {
            if (!isKioskPage(win.document)) {
                event.preventDefault();
                wipeThenLeave(win, getLedger, leave);
            }
        };
        win.document.addEventListener('click', event => {
            const link = event.target && event.target.closest ? event.target.closest('a[href]') : null;
            if (link && !event.defaultPrevented && isPlainClick(event) && pathOf(win, link.getAttribute('href')) === LOGOUT_PATH) {
                hold(event, () => win.location.assign(link.href));
            }
        }, true);
        win.document.addEventListener('submit', event => {
            const form = event.target;
            if (form && form.getAttribute && !event.defaultPrevented && pathOf(win, form.getAttribute('action')) === LOGOUT_PATH) {
                hold(event, () => form.submit()); // form.submit() fires no submit event, so this never sees its own resubmit
            }
        }, true);
    }

    // Announces the identity change, wipes every partition, then leaves once: when the wipe is done or after
    // LOGOUT_WAIT_MS, whichever comes first.
    function wipeThenLeave(win, getLedger, leave) {
        let gone = false;
        const go = () => {
            if (!gone) {
                gone = true;
                leave();
            }
        };
        win.setTimeout(go, LOGOUT_WAIT_MS);
        noteSignOut(win);
        if (win.bwAssetMirror) {
            win.bwAssetMirror.forgetWorkerLabel(win);
        }
        announceIdentityChange(win);
        Promise.resolve().then(getLedger).then(ledger => wipeAll(win, ledger, true)).catch(() => undefined).then(go);
    }

    return { tokenOf, decide, wipe, dropPartition, deleteKeys, dropWall, userTagOf, announceIdentityChange, installLogout, cacheUrl, signedOut: () => signedOut(window) };
})();
