// The circuit watchdog (circuit-watchdog.js): a circuit socket lost with no reconnect state from the framework, or a
// start that never finishes, is reported down when the device or the server is down. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/circuit-watchdog.js', import.meta.url), 'utf8');

function page(opts = {}) {
    const timers = [];
    let now = 1_000_000;
    const sockets = [];
    class FakeSocket {
        constructor(url) { this.url = url; this.listeners = {}; sockets.push(this); }
        addEventListener(t, fn) { (this.listeners[t] = this.listeners[t] || []).push(fn); }
        close() { (this.listeners.close || []).forEach(fn => fn({})); }
    }
    const conn = { status: 'connected', opened: false, lastChangeAt: 0, marked: 0, reloads: 0 };
    const comments = opts.markers ? ['Blazor:{"type":"server","prerenderId":"1","key":{}}', 'Blazor:{"prerenderId":"1"}'] : [' a comment '];
    const banner = { hidden: true };
    const shown = [];
    const storage = opts.storage ?? new Map();
    const win = {
        sessionStorage: {
            getItem: key => storage.get(key) ?? null,
            setItem: (key, value) => storage.set(key, value),
            removeItem: key => storage.delete(key),
        },
        addEventListener: () => {},
        location: { href: 'https://x/walls' },
        document: {
            documentElement: {},
            visibilityState: opts.hidden ? 'hidden' : 'visible',
            activeElement: opts.focus ? { tagName: opts.focus } : null,
            querySelectorAll: () => opts.fields ?? [],
            addEventListener: (type, fn) => { shown.push(fn); },
            getElementById: id => id === 'bw-start-failed' ? banner : opts.fallback ? { dataset: { href: opts.fallback } } : null,
            createTreeWalker: () => {
                let i = 0;
                return { nextNode: () => (i < comments.length ? { nodeValue: comments[i++] } : null) };
            },
        },
        navigator: { onLine: opts.onLine ?? true },
        WebSocket: FakeSocket,
        Date: { now: () => now },
        setTimeout: (fn, ms) => { timers.push({ fn, at: now + ms }); return timers.length; },
        clearTimeout: id => { if (id) { timers[id - 1].done = true; } },
        fetch: () => (opts.serverUp ? Promise.resolve({ ok: true }) : Promise.reject(new Error('refused'))),
        blocwerkConnection: {
            status: () => conn.status, circuitOpened: () => conn.opened, lastChangeAt: () => conn.lastChangeAt,
            reload: () => { conn.reloads++; },
            markDown: () => { conn.marked++; conn.status = 'failed'; }
        },
    };
    win.window = win;
    vm.runInNewContext(source, Object.assign(win, { String, Promise }));
    return {
        conn, sockets, win, banner,
        open: url => new win.WebSocket(url),
        show: () => { win.document.visibilityState = 'visible'; shown.splice(0).forEach(fn => fn()); },
        advance: async ms => {
            const end = now + ms;
            for (const t of timers.filter(x => !x.done && x.at <= end).sort((a, b) => a.at - b.at)) {
                t.done = true;
                now = t.at;
                t.fn();
            }
            now = end;
            await new Promise(resolve => setImmediate(resolve));
        },
    };
}

test('a circuit socket that drops with no reconnect state, the server gone: reported down after 2 s', async () => {
    const p = page();
    p.conn.opened = true;
    p.open('ws://x/_blazor?id=1').close();
    await p.advance(1900);
    assert.equal(p.conn.marked, 0);
    await p.advance(200);
    assert.equal(p.conn.marked, 1);
    assert.equal(p.conn.status, 'failed');
});

test('nothing is reported when the framework handles it, the server still answers, or it is not the circuit', async () => {
    const handled = page();
    handled.open('ws://x/_blazor?id=1').close();
    handled.conn.lastChangeAt = Date.now() + 10_000_000; // the framework raised a state after the close
    await handled.advance(3000);
    assert.equal(handled.conn.marked, 0);

    const up = page({ serverUp: true });
    up.open('ws://x/_blazor?id=1').close();
    await up.advance(3000);
    assert.equal(up.conn.marked, 0, 'a navigation or a resume: the server answers');

    const other = page();
    other.open('ws://x/some-feed').close();
    await other.advance(3000);
    assert.equal(other.conn.marked, 0);
});

test('a page with server components whose circuit has not opened after 10 s, offline: reported down', async () => {
    const offline = page({ onLine: false, serverUp: true, markers: true });
    offline.open('ws://x/_blazor?id=1'); // a socket that never opens, and never closes either
    await offline.advance(9000);
    assert.equal(offline.conn.marked, 0);
    await offline.advance(1100);
    assert.equal(offline.banner.hidden, true);
    assert.equal(offline.conn.marked, 1, 'navigator.onLine false: no need to ask the server');
});

