/*
 * ============================================================================
 * DOM ATTRIBUTE CONTRACT for circuit-independent actions.
 * ============================================================================
 *
 * WHY THIS EXISTS. A Blazor `@onclick` is dispatched over SignalR. When the circuit is down the
 * click reaches nobody and the UI just sits there. This file installs a single delegated
 * listener on `document` — plain DOM, no circuit — so the four replayable actions keep working.
 *
 * ----------------------------------------------------------------------------
 * HOW TO WIRE A BUTTON (this is the part the Razor component author needs)
 * ----------------------------------------------------------------------------
 *
 * Render a normal <button> with these attributes and NO `@onclick`. This handler becomes the
 * single writer for that action, which is what guarantees a click is never applied twice (once
 * by Blazor, once by the queue). After the queue drains, the component is asked to reload from
 * server truth — see "REFRESHING AFTER A FLUSH" below.
 *
 *   REQUIRED on every action element
 *     data-bw-action="attempt" | "rating" | "favorite" | "project" | "comment"
 *     data-bw-boulder="<boulder guid>"
 *
 *   PER ACTION
 *     attempt   data-bw-type="Attempt" | "Send" | "Flash"
 *               data-bw-laps="<css selector of the list with the finished laps>"  (circuits only)
 *               data-bw-past-session="<guid>"  (a past session open for logging takes the tick)
 *     rating    data-bw-stars="1".."5"
 *     favorite  data-bw-favorite="true" | "false"
 *     project   data-bw-project="true" | "false"
 *                 The DESIRED state AFTER the click, not a toggle. Render the inverse of the
 *                 current state. Absolute values are what make a replay idempotent; a queued
 *                 toggle replayed twice flips back to where it started.
 *     comment   data-bw-text="<css selector of the textarea/input holding the text>"
 *                 The handler reads .value, enqueues it and clears the field.
 *
 *   OPTIONAL optimistic-UI hints (all are CSS selectors resolved against document)
 *     data-bw-on="<selector>"     elements that gain class `bw-opt-on`  (e.g. the filled heart)
 *     data-bw-off="<selector>"    elements that lose class `bw-opt-on`  (e.g. sibling stars)
 *     data-bw-count="<selector>"  element whose numeric text content is incremented by 1
 *     data-bw-pip="none"          suppress the little "queued" dot drawn on the button
 *
 *   OPTIONAL behaviour
 *     data-bw-mode="offline-only" only handle the click while the circuit is down; when the
 *                                 circuit is up the element's own `@onclick` runs instead.
 *                                 Use ONLY if you keep a Blazor handler on the element.
 *
 * Example (favourite button, currently not favourited):
 *   <button data-bw-action="favorite"
 *           data-bw-boulder="@Boulder.Id"
 *           data-bw-favorite="true"
 *           data-bw-on=".fav-icon-filled"
 *           class="icon-btn">…</button>
 *
 * ----------------------------------------------------------------------------
 * OPTIMISTIC STATE vs. SERVER RENDER — how they are kept from fighting
 * ----------------------------------------------------------------------------
 *
 * Two rules make this deterministic:
 *
 *  1. Every optimistic class this file adds is named `bw-opt-*` and is written onto elements
 *     that Blazor renders. When the circuit is alive and Blazor re-renders the component, it
 *     rewrites the `class` attribute from server truth and the optimistic class disappears on
 *     its own. Server truth always wins, with no reconciliation code.
 *
 *  2. The "queued" pip is a `<span class="bw-queued-pip">` this file creates. It is NOT in
 *     Blazor's render tree, so a re-render leaves it alone; it is removed here once the queue
 *     confirms the action reached the server. That is the one piece of state that must outlive
 *     a re-render, because it says "not yet saved".
 *
 * So: style anything reflecting *server* state normally, and let `bw-opt-on` be a purely visual
 * pre-echo of it.
 *
 * ----------------------------------------------------------------------------
 * REFRESHING AFTER A FLUSH
 * ----------------------------------------------------------------------------
 *
 * From a component's OnAfterRenderAsync(firstRender):
 *     _ref = DotNetObjectReference.Create(this);
 *     await JS.InvokeVoidAsync("blocwerkOfflineActions.registerRefresh", _ref);
 * and expose:
 *     [JSInvokable] public async Task OnOfflineQueueFlushed() { await LoadAsync(); StateHasChanged(); }
 * Dispose the reference in DisposeAsync. The method is invoked after any flush that actually
 * sent something, after a circuit reconnect, and at
 * registration if a flush sent something while the component was already reading (the second argument). Plain JS listeners can instead subscribe to the
 * `bw:offline-flushed` CustomEvent on `document`.
 */
