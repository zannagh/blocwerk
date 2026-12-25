/*
 * bwAssetMirror — the identity mirror: what the last page start recorded about this device, in localStorage, beside the
 * ledger's meta (asset-session.js). A page whose IndexedDB fails runs on an empty memory ledger; this is all it knows of
 * the device, and all the next start with storage learns about what such a page did.
 *
 *   activePartition, userTag, locked   as in the ledger's meta
 *   kiosk      the last Server page was a kiosk tablet's (asset-session.js)
 *   cleared    OWED DELETES: labels whose data a page without storage had to delete and could not reach (a Clear, a
 *              sign-out, another person, a dropped lock). They stay, whatever happens since, until a start with storage
 *              has deleted them. Noted BEFORE the first wait and settled after the deletes: a page can be closed while
 *              its storage hangs. Stored as null, one label, or an array of several; read through clearedOf().
 *
 * A LOST WRITE. A crash of the browser can take back what was written here last (WebKit), so nothing may be concluded from
 * what is missing: `locked: null` beside a lock on the disk says nothing, the lock stands (neither shown nor deleted). Only
 * a label in `cleared` makes a start delete what the disk has locked, and every delete writes it.
 *
 * THE WORKER'S LABEL is the second witness: the last label the server named to the worker (service-worker.js, in the
 * cache `bw-sw-state`). Where nothing was locked, a lost note of a sign-out leaves ledger and mirror agreeing on the
 * person who left, so the offline client shows a person's copy only while the worker's label names the same person, else
 * it says "locked" (client-store.js). Every page whose label differs has the worker ask the server again, before its
 * ledger opens (asset-session.js arriving); the signed-out page always does. On a first visit there is no worker yet: the
 * page asks once when one takes it over.
 *   notes      1: written by a version that notes every delete in `cleared`. A mirror of the release before it has no such
 *              mark, and there `locked: null` alone can be a Clear: it still deletes. Such a mirror stays unmarked through
 *              pages without storage, until a start with storage has acted on it.
 */
