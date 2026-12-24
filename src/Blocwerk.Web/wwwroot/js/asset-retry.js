/*
 * bwAssetRetry — a page whose storage failed tries again (asset-cache.js).
 *
 * A browser can refuse or lose IndexedDB for a moment; the page's ledger then runs on memory and keeps nothing offline
 * (asset-ledger.js, "Storage refused"). This opens it again after DELAYS_MS, and whenever the app comes back into view,
 * and then has the page run its whole start once more: the wipes of a start must reach the real storage before anything
 * is filled. A page gets one round of timers, so a device that is simply full is not asked for ever.
 *
 * NOT when the v2 upgrade waits for another tab (that tab decides), not on a page that was stopped, and only while the
 * identity mirror still names what this page's own start recorded, the lock included: after a sign-in, a sign-out or an
 * expired session in another tab, the start of this older page would undo it.
 */
window.bwAssetRetry = (function () {
    'use strict';

    const DELAYS_MS = [3000, 15000, 60000];

    /** `state`: asset-cache.js's; `restart()`: runs the start again. Returns `watch`, which arms the next try if one is due. */
    function create(win, state, restart) {
        let tries = 0;
        let timer = null;
        let running = false;

        const broken = () => !!state.env && state.env.ledger.degraded && !state.stopped && !win.bwAssetLedger.upgradePending();
        const lockedLabel = identity => (identity.locked ? identity.locked.label : null);
        const same = () => {
            const saved = win.bwAssetSession.mirror(win);
            const own = state.identity;
            return !!saved && !!own && saved.activePartition === own.activePartition && saved.userTag === own.userTag
                && lockedLabel(saved) === lockedLabel(own);
        };

        async function attempt() {
            if (running || !broken() || !same()) {
                return;
            }
            running = true;
            try {
                if (await win.bwAssetLedger.reopen() && !state.stopped && same()) {
                    await restart();
                }
            } catch (e) {
                /* the next try, or the next page */
            } finally {
                running = false;
            }
            watch();
        }

        function watch() {
            if (timer === null && !running && tries < DELAYS_MS.length && broken()) {
                if (tries === 0 && win.bwWorkerWatch) {
                    win.bwWorkerWatch.suspect('storage'); // WebKit loses both with its networking process
                }
                timer = win.setTimeout(() => {
                    timer = null;
                    tries++;
                    attempt();
                }, DELAYS_MS[tries]);
            }
        }

        win.document.addEventListener('visibilitychange', () => {
            if (win.document.visibilityState === 'visible') {
                attempt();
            }
        });
        return watch;
    }

    return { DELAYS_MS, create };
})();
