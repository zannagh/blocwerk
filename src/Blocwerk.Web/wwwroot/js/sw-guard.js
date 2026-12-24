/*
 * bwSwGuard — the worker-loss guard (plan 2026-10-22, PR 3.9; from the WebKit offline flake, PR #207).
 *
 * When WebKit's networking process dies (on iOS under memory pressure; Linux WPE's libsoup crash in CI), the page
 * keeps `navigator.serviceWorker.controller` but the worker behind it is gone: it answers no message, the page's
 * requests bypass it, and the next offline navigation gets the browser's error page instead of the offline client.
 * A reload attaches the page to a live worker again.
 *
 * So on start, and when the page comes back after being hidden for RECHECK_HIDDEN_MS, a controlled page asks the
 * worker `sw-info`. Every worker since blocwerk-shell-v4 answers it. Only when two asks in a row go unanswered
 * (PING_MS each: a cold worker start can be slow) is the worker taken as lost, and then:
 *   - reload, when the server answers /alive (so the reload lands on a real page), no editor holds unsaved work
 *     (bwEditGuard), nobody is signed in on a wall tablet, no focused field holds typed text, and this tab has not reloaded for this within RELOAD_EVERY_MS
 *     (sessionStorage);
 *   - otherwise fall back: `data-bw-worker="lost"` on <html> and a `bw-worker-lost` event, for the page to show.
 * A page with no controller has nothing to lose and is left alone. Nothing here throws into the page.
 *
 * A worker lost in the middle of a page's life is worker-watch.js's (Server pages only): it calls check(allowed), and
 * `allowed` is asked besides the rules above before the reload. The reloads that brought no answer yet are counted in
 * sessionStorage (RELOADS_KEY), for it; any answer sets the count back.
 *
 * deploy(pending) is maintenance.js's line to the worker: an announced deploy holds the offline client's hand-off
 * (`deploy-pending`) until the page sees the new instance (`deploy-done`); the worker ends it by itself after 3 min.
 */
