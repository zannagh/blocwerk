/*
 * bwWorkerWatch — a page whose worker goes silent in the middle of its life (item 84).
 *
 * sw-guard.js asks the worker when a page starts and when it comes back after 30 s. A worker lost in between (WebKit's
 * networking process died: the page keeps its controller, and it never answers that page again) went unnoticed: the page
 * filled nothing, or downloaded files that nobody stored. Asking again cures a slow worker; only a reload cures a lost one.
 *
 * NO TIMER RUNS WITHOUT A SIGN. A page calls suspect(reason) on one: the start's question or the precache's stayed
 * unanswered (asset-cache.js, client-precache.js), a fill ended 'unsure', the storage failed (asset-retry.js), or the live
 * connection came back after a loss (here: the crash always cuts it, and so does every deploy). Then the guard asks, and
 *   - the worker answers: the page takes "do you cache?" from that answer. Where the guard itself had met silence before, or
 *     once per page for the start's and the precache's own question, it also fills at once and the precache runs once more
 *     (`bw:worker-answers`). Not otherwise: the guard waits 4 s, twice, and the page's start 1.5 s, so a worker that needs 2 s is
 *     silent for the one and there for the other, and would be asked without end. The asking ends until the next sign;
 *   - it does not: ask again after PAUSES_MS, and at once when the page is visible or the device online again. The guard
 *     reloads under its own rules, and here only while nobody uses the page (unused(), below).
 * A page with no label of its own (locked, signed out) neither asks nor reloads for this, and an answer that comes after
 * the page was locked, or started again, is dropped: silence is never read as "locked", nor an answer as "unlocked".
 *
 * NOBODY USES THE PAGE when all of this holds:
 *   - not touched, typed in or brought back into view for QUIET_MS (a `scroll` alone is no sign of a person: the photo
 *     carousel scrolls itself, and a person who scrolls touches, turns the wheel or presses a key); for KIOSK_QUIET_MS on a wall tablet, which is
 *     read from the wall, except when it rests (nobody signed in, its start page: the wall itself);
 *   - no file picked and nothing typed within KEEP_MS that may still be on its way or unsent. A picture sent through
 *     InputFile travels over the circuit, and nothing tells the page when it has arrived (edit-guard.js), hence a time.
 *     Many from one pick can take longer: the server marks the page while it takes them ([data-bw-sending],
 *     WallCapturePanel). The mark goes when the loop ends, and a page whose circuit is dead reloads anyway;
 *   - no video plays, and no sheet ([aria-modal=true]) or full-screen view is open: it would not come back without a tap;
 *   - fewer than RELOADS_LIMIT reloads in a row brought no answer, so a worker broken for good causes no endless reloading.
 */
