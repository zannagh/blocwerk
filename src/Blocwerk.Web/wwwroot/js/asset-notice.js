/*
 * bwAssetNotice — the storage notice of the wall-asset cache, driven by StorageNotice.razor (design 2026-10-21 §6.8,
 * decisions of 2026-10-21).
 *
 *   high-storage: the viewer belongs to HIGH_STORAGE_WALLS or more walls with 3D data (/api/me/cache-summary's
 *                 `wallsWith3d`) and still keeps 3D. It offers to turn the 3D opt-in off.
 * Signed-in viewers only (a `u-` partition): never on a kiosk or for an anonymous viewer. A dismissal is remembered
 * per user, keyed by the partition label (an HMAC of the user id, so no id is stored), in localStorage.
 */
window.bwAssetNotice = (function () {
    'use strict';

    const HIGH_STORAGE_WALLS = 3;
    const DISMISS_KEY = 'blocwerk-cache-notice';
    /** A notice of earlier versions; what remembered its dismissal is cleared. */
    const GONE = 'install-ios';

    function storageKey(kind, partition) {
        return `${DISMISS_KEY}:${kind}:${partition}`;
    }

    function isDismissed(kind, partition) {
        try {
            return window.localStorage.getItem(storageKey(kind, partition)) === '1';
        } catch (e) {
            return false;
        }
    }

    function forget(kind, partition) {
        try {
            window.localStorage.removeItem(storageKey(kind, partition));
        } catch (e) {
            /* storage blocked: nothing was remembered */
        }
    }

    /** The notice to show, or null. facts: { partition, summary, keep3d, dismissed(kind) }. */
    function decide(facts) {
        if (typeof facts.partition !== 'string' || !facts.partition.startsWith('u-')) {
            return null;
        }
        const with3d = facts.summary ? facts.summary.wallsWith3d : 0;
        if (with3d >= HIGH_STORAGE_WALLS && facts.keep3d && !facts.dismissed('high-storage')) {
            return { kind: 'high-storage', wallsWith3d: with3d };
        }
        return null;
    }

    async function current() {
        try {
            const cache = window.bwAssetCache;
            if (!cache || !cache.ready) {
                return null;
            }
            const summary = await cache.summary();
            const s = cache.state();
            forget(GONE, s.active);
            return decide({
                partition: s.active, summary, keep3d: cache.keep3d(), dismissed: kind => isDismissed(kind, s.active)
            });
        } catch (e) {
            return null;
        }
    }

    function dismiss(kind) {
        try {
            const partition = window.bwAssetCache.state().active;
            window.localStorage.setItem(storageKey(kind, partition), '1');
        } catch (e) {
            /* storage blocked: the notice still hides for this page */
        }
    }

    function skip3d() {
        dismiss('high-storage');
        return window.bwAssetCache ? window.bwAssetCache.setKeep3d(false) : Promise.resolve();
    }

    return { HIGH_STORAGE_WALLS, decide, current, dismiss, skip3d };
})();