test('only an unopened interactive page gets the retry banner when the server answers', async () => {
    const opened = page({ serverUp: true, markers: true });
    opened.conn.opened = true;
    await opened.advance(11000);
    assert.equal(opened.conn.marked, 0);
    assert.equal(opened.banner.hidden, true);

    const slow = page({ serverUp: true, markers: true });
    await slow.advance(11000);
    assert.equal(slow.banner.hidden, false);
    assert.equal(slow.conn.marked, 0, 'a slow start with the server answering is not offline');

    const staticPage = page({ serverUp: true });
    await staticPage.advance(11000);
    assert.equal(staticPage.banner.hidden, true);
    assert.equal(staticPage.conn.marked, 0, 'no server component markers: no circuit to wait for');
});

test('three automatic reloads per tab, then manual only until a circuit opens', async () => {
    const opts = { serverUp: true, markers: true, storage: new Map() };
    for (let i = 0; i < 4; i++) {
        const p = page(opts);
        await p.advance(10000);
        assert.equal(p.banner.hidden, false);
        await p.advance(29999);
        assert.equal(p.conn.reloads, 0);
        await p.advance(1);
        assert.equal(p.conn.reloads, i < 3 ? 1 : 0);
    }
    const good = page(opts);
    good.conn.opened = true;
    good.win.bwCircuitStarted();
    const next = page(opts);
    await next.advance(10000);
    await next.advance(30000);
    assert.equal(next.conn.reloads, 1);
});

test('a late open removes the message and cancels the reload', async () => {
    const p = page({ serverUp: true, markers: true });
    await p.advance(10000);
    p.conn.opened = true;
    p.win.bwCircuitStarted();
    assert.equal(p.banner.hidden, true);
    await p.advance(30000);
    assert.equal(p.conn.reloads, 0);
});

test('a server lost before the retry goes through offline recovery', async () => {
    const opts = { serverUp: true, markers: true };
    const p = page(opts);
    await p.advance(10000);
    opts.serverUp = false;
    await p.advance(30000);
    assert.equal(p.conn.marked, 1);
    assert.equal(p.banner.hidden, true);
    assert.equal(p.conn.reloads, 0);
});

test('without session storage the banner offers manual retry only', async () => {
    const p = page({ serverUp: true, markers: true });
    Object.defineProperty(p.win, 'sessionStorage', { get() { throw new Error('blocked'); } });
    await p.advance(10000);
    await p.advance(30000);
    assert.equal(p.banner.hidden, false);
    assert.equal(p.conn.reloads, 0);
});

test('a reconnect or a terminal failure takes precedence over startup recovery', async () => {
    for (const state of ['reconnecting', 'failed', 'rejected', 'terminal']) {
        const p = page({ serverUp: true, markers: true });
        if (state === 'terminal') {
            p.win.blocwerkCircuitFailed = () => true;
        } else {
            p.conn.status = state;
        }
        await p.advance(10000);
        assert.equal(p.banner.hidden, true);
        assert.equal(p.conn.marked, 0);
    }
});

test('no automatic reload under someone typing or after a navigation; the button stays', async () => {
    const moved = page({ serverUp: true, markers: true });
    const cases = [
        page({ serverUp: true, markers: true, focus: 'INPUT' }),
        page({ serverUp: true, markers: true, fields: [{ value: '12', defaultValue: '' }] }),
        moved,
    ];
    for (const p of cases) {
        await p.advance(10000);
        assert.equal(p.banner.hidden, false);
        moved.win.location.href = 'https://x/help';
        await p.advance(30000);
        assert.equal(p.conn.reloads, 0);
        assert.equal(p.banner.hidden, false);
    }
});

test('a hidden tab shows and reloads nothing until it has been visible for a while', async () => {
    const p = page({ serverUp: true, markers: true, hidden: true });
    await p.advance(10000);
    await p.advance(60000);
    assert.equal(p.banner.hidden, true);
    p.show();
    await p.advance(9999);
    assert.equal(p.banner.hidden, true);
    await p.advance(1);
    assert.equal(p.banner.hidden, false);
    p.win.document.visibilityState = 'hidden';
    await p.advance(30000);
    assert.equal(p.conn.reloads, 0, 'hidden when the reload was due');
    p.show();
    await p.advance(10000);
    await p.advance(30000);
    assert.equal(p.conn.reloads, 1);
});

test('a refused public start goes to the static page once, never a different origin or a static loop', async () => {
    for (const fallback of ['/public/walls/abc', '/public/walls/abc/boulders/def', '//evil.example']) {
        const p = page({ serverUp: true, markers: true, fallback });
        const visits = [];
        p.win.location.replace = href => visits.push(href);
        await p.advance(11000);
        assert.deepEqual(visits, fallback.startsWith('//') ? [] : [fallback]);
        const copy = page({ serverUp: true, markers: false, fallback });
        await copy.advance(11000);
        assert.equal(copy.banner.hidden, true);
    }
});
