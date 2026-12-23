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
 *   notes      1: written by a version that notes every delete in `cleared`. A mirror of the release before it has no such
 *              mark, and there `locked: null` alone can be a Clear: it still deletes. Such a mirror stays unmarked through
 *              pages without storage, until a start with storage has acted on it.
 */
window.bwAssetMirror = (function () {
    'use strict';

    const KEY = 'blocwerk-asset-identity';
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

    return { KEY, read, write, patch, clearedOf, pack, owe, settle, labelsOf, signOut, oldDrop, dropped };
})();
