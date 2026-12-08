/*
 * bwUpdateSoon: "Blocwerk is updating soon, save your work", and the "Blocwerk is updating" page while it is down.
 *
 * The deploy raises the notice while it waits for the busy gate (UpdateSoonNotice.cs). It reaches the page two ways:
 * pushed over the circuit (MaintenanceWatcher.razor calls note()) and on every /alive read (maintenance.js calls
 * fromAlive()). Both carry saveInSeconds, counted from that moment, so the device's clock does not matter.
 *
 *   1. While the notice is live the connection pill says so (offline-status.js reads view()).
 *   2. At the save time the page asks its circuit to save its open editors (MaintenanceWatcher.SaveNow, the same
 *      handlers the pre-deploy flush runs: a draft where publishing is not possible, a copy on the device where not
 *      even that is). A circuit that is down then saves as soon as it is back.
 *   3. While an announced update is in progress and the circuit is down, a full page "Blocwerk is updating" covers the
 *      dead page. maintenance.js reloads onto the new build by itself; the page goes with the reload.
 *
 * The state (create) is pure over injected timers and a clock, so node tests it (test/js/update-soon.test.mjs).
 */
(function (root, factory) {
    'use strict';
    const api = factory();
    if (typeof module === 'object' && module.exports) {
        module.exports = api;
    } else {
        root.bwUpdateSoon = api.install(root);
    }
})(typeof self !== 'undefined' ? self : this, function () {
    'use strict';

    const LABEL = 'Blocwerk is updating soon, save your work';
    const PAGE_ID = 'bw-updating-page';

    function minutes(ms) {
        return Math.max(1, Math.ceil(ms / 60000));
    }

    /**
     * deps: now() -> ms, setTimer(fn, ms) -> handle, clearTimer(handle), changed() after any state change.
     */
    function create(deps) {
        let active = false;
        let deadline = 0;
        let timer = null;
        let due = false;
        let saved = false;
        let saving = false;
        let ref = null;

        function arm() {
            if (timer !== null) {
                deps.clearTimer(timer);
            }
            timer = deps.setTimer(function () {
                timer = null;
                due = true;
                save();
            }, Math.max(0, deadline - deps.now()));
        }

        function save() {
            if (!due || saved || saving || !ref) {
                return;
            }
            saving = true;
            Promise.resolve()
                .then(function () { return ref.invokeMethodAsync('SaveNow'); })
                .then(function () { saved = true; }, function () { /* circuit down: retried on reconnect */ })
                .then(function () { saving = false; deps.changed(); });
        }

        function note(saveInSeconds) {
            const seconds = Number(saveInSeconds);
            const at = deps.now() + (isFinite(seconds) && seconds > 0 ? seconds * 1000 : 0);
            if (active && deadline <= at) {
                return;
            }
            active = true;
            deadline = at;
            arm();
            deps.changed();
        }

        function clear() {
            if (!active) {
                return;
            }
            active = false;
            due = false;
            saved = false;
            if (timer !== null) {
                deps.clearTimer(timer);
                timer = null;
            }
            deps.changed();
        }

        return {
            note: note,
            clear: clear,
            attach: function (dotnet) {
                ref = dotnet;
                save();
            },
            fromAlive: function (body) {
                if (body && body.updateSoon) {
                    note(body.saveInSeconds);
                } else if (body && !body.maintenance) {
                    clear();
                }
            },
            /** The circuit is back: a save that could not reach it runs now. */
            reconnected: save,
            active: function () {
                return active;
            },
            saved: function () {
                return saved;
            },
            view: function () {
                if (!active) {
                    return null;
                }
                const detail = saved
                    ? 'Your open edits were saved. This page reloads by itself once the update is done.'
                    : due
                        ? 'Saving your open edits…'
                        : 'An update is about to start. Open edits save by themselves in about ' + minutes(deadline - deps.now()) + ' min.';
                return { tone: 'info', urgent: true, label: LABEL, detail: detail };
            }
        };
    }

    /** Whether the "Blocwerk is updating" page should cover this one. */
    function showsPage(connection, maintenance) {
        return connection !== 'connected'
            && !!maintenance && maintenance.phase === 'watching' && maintenance.reason === 'announced';
    }

    function drawPage(doc, show) {
        let page = doc.getElementById(PAGE_ID);
        if (!show) {
            if (page) {
                page.remove();
            }
            return;
        }
        if (page || !doc.body) {
            return;
        }
        page = doc.createElement('div');
        page.id = PAGE_ID;
        page.className = 'bw-updating-page';
        page.setAttribute('role', 'status');
        page.innerHTML = '<div class="maintenance-notice"><div class="maintenance-icon">\u{1F6E0}️</div>'
            + '<h2>Blocwerk is updating</h2>'
            + '<p>This takes a minute or two. The page comes back by itself when the update is done.</p></div>';
        doc.body.appendChild(page);
    }

    function install(win) {
        let lastConnection = 'connected';
        let watchStarted = false;
        const state = create({
            now: function () { return Date.now(); },
            setTimer: function (fn, ms) { return win.setTimeout(fn, ms); },
            clearTimer: function (handle) { win.clearTimeout(handle); },
            changed: function () {
                if (win.blocwerkStatus) {
                    win.blocwerkStatus.render();
                }
            }
        });

        /** Called by offline-status.js on every pill render: connection changes and maintenance repaints. */
        function sync(connection) {
            if (connection === 'connected' && lastConnection !== 'connected') {
                watchStarted = false;
                state.reconnected();
            }
            lastConnection = connection;

            // The circuit went down while an update was waiting: that is the update (the announcement may not have
            // reached this page). Watch for the new build; maintenance.js stops again if the server says otherwise.
            if (connection !== 'connected' && state.active() && !watchStarted
                && win.bwMaintenance && !win.bwMaintenance.active()) {
                watchStarted = true;
                win.bwMaintenance.begin({ message: null });
                return;
            }
            drawPage(win.document, showsPage(connection, win.bwMaintenance ? win.bwMaintenance.state() : null));
        }

        return Object.assign({ sync: sync }, state);
    }

    return { create: create, install: install, showsPage: showsPage, LABEL: LABEL };
});