window.bwWorkerWatch = (function (win) {
    'use strict';

    const MINUTE = 60 * 1000;
    const PAUSES_MS = [MINUTE / 2, MINUTE, 2 * MINUTE, 4 * MINUTE, 8 * MINUTE, 15 * MINUTE];
    const QUIET_MS = 2 * MINUTE;
    const KIOSK_QUIET_MS = 10 * MINUTE;
    const KEEP_MS = 30 * MINUTE;
    const RELOADS_LIMIT = 3;
    const REAL_LABEL = /^(anon|[uk]-[a-z2-7]{20})$/;
    const START_PAGE = /^\/walls\/[0-9a-f-]{36}\/?$/i;
    const USE_EVENTS = ['pointerdown', 'pointermove', 'touchstart', 'touchmove', 'wheel', 'keydown'];
    const NOT_TYPED = /^(checkbox|radio|range|button|submit|reset|hidden|color)$/;

    const state = { suspected: false, asking: false, lost: false, own: false, seen: new Set(), timer: null, round: 0, usedAt: Date.now(), keepUntil: 0, wasDown: false };

    const used = () => { state.usedAt = Date.now(); };
    const cacheState = () => (win.bwAssetCache ? win.bwAssetCache.state() : null);

    // The page's own label and start, or null for a page that has none. `stopped` alone (a clear is running) is no lock.
    function identity() {
        const s = cacheState();
        return s && REAL_LABEL.test(s.active || '') ? { label: s.active, beganAt: s.beganAt } : null;
    }

    function same(before) {
        const now = identity();
        return !!now && !!before && now.label === before.label && now.beganAt === before.beganAt && !cacheState().stopped;
    }

    function quietMs(label) {
        const data = (win.document.body && win.document.body.dataset) || {};
        if (!data.bwKiosk && !label.startsWith('k-')) {
            return QUIET_MS;
        }
        return !data.bwUser && START_PAGE.test(win.location.pathname) ? QUIET_MS : KIOSK_QUIET_MS;
    }

    function watching() {
        const doc = win.document;
        return !!(win.bwStage && win.bwStage.isOpen()) || !!doc.fullscreenElement || !!doc.querySelector('[aria-modal="true"], [data-bw-sending]')
            || [...doc.querySelectorAll('video, audio')].some(media => !media.paused && !media.ended);
    }

    function unused(before) {
        const now = Date.now();
        return same(before) && now - state.usedAt >= quietMs(before.label) && now >= state.keepUntil
            && !watching() && win.bwSwGuard.reloads() < RELOADS_LIMIT;
    }

    function end() {
        state.suspected = false;
        state.round = 0;
    }

    function answered(before) {
        end();
        const again = state.lost || state.own;
        if (!same(before)) {
            return;
        }
        state.lost = false;
        state.own = false;
        win.bwAssetCache.workerAnswers(win.bwSwGuard.answer, again);
        if (again) {
            win.dispatchEvent(new win.CustomEvent('bw:worker-answers'));
        }
    }

    function askLater() {
        const wait = PAUSES_MS[Math.min(state.round, PAUSES_MS.length - 1)];
        state.round += 1;
        state.timer = win.setTimeout(() => { state.timer = null; ask(); }, wait);
    }

    async function ask() {
        const before = identity();
        if (!before || !win.bwSwGuard) {
            end();
            return;
        }
        if (cacheState().stopped) {
            askLater();
            return;
        }
        state.asking = true;
        const result = await win.bwSwGuard.check(() => unused(before));
        state.asking = false;
        if (result === 'alive') {
            answered(before);
        } else if (result === 'lost') {
            state.lost = true;
            askLater();
        } else {
            end(); // reloading, or no controller: nothing to lose
        }
    }

    // Asks now, whatever pause was running: one timer, one question at a time.
    function askNow() {
        if (state.suspected && !state.asking) {
            win.clearTimeout(state.timer);
            state.timer = null;
            ask();
        }
    }

    // `question`: the caller asked something by itself that nobody answered. It counts once per page.
    function suspect(reason, question) {
        const sw = win.navigator.serviceWorker;
        if (!sw || !sw.controller || !identity()) {
            return;
        }
        if (question && !state.seen.has(reason)) {
            state.seen.add(reason);
            state.own = true;
        }
        state.suspected = true;
        state.reason = reason;
        askNow();
    }

    function onInput(event) {
        used();
        const el = event.target;
        const typed = el && (el.isContentEditable || (typeof el.value === 'string' && el.value !== '' && !NOT_TYPED.test(el.type || '')));
        if (typed) {
            state.keepUntil = Date.now() + KEEP_MS;
        }
    }

    function onConnection(status) {
        if (status !== 'connected') {
            state.wasDown = true;
        } else if (state.wasDown) {
            state.wasDown = false;
            suspect('connection');
        }
    }

    function boot() {
        const doc = win.document;
        USE_EVENTS.forEach(name => doc.addEventListener(name, used, { passive: true, capture: true }));
        ['input', 'change'].forEach(name => doc.addEventListener(name, onInput, { passive: true, capture: true }));
        doc.addEventListener('visibilitychange', () => {
            if (doc.visibilityState === 'visible') {
                used();
                askNow();
            }
        });
        win.addEventListener('online', askNow);
        if (win.blocwerkConnection) {
            win.blocwerkConnection.subscribe(onConnection);
        }
    }

    return { boot, suspect, state: () => state, PAUSES_MS, QUIET_MS, KIOSK_QUIET_MS, KEEP_MS, RELOADS_LIMIT };
})(window);

if (!window.__bwSwGuardManual) {
    window.bwWorkerWatch.boot();
}