window.bwSwGuard = (function (win) {
    'use strict';

    const PROTO = 1;
    const PING_MS = 4000;
    const ALIVE_MS = 3000;
    const RELOAD_KEY = 'bw-sw-guard-reload';
    const RELOADS_KEY = 'bw-sw-guard-reloads';
    const RELOAD_EVERY_MS = 5 * 60 * 1000;
    const RECHECK_HIDDEN_MS = 30 * 1000;

    const state = { checking: null, hiddenAt: null, allowed: null, answer: null };

    // true: the controller answered; false: it did not; null: there is no controller to ask.
    function ping() {
        const sw = win.navigator.serviceWorker;
        const controller = sw && sw.controller;
        if (!controller || typeof win.MessageChannel !== 'function') {
            return Promise.resolve(null);
        }
        return new Promise(resolve => {
            const channel = new win.MessageChannel();
            const timer = win.setTimeout(() => resolve(false), PING_MS);
            channel.port1.onmessage = event => {
                win.clearTimeout(timer);
                const answers = !!event.data && event.data.proto === PROTO && event.data.type === 'sw-info';
                state.answer = answers ? event.data : state.answer;
                resolve(answers);
            };
            try {
                controller.postMessage({ proto: PROTO, type: 'sw-info' }, [channel.port2]);
            } catch (e) {
                win.clearTimeout(timer);
                resolve(false);
            }
        });
    }

    function serverUp() {
        const controller = typeof win.AbortController === 'function' ? new win.AbortController() : null;
        const timer = win.setTimeout(() => controller && controller.abort(), ALIVE_MS);
        return win.fetch('/alive', { cache: 'no-store', credentials: 'same-origin', signal: controller ? controller.signal : undefined })
            .then(response => response.ok, () => false)
            .finally(() => win.clearTimeout(timer));
    }

    function lastReload() {
        try {
            return Number(win.sessionStorage.getItem(RELOAD_KEY)) || 0;
        } catch (e) {
            return Date.now();
        }
    }

    // How many reloads in a row brought no answer. Without storage lastReload() allows none, so 0 is safe.
    function reloads() {
        try {
            return Number(win.sessionStorage.getItem(RELOADS_KEY)) || 0;
        } catch (e) {
            return 0;
        }
    }

    function alive() {
        try {
            if (reloads() > 0) {
                win.sessionStorage.setItem(RELOADS_KEY, '0');
            }
        } catch (e) {
            // No storage: nothing was counted.
        }
        return 'alive';
    }

    // A focused text field (input, textarea, contenteditable) with something typed in it.
    function typing() {
        const el = win.document.activeElement;
        if (!el) {
            return false;
        }
        const tag = String(el.tagName || '').toLowerCase();
        if (tag === 'textarea' || tag === 'input') {
            return typeof el.value === 'string' && el.value.length > 0;
        }
        return !!el.isContentEditable && !!(el.textContent || '').trim();
    }

    function mayReload() {
        const editing = !!(win.bwEditGuard && typeof win.bwEditGuard.isEditing === 'function' && win.bwEditGuard.isEditing());
        // A reload would start the 30 minutes of whoever is signed in on a wall tablet again. None is needed either:
        // kiosk-idle.js sends this form, and the page after it has a living worker.
        const signedIn = !!win.document.getElementById('bw-kiosk-release');
        return !editing && !signedIn && !typing() && Date.now() - lastReload() >= RELOAD_EVERY_MS && (!state.allowed || state.allowed());
    }

    async function lost() {
        // Asked again after the wait for the server: somebody may have begun to type or to upload meanwhile.
        if (mayReload() && await serverUp() && mayReload()) {
            try {
                win.sessionStorage.setItem(RELOAD_KEY, String(Date.now()));
                win.sessionStorage.setItem(RELOADS_KEY, String(reloads() + 1));
            } catch (e) {
                // lastReload() reads "just now" without storage, so this reload is the only one.
            }
            if (win.bwScrollKeeper) {
                win.bwScrollKeeper.keepForReload();
            }
            win.location.reload();
            return 'reloading';
        }
        win.document.documentElement.setAttribute('data-bw-worker', 'lost');
        win.dispatchEvent(new win.CustomEvent('bw-worker-lost'));
        return 'lost';
    }

    async function examine() {
        const first = await ping();
        if (first !== false) {
            return first === null ? 'uncontrolled' : alive();
        }
        const second = await ping();
        if (second !== false) {
            return second === null ? 'uncontrolled' : alive();
        }
        return lost();
    }

    // One check at a time; resolves 'alive', 'uncontrolled', 'reloading' or 'lost'. `allowed`: see the header. The guard's
    // own check has none, and takes it off a check that is running: its reload needs no unused page.
    function check(allowed) {
        if (!state.checking || !allowed) {
            state.allowed = allowed || null;
        }
        if (!state.checking) {
            state.checking = examine().catch(() => 'lost').then(result => {
                state.checking = null;
                return result;
            });
        }
        return state.checking;
    }

    function onVisibility() {
        if (win.document.visibilityState === 'hidden') {
            state.hiddenAt = Date.now();
        } else if (state.hiddenAt !== null && Date.now() - state.hiddenAt >= RECHECK_HIDDEN_MS) {
            state.hiddenAt = null;
            check();
        }
    }

    function boot() {
        if (!win.navigator.serviceWorker) {
            return Promise.resolve('uncontrolled');
        }
        win.document.addEventListener('visibilitychange', onVisibility);
        state.first = check();
        return state.first;
    }

    // Posts `deploy-pending` (true) or `deploy-done` (false) to the controlling worker; no reply. An older worker
    // ignores both, and a page with no controller has no hand-off to hold.
    function deploy(pending) {
        const sw = win.navigator.serviceWorker;
        const controller = sw && sw.controller;
        if (!controller) {
            return false;
        }
        try {
            controller.postMessage({ proto: PROTO, type: pending ? 'deploy-pending' : 'deploy-done' });
            return true;
        } catch (e) {
            return false;
        }
    }

    // `answer`: the worker's last `sw-info`, or null.
    return { boot, check, deploy, reloads, get first() { return state.first; }, get answer() { return state.answer; } };
})(window);

if (!window.__bwSwGuardManual) {
    window.bwSwGuard.boot();
}