window.bwAssetMirror = (function () {
    'use strict';

    const KEY = 'blocwerk-asset-identity';
    const STATE_CACHE = 'bw-sw-state';
    const WORKER_KEY = '/__bw/partition';
    const USER_LABEL = /^u-[a-z2-7]{20}$/;
    const REAL_LABEL = /^(anon|[uk]-[a-z2-7]{20})$/;

    /** The mirror ({} when there is none yet), or null when localStorage cannot be read. */
    function read(win) {
        try {
            const value = win.localStorage.getItem(KEY);
            const parsed = value ? JSON.parse(value) : {};
            return parsed && typeof parsed === 'object' ? parsed : {};
        } catch (e) {
            return null;
        }
    }

    /** True when it is stored. */
    function write(win, value) {
        try {
            win.localStorage.setItem(KEY, JSON.stringify(value));
            return true;
        } catch (e) {
            // A full storage: no mirror (a degraded start then announces, which is the safe side) rather than an outdated one.
            try {
                win.localStorage.removeItem(KEY);
            } catch (e2) {
                /* no storage at all */
            }
            return false;
        }
    }

    /** `locked: null` as the release before `notes` left it: perhaps a Clear that is written nowhere else. */
    const oldDrop = saved => !!saved && saved.locked === null && saved.notes !== 1;

    /** Whether the disk's lock on `label` was dropped by a page without storage: its data must go. Else it stands. */
    const dropped = (saved, label) => clearedOf(saved).includes(label) || oldDrop(saved);

    /** Merges `change` into the mirror; returns the merged mirror, or null when it cannot be read. */
    function patch(win, change) {
        const current = read(win);
        if (current) {
            write(win, Object.assign(current, oldDrop(current) ? {} : { notes: 1 }, change));
        }
        return current;
    }

    /** The labels the next start with storage still has to delete: an array, also from a mirror with one label. */
    function clearedOf(saved) {
        const value = saved ? saved.cleared : null;
        return (Array.isArray(value) ? value : [value]).filter(label => typeof label === 'string' && REAL_LABEL.test(label));
    }

    /** Labels as `cleared` stores them: one as a string, which is all an older page or offline client can read. */
    function pack(labels) {
        const all = [...new Set(clearedOf({ cleared: labels }))];
        return all.length > 1 ? all : all[0] ?? null;
    }

    /** Adds labels to the owed deletes. */
    function owe(win, labels) {
        const saved = read(win);
        if (saved) {
            patch(win, { cleared: pack(clearedOf(saved).concat(labels)) });
        }
    }

    /** Takes labels off the owed deletes: a start with storage has deleted them. Others, owed meanwhile, stay. */
    function settle(win, labels) {
        const owed = clearedOf(read(win));
        if (owed.some(label => labels.includes(label))) {
            patch(win, { cleared: pack(owed.filter(label => !labels.includes(label))) });
        }
    }

    /** Every label a mirror, or a ledger's meta, names as holding data: active or locked. */
    function labelsOf(saved) {
        return clearedOf({ cleared: saved ? [saved.activePartition, saved.locked && saved.locked.label] : [] });
    }

    /**
     * A sign-out: nothing is active or locked from here on, and every label the mirror and the ledger's `meta` name is
     * owed. Before anything is deleted: when the page leaves or loses its storage half way through, the next start still
     * deletes it. Returns the labels, to settle() once they are gone.
     */
    function signOut(win, meta) {
        const saved = read(win);
        const owed = clearedOf(saved).concat(labelsOf(saved), labelsOf(meta));
        patch(win, { activePartition: null, locked: null, cleared: pack(owed) });
        return owed;
    }

    /** Has the worker read the cookie's label and the lock's marker again (sw-refresh-partition), without waiting for it. */
    function askWorker(win) {
        try {
            const store = win.bwAssetStore;
            if (store && typeof store.refreshWorkerPartition === 'function') {
                store.refreshWorkerPartition(win).catch(() => undefined);
                return;
            }
            const controller = win.navigator.serviceWorker && win.navigator.serviceWorker.controller;
            if (controller) {
                controller.postMessage({ proto: 1, type: 'sw-refresh-partition' });
            }
        } catch (e) {
            /* no worker */
        }
    }

    /** The last label the server named to the worker, or null: none, or it cannot be read. */
    async function workerLabel(win) {
        try {
            const found = (await win.caches.has(STATE_CACHE)) && await (await win.caches.open(STATE_CACHE)).match(WORKER_KEY);
            return found ? await found.text() : null;
        } catch (e) {
            return null;
        }
    }

    /** Whether the copy of `label` may be shown by the worker's word. Only a person's copy asks for it. */
    const confirmed = async (win, label) => !USER_LABEL.test(String(label)) || (await workerLabel(win)) === label;

    // The page was not controlled at its start (a first visit) and asks when a worker takes it over, unless somebody taps
    // "Sign out" before.
    let waiting = false;

    /** A page of `label`: the worker asks the server again when it knows another one, or none. */
    async function follow(win, label) {
        if (!REAL_LABEL.test(String(label)) || (await workerLabel(win)) === label) {
            return;
        }
        const sw = win.navigator.serviceWorker;
        if (!sw || sw.controller) {
            askWorker(win);
        } else if (!waiting) {
            waiting = true;
            sw.addEventListener('controllerchange', () => {
                if (waiting) {
                    askWorker(win);
                }
            }, { once: true });
        }
    }

    /** The tap on "Sign out": the worker's label goes, so nothing depends on the next page. Never throws. */
    async function forgetWorkerLabel(win) {
        waiting = false; // the cookie is still theirs: asking now would write the label back
        try {
            await (await win.caches.open(STATE_CACHE)).delete(WORKER_KEY);
        } catch (e) {
            /* no storage: the signed-out page has the worker ask */
        }
    }

    return { KEY, read, write, patch, clearedOf, pack, owe, settle, labelsOf, signOut, oldDrop, dropped, askWorker, confirmed, follow, forgetWorkerLabel };
})();