(function () {
    const queue = window.blocwerkOfflineQueue;
    const refreshTargets = [];

    // When something last reached the server. A page reads before it registers, so it can have read the state before that.
    let flushedAt = -Infinity;

    // On top of the age a page gives: its call takes a moment to get here.
    const REGISTER_SLACK_MS = 2000;

    // Guards an accidental double-tap: two clicks on the same button within this window are one
    // action. Ratings and favourites are absolute so a repeat is harmless, but a second attempt
    // is a genuinely different row and must not be created by a fat finger.
    const DOUBLE_TAP_MS = 1200;
    const lastClick = new Map();

    function selectAll(selector) {
        if (!selector) {
            return [];
        }
        try {
            return Array.prototype.slice.call(document.querySelectorAll(selector));
        } catch (err) {
            console.warn('[blocwerk-offline] bad selector', selector, err);
            return [];
        }
    }

    function addPip(element, clientRequestId) {
        if (element.getAttribute('data-bw-pip') === 'none') {
            return;
        }
        const pip = document.createElement('span');
        pip.className = 'bw-queued-pip';
        pip.setAttribute('data-bw-req', clientRequestId);
        pip.setAttribute('aria-hidden', 'true');
        pip.title = 'Saved on this device, waiting to sync';
        element.appendChild(pip);
    }

    function clearPips() {
        selectAll('.bw-queued-pip').forEach(pip => pip.remove());
    }

    function applyOptimistic(element) {
        selectAll(element.getAttribute('data-bw-on')).forEach(n => n.classList.add('bw-opt-on'));
        selectAll(element.getAttribute('data-bw-off')).forEach(n => n.classList.remove('bw-opt-on'));

        selectAll(element.getAttribute('data-bw-count')).forEach(n => {
            const current = parseInt((n.textContent || '').replace(/[^0-9-]/g, ''), 10);
            if (!isNaN(current)) {
                n.textContent = String(current + 1);
            }
        });
    }

    // The laps shown in the list a circuit's Send and Flash name, or 0 without one.
    function pickedLaps(element) {
        const list = selectAll(element.getAttribute('data-bw-laps'))[0];
        return list ? parseInt(list.value, 10) || 0 : 0;
    }

    function buildPayload(element) {
        const kind = element.getAttribute('data-bw-action');
        const boulderId = element.getAttribute('data-bw-boulder');

        if (!boulderId) {
            console.warn('[blocwerk-offline] data-bw-boulder missing on', element);
            return null;
        }

        if (kind === 'attempt') {
            // Capture the real moment of the tap. When the circuit/network is down this entry may
            // not reach the server for minutes or hours, and the server-side 60s debounce anchors
            // on this timestamp — without it, a whole offline batch would replay stamped at
            // reconnect time, collapse inside one 60s window, and silently lose genuinely distinct
            // attempts.
            const attempt = {
                boulderId: boulderId,
                type: element.getAttribute('data-bw-type') || 'Attempt',
                timestamp: new Date().toISOString()
            };
            const laps = pickedLaps(element);
            if (laps) {
                attempt.laps = laps;
            }
            // A past session open for logging at this boulder's place takes the tick, on its own day.
            const pastSessionId = element.getAttribute('data-bw-past-session');
            if (pastSessionId) {
                attempt.pastSessionId = pastSessionId;
            }
            return attempt;
        }
        if (kind === 'rating') {
            return { boulderId: boulderId, stars: parseInt(element.getAttribute('data-bw-stars'), 10) };
        }
        if (kind === 'favorite') {
            return { boulderId: boulderId, favorite: element.getAttribute('data-bw-favorite') === 'true' };
        }
        if (kind === 'project') {
            return { boulderId: boulderId, project: element.getAttribute('data-bw-project') === 'true' };
        }
        if (kind === 'comment') {
            const source = document.querySelector(element.getAttribute('data-bw-text') || '');
            const text = source && source.value ? source.value.trim() : '';
            if (!text) {
                return null;
            }
            return { boulderId: boulderId, text: text, __source: source };
        }

        return null;
    }

    // The key carries the laps and the state a mark toggle asks for, so another number of laps, or taking a mark back
    // right after setting it, is a second action, not a double tap of the first.
    function tapKey(element) {
        return element.getAttribute('data-bw-action') + '|' + (element.getAttribute('data-bw-boulder') || '') + '|' +
            (element.getAttribute('data-bw-type') || '') + '|' + pickedLaps(element) + '|' +
            (element.getAttribute('data-bw-stars') || '') + '|' +
            (element.getAttribute('data-bw-favorite') || '') + '|' +
            (element.getAttribute('data-bw-project') || '');
    }

    function isDoubleTap(key) {
        const now = Date.now();
        const previous = lastClick.get(key) || 0;
        lastClick.set(key, now);
        return now - previous < DOUBLE_TAP_MS;
    }

    function handle(event) {
        const element = event.target instanceof Element
            ? event.target.closest('[data-bw-action]')
            : null;

        if (!element || element.hasAttribute('disabled')) {
            return;
        }

        const kind = element.getAttribute('data-bw-action');
        if (!kind) {
            return;
        }

        const offlineOnly = element.getAttribute('data-bw-mode') === 'offline-only';
        if (offlineOnly && window.blocwerkConnection && window.blocwerkConnection.isUp()) {
            return;
        }

        if (isDoubleTap(tapKey(element))) {
            event.preventDefault();
            return;
        }

        const payload = buildPayload(element);
        if (!payload) {
            return;
        }

        event.preventDefault();
        send(element, kind, payload);
    }

    function send(element, kind, payload) {
        const source = payload.__source;
        delete payload.__source;

        applyOptimistic(element);

        queue.enqueue(kind, payload).then(entry => {
            const button = element.isConnected ? element : twinOf(element);
            if (button) {
                addPip(button, entry.clientRequestId);
            }
            if (source) {
                // A page that went live under the tap has a new box with the same text (page-drafts.js).
                const box = document.querySelector(element.getAttribute('data-bw-text'));
                if (box && box !== source && box.value.trim() === payload.text) {
                    clearBox(box);
                }
                clearBox(source);
                window.blocwerkPageDrafts?.commentSent();
            }
        }).catch(err => {
            console.error('[blocwerk-offline] enqueue failed', err);
            window.dispatchEvent(new CustomEvent('bw:offline-error', {
                detail: { message: err && err.message ? err.message : 'Could not save this action.' }
            }));
        });
    }

    function clearBox(box) {
        box.value = '';
        box.dispatchEvent(new Event('input', { bubbles: true }));
    }

    // The live page's own button for the one it took away; a mark toggle may ask for the other state by now.
    function twinOf(element) {
        const same = name => button => button.getAttribute(name) === element.getAttribute(name);
        return selectAll('[data-bw-action]').filter(same('data-bw-action')).filter(same('data-bw-boulder'))
            .filter(same('data-bw-type')).find(same('data-bw-stars'));
    }

    // What a tap on this button would send now, as a function that sends it: begun-tap.js keeps it from the press on, for
    // a button the live page takes away before the release. Null when a tap would do nothing.
    function prepare(element) {
        const payload = element.hasAttribute('data-bw-mode') ? null : buildPayload(element);
        const key = tapKey(element);
        return payload && (() => {
            if (!isDoubleTap(key)) {
                send(element, element.getAttribute('data-bw-action'), payload);
            }
        });
    }

    document.addEventListener('click', handle, true);

    function notifyRefreshTargets() {
        refreshTargets.slice().forEach(notifyRefreshTarget);
    }

    function notifyRefreshTarget(ref) {
        try {
            ref.invokeMethodAsync('OnOfflineQueueFlushed').catch(() => {
                // Circuit died between the flush and the callback; the next reconnect
                // refreshes anyway.
            });
        } catch (err) {
            const i = refreshTargets.indexOf(ref);
            if (i >= 0) {
                refreshTargets.splice(i, 1);
            }
        }
    }

    document.addEventListener('bw:offline-flushed', () => {
        flushedAt = performance.now();
        queue.pending().then(entries => {
            if (entries.length === 0) {
                clearPips();
            }
            notifyRefreshTargets();
        });
    });

    window.blocwerkOfflineActions = {
        prepare: prepare,
        // readingForMs: how long ago the component began to read what it shows, or nothing if it need not be told.
        registerRefresh: function (dotNetRef, readingForMs) {
            refreshTargets.push(dotNetRef);
            if (performance.now() - flushedAt <= readingForMs + REGISTER_SLACK_MS) {
                notifyRefreshTarget(dotNetRef);
            }
        },
        unregisterRefresh: function (dotNetRef) {
            const i = refreshTargets.indexOf(dotNetRef);
            if (i >= 0) {
                refreshTargets.splice(i, 1);
            }
        },
        clearPips: clearPips,
        notifyRefreshTargets: notifyRefreshTargets
    };
})();
