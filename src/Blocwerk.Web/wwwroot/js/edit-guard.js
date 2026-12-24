/*
 * bwEditGuard — a browser-side ref-count of "an editor with unsaved work is open on this circuit".
 *
 * The maintenance watchdog (maintenance.js) reads isEditing() before it takes the kiosk
 * auto-reconnect reload. That reload throws away anything that lives only in circuit state — holds
 * placed in a boulder or wall editor that has not been saved yet — so it must be held back while
 * such an editor is open. The server-side edit components (the ones that take a CircuitEditActivity
 * busy lease) call enter() when they open and exit() when they close, through EditGuardInterop.
 *
 * Keyed and ref-counted so overlapping and repeated editors compose: two enter('wall-segment') plus
 * one enter('boulder-edit') need three matching exits before the guard clears. exit() never drops a
 * key below zero, so a stray exit (a torn-down circuit's dispose that still reached JS) is harmless.
 *
 * The state is per page load only: a reload starts fresh, which is exactly right — nothing is being
 * edited across a reload. It lives outside the circuit so a dropped connection cannot clear it.
 *
 * UPLOADS that send by themselves (beta-video.js, capture-video.js, refresh-upload.js) hold the guard too, through hold():
 * they go on without the circuit, and only a reload cuts them off. A file that travels over the circuit (InputFile) does
 * not: it ends with the circuit, and a guard nobody can clear any more would keep the page from ever healing itself.
 *
 * A HOLD WITH AN END, holdFor(): for a page that may be forgotten with something unsaved on it (the hangboard,
 * HangboardHold.cs). It ends by its own clock, so also when the circuit is gone and nobody can let it go any more.
 *
 * enter() also takes the circuit's presence handle (a DotNetObjectReference to EditPresenceInterop), which
 * edit-presence.js reports real user input and page visibility through while any key is held.
 *
 * Exposes window.bwEditGuard:
 *   enter(key, presence?) -> increment the ref-count for key; remember the presence handle if given
 *   exit(key)  -> decrement it, never below zero
 *   hold(key)  -> enter(key), and a function that exits once, however often it is called
 *   holdFor(key, ms, presence?) -> hold key until ms from now; called again, from now again
 *   letGo(key) -> end that hold
 *   isEditing() -> bool, true while any key is held
 *   presence() -> the last presence handle passed to enter(), or null
 */
(function () {
    'use strict';

    var counts = Object.create(null);
    var ends = Object.create(null);
    var presenceHandle = null;

    function enter(key, presence) {
        var k = key || 'default';
        counts[k] = (counts[k] || 0) + 1;
        keepPresence(presence);
    }

    function keepPresence(presence) {
        if (presence) {
            presenceHandle = presence;

            // Tell the server at once that this page reports presence (edit-presence.js).
            if (window.bwEditPresence && window.bwEditPresence.resync) {
                window.bwEditPresence.resync();
            }
        }
    }

    function exit(key) {
        var k = key || 'default';
        if (!counts[k]) {
            return;
        }

        counts[k] -= 1;
        if (counts[k] <= 0) {
            delete counts[k];
        }
    }

    function hold(key) {
        var held = true;
        enter(key);
        return function () {
            if (held) {
                held = false;
                exit(key);
            }
        };
    }

    function holdFor(key, ms, presence) {
        ends[key] = Date.now() + ms;
        keepPresence(presence);
    }

    function letGo(key) {
        delete ends[key];
    }

    function isEditing() {
        for (var k in counts) {
            if (counts[k] > 0) {
                return true;
            }
        }

        for (var e in ends) {
            if (Date.now() < ends[e]) {
                return true;
            }
        }

        return false;
    }

    function presence() {
        return presenceHandle;
    }

    window.bwEditGuard = {
        enter: enter,
        exit: exit,
        hold: hold,
        holdFor: holdFor,
        letGo: letGo,
        isEditing: isEditing,
        presence: presence
    };
})();
