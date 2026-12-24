// editor-watch.js: a script that fails while a wall is edited, and a page that vanished, are told to the server.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/editor-watch.js', import.meta.url), 'utf8');

/** A tab; `load()` is a page load in it, which keeps the tab's storage. */
function tab() {
    const stored = new Map();
    const it = { sent: [] };
    it.load = () => {
        const on = {};
        const listen = (type, fn) => { on[type] = fn; };
        const document = { visibilityState: 'visible', addEventListener: listen };
        const window = { addEventListener: listen };
        const sessionStorage = { getItem: k => stored.get(k) ?? null, setItem: (k, v) => stored.set(k, v), removeItem: k => stored.delete(k) };
        vm.runInNewContext(source, { window, document, sessionStorage, Error, DOMException });
        it.fire = (type, event = {}) => on[type](event);
        it.show = visible => { document.visibilityState = visible ? 'visible' : 'hidden'; on.visibilitychange(); };
        it.watch = window.bwEditorWatch;
        return it.watch.start({ invokeMethodAsync: async (...told) => { it.sent.push(told); } });
    };
    return it;
}

test('an error and a rejection in the editor are told once, with the file and the line', () => {
    const it = tab();
    it.load();
    it.fire('error', { message: 'before', filename: 'a.js', lineno: 1 });
    it.watch.editing('wall');
    const error = { message: 'x is null', filename: 'https://host/js/viewport.abc.js?v=1', lineno: 12 };
    it.fire('error', error);
    it.fire('error', error);
    it.fire('error', { filename: 'photo.jpg' });
    it.fire('error', { message: 'ResizeObserver loop completed with undelivered notifications.' });
    it.fire('unhandledrejection', { reason: Object.assign(new Error('no'), { stack: 'Error: no\n    at f (https://host/js/wall-dark.js:7:3)' }) });
    it.fire('unhandledrejection', { reason: { name: 'Anna' } });
    it.watch.editing(null);
    it.fire('error', { message: 'after' });
    assert.deepEqual(it.sent, [['ScriptFailed', 'x is null', 'viewport.abc.js:12'], ['ScriptFailed', 'no', 'wall-dark.js:7'],
        ['ScriptFailed', 'rejected with no error', 'unknown:0']]);
});

test('a script that keeps failing stops telling', () => {
    const it = tab();
    it.load();
    it.watch.editing('wall');
    for (let i = 0; i < 50; i++) {
        it.fire('error', { message: `error ${i}` });
    }

    assert.equal(it.sent.length, 10);
});

test('a new session of the same page begins with the editor closed', () => {
    const it = tab();
    it.load();
    it.watch.editing('wall');
    assert.equal(it.watch.start({ invokeMethodAsync: async (...told) => { it.sent.push(told); } }), null);
    it.fire('error', { message: 'elsewhere' });
    assert.deepEqual(it.sent, []);
    assert.equal(it.load(), null);
});

test('a page that vanished with the editor open is known at the next load, once', () => {
    const it = tab();
    assert.equal(it.load(), null);
    it.watch.editing('wall');
    assert.equal(it.load(), 'wall');
    assert.equal(it.load(), null);
});

test('a page that was left, closed or put away in the background did not vanish', () => {
    for (const end of [it => it.watch.editing(null), it => it.fire('pagehide'), it => it.show(false)]) {
        const it = tab();
        it.load();
        it.watch.editing('wall');
        end(it);
        assert.equal(it.load(), null);
    }

    const hidden = tab();
    hidden.load();
    hidden.show(false);
    hidden.watch.editing('wall');       // the answer to Edit comes when the phone is put away already
    assert.equal(hidden.load(), null);

    const back = tab();
    back.load();
    back.watch.editing('wall');
    back.show(false);
    back.show(true);
    assert.equal(back.load(), 'wall');
});
