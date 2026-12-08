/*
 * bwUpdateSoon: "Blocwerk is updating soon, save your work", and the "Blocwerk is updating" page while it is down.
 *
 * The deploy raises the notice while open editors hold its busy gate (UpdateSoonNotice.cs, UpdateSoonPolicy.cs). It
 * reaches the page two ways: pushed over the circuit (MaintenanceWatcher.razor calls note()) and on every /alive read
 * (maintenance.js calls fromAlive()). Both carry saveInSeconds, counted from that moment, so the device's clock does not
 * matter.
 *
 *   1. While the notice is live the connection pill says so (offline-status.js reads view()).
 *   2. At the save time the page asks its circuit to save its open editors (MaintenanceWatcher.SaveNow: a draft where
 *      publishing is not possible, a copy on the device where not even that). The pill says what was saved, what was
 *      kept on the device and what could not be saved. After that it keeps watching: it saves again every minute while
 *      the notice lasts, so an editor opened later is saved too, and nothing edited after a save is called saved.
 *      A circuit that is down saves as soon as it is back.
 *   3. Once the server has said the update is due (the save time passed, or the update was announced) and the circuit
 *      has been down for a while, a full page "Blocwerk is updating" covers the dead page. A short blip keeps the
 *      ordinary reconnect wording. maintenance.js reloads onto the new build by itself; the page goes with the reload.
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
    // After the save time, the open editors are saved again this often while the notice lasts.
    const RESAVE_MS = 60 * 1000;
    // How long the circuit must be down, once the update is due, before the full page replaces the reconnect wording.
    const DOWN_MS = 8 * 1000;

    function minutes(ms) {
        return Math.max(1, Math.ceil(ms / 60000));
    }

    function count(n, one, many) {
        return n + ' ' + (n === 1 ? one : many);
    }

    /** The pill's sentence for one save's report: only what was saved is called saved. */
    function describe(report) {
        const parts = [];
        if (report.saved > 0) {
            parts.push(count(report.saved, 'open edit was saved', 'open edits were saved'));
        }
        if (report.keptOnDevice > 0) {
            parts.push(count(report.keptOnDevice, 'edit was kept on this device', 'edits were kept on this device') + ' until after the update');
        }
        const done = parts.length > 0 ? parts.join('; ') + '.' : 'Nothing open needed saving.';
        const failed = report.notSaved > 0
            ? ' ' + count(report.notSaved, 'edit could not be saved', 'edits could not be saved')
                + ': save or copy ' + (report.notSaved === 1 ? 'it' : 'them') + ' yourself now.'
            : '';
        return done + failed + ' Edits you make now are saved again within a minute.';
    }

    /**
     * deps: now() -> ms, setTimer(fn, ms) -> handle, clearTimer(handle), changed() after any state change.
     */
    function create(deps) {
        let active = false;
        let deadline = 0;
        let timer = null;
        let due = false;
        let report = null;
        let pending = false;
        let saving = false;
        let ref = null;

        function arm(ms) {
            if (timer !== null) {
                deps.clearTimer(timer);
            }
            timer = deps.setTimer(function () {
                timer = null;
                due = true;
                pending = true;
                save();
                arm(RESAVE_MS);
            }, Math.max(0, ms));
        }

        function save() {
            if (!pending || saving || !ref) {
                return;
            }
            saving = true;
            Promise.resolve()
                .then(function () { return ref.invokeMethodAsync('SaveNow'); })
                .then(function (result) {
                    report = {
                        saved: (result && result.saved) || 0,
                        keptOnDevice: (result && result.keptOnDevice) || 0,
                        notSaved: (result && result.notSaved) || 0
                    };
                    pending = false;
                }, function () { /* circuit down: retried on reconnect */ })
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
            if (!due) {
                arm(deadline - deps.now());
            }
            deps.changed();
        }

        function clear() {
            if (!active) {
                return;
            }
            active = false;
            due = false;
            report = null;
            pending = false;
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
            /** True once the save time has come: the server said the update is due. */
            due: function () {
                return active && due;
            },
            /** The last save's report ({ saved, keptOnDevice, notSaved }), or null before the first one landed. */
            report: function () {
                return report;
            },
            view: function () {
                if (!active) {
                    return null;
                }
                const detail = report
                    ? describe(report)
                    : due
                        ? 'Saving your open edits…'
                        : 'An update is about to start. Open edits save by themselves in about ' + minutes(deadline - deps.now()) + ' min.';
                return { tone: report && report.notSaved > 0 ? 'warn' : 'info', urgent: true, label: LABEL, detail: detail };
            }
        };
    }

    /**
     * Whether the "Blocwerk is updating" page should cover this one: the server said the update is due (the save time
     * passed, or the update was announced) and the circuit has been down for at least DOWN_MS.
     */
    function showsPage(connection, maintenance, soonDue, downForMs) {
        const announced = !!maintenance && maintenance.phase === 'watching' && maintenance.reason === 'announced';
        return connection !== 'connected' && downForMs >= DOWN_MS && (soonDue || announced);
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
        let downSince = null;
        let downTimer = null;
        let watchStarted = false;
        const state = create({
            now: function () { return Date.now(); },
            setTimer: function (fn, ms) { return win.setTimeout(fn, ms); },
            clearTimer: function (handle) { win.clearTimeout(handle); },
            changed: function () {
                // A live notice shortens the presence window; a report already waiting must not wait out the long one.
                if (win.bwEditPresence && win.bwEditPresence.rewindow) {
                    win.bwEditPresence.rewindow();
                }
                if (win.blocwerkStatus) {
                    win.blocwerkStatus.render();
                }
            }
        });

        /** Called by offline-status.js on every pill render: connection changes and maintenance repaints. */
        function sync(connection) {
            if (connection === 'connected') {
                if (lastConnection !== 'connected') {
                    watchStarted = false;
                    state.reconnected();
                }
                downSince = null;
            } else if (downSince === null) {
                downSince = Date.now();
                // Look again once the circuit has been down long enough for the page.
                win.clearTimeout(downTimer);
                downTimer = win.setTimeout(function () { sync(lastConnection); }, DOWN_MS);
            }
            lastConnection = connection;
            const downFor = downSince === null ? 0 : Date.now() - downSince;

            // Down for a while after the save time: that is the update (its announcement may not have reached this
            // page). Watch for the new build; maintenance.js stops again if the server says otherwise.
            if (connection !== 'connected' && downFor >= DOWN_MS && state.due() && !watchStarted
                && win.bwMaintenance && !win.bwMaintenance.active()) {
                watchStarted = true;
                win.bwMaintenance.begin({ message: null });
                return;
            }
            drawPage(win.document, showsPage(connection, win.bwMaintenance ? win.bwMaintenance.state() : null, state.due(), downFor));
        }

        return Object.assign({ sync: sync }, state);
    }

    return { create: create, install: install, showsPage: showsPage, describe: describe, LABEL: LABEL, DOWN_MS: DOWN_MS };
});
