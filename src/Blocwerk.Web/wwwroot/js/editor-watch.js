/*
 * What went wrong in the browser while a wall is edited, for the server's log (EditorWatch.cs): an error no script caught,
 * and a page that was gone without having been left, as when a phone runs out of memory. Sent are the error's own text, the
 * file and the line; the server takes out what the text quotes (BrowserErrorText.cs).
 */
window.bwEditorWatch = (function () {
    'use strict';

    /** In sessionStorage: this tab has an editor open and on screen. A page that goes in an orderly way takes it away; a
     *  duplicated tab gets a copy of it, which looks like a crash. */
    const OPEN = 'bwEditorOpen';
    /** A script that fails in every frame says so this often, then no more. */
    const MOST = 10;
    /** The browser's own notice about a late layout, not a fault. */
    const HARMLESS = /ResizeObserver loop/;

    let server = null;
    let wall = null;
    const told = new Set();

    function mark(open) {
        try {
            if (open) {
                sessionStorage.setItem(OPEN, wall);
            } else {
                sessionStorage.removeItem(OPEN);
            }
        } catch (e) {
            // No storage: a page that vanishes stays unknown.
        }
    }

    function report(message, file, line) {
        const where = (String(file || '').split('?')[0].split('/').pop() || 'unknown') + ':' + (line || 0);
        const text = String(message || 'no message').slice(0, 300), key = text + where;
        if (!wall || !server || HARMLESS.test(text) || told.has(key) || told.size >= MOST) {
            return;
        }

        told.add(key);
        server.invokeMethodAsync('ScriptFailed', text, where).catch(() => { /* no connection: nobody to tell */ });
    }

    /** The first file and line of a stack; Chromium and WebKit write them differently, both as file:line:column. */
    function placeOf(error) {
        const at = /([^\s()@]+):(\d+):\d+/.exec(error && error.stack || '');
        return at ? [at[1], at[2]] : [null, 0];
    }

    window.addEventListener('error', e => {
        if (e.message) {        // without one: a picture that did not load
            report(e.message, e.filename, e.lineno);
        }
    });
    window.addEventListener('unhandledrejection', e => {
        // Anything can be a reason; only an error's text is about the script.
        const isError = e.reason instanceof Error || e.reason instanceof DOMException;
        report(isError ? e.reason.message : 'rejected with no error', ...placeOf(e.reason));
    });
    window.addEventListener('pagehide', () => mark(false));
    // A phone may end a page in the background as it likes; that is no crash.
    document.addEventListener('visibilitychange', () => mark(!!wall && document.visibilityState === 'visible'));

    return {
        /** The page of a wall is live. Answers the wall whose editor vanished in this tab before, or null. */
        start: function (helper) {
            server = helper;
            let lost = null;
            try {
                lost = wall ? null : sessionStorage.getItem(OPEN);
            } catch (e) {
                // No storage.
            }

            // The page's session may be a new one with the editor closed; one that is open says so right after this.
            wall = null;
            mark(false);
            return lost;
        },
        /** The editor of this wall is open; null: closed. */
        editing: function (id) {
            wall = id;
            told.clear();
            mark(!!id && document.visibilityState === 'visible');
        }
    };
})();
