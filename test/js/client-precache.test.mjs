// The page's half of the offline client (Phase 3 PR 3.9): client-precache.js asks the worker to precache the client
// once the asset cache's first fill is done, and only when it may (Save-Data, partition, offline walls, worker version,
// retry marker); sw-guard.js reloads a page whose controller no longer answers, once the server is reachable. Both run
// in a vm against hand-made fakes of the page.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const js = name => readFileSync(new URL(`../../src/Blocwerk.Web/wwwroot/js/${name}`, import.meta.url), 'utf8');
const VERSION = 'abcdef0123456789';
const ALICE = 'u-' + 'a'.repeat(20);

// `ua` loads asset-plan.js (bwAssetPlan.isMobile) with that user agent; without it the page has no plan (a phone's rule).
function precachePage({ version = VERSION, saveData = false, active = ALICE, walls = 1, degraded = false, worker = { client: null }, answer, storage = new Map(), fetchedAt = [], ua = null, keep3d = true, saved3d = false, filled = () => Promise.resolve() } = {}) {
    const asked = [];
    const timers = [];
    const fields = [];
    const state = new Map();
    const caches = { open: async name => ({ put: async (key, response) => state.set(`${name} ${key}`, await response.text()) }) };
    const win = {
        __bwAssetCacheManual: true,
        listeners: {},
        addEventListener: (type, fn) => { win.listeners[type] = fn; },
        setTimeout: (fn, ms) => timers.push({ fn, ms }),
        document: { querySelector: () => (version === null ? null : { getAttribute: () => version }) },
        navigator: { connection: { saveData }, userAgent: ua || '', maxTouchPoints: 0 },
        localStorage: { getItem: k => storage.get(k) ?? null, setItem: (k, v) => storage.set(k, v) },
        bwAssetCache: {
            ready: Promise.resolve(),
            filled,
            keep3d: () => keep3d,
            state: () => ({ active, env: { ledger: { degraded, wallsOf: async () => Array.from({ length: walls }, (_, i) => ({ wallId: 'w' + i, fetchedAt: fetchedAt[i], keepOffline: saved3d && i === 0, save3d: saved3d && i === 0 })) } } }),
        },
        bwAssetStore: {
            askWorker: async (w, type = 'sw-info', reply = type, ms = 0, extra = {}) => {
                asked.push(type);
                fields.push({ type, ...extra });
                if (type === 'sw-info') {
                    return worker ? { proto: 1, type, shell: 'blocwerk-shell-v5', ...worker } : null;
                }
                return answer === undefined
                    ? { proto: 1, type: 'client-precached', version: VERSION, complete: true, with3d: extra.group3d === 'precache' } : answer;
            },
        },
    };
    win.caches = caches;
    const context = vm.createContext({ window: win, document: win.document, Date, JSON, Number, Response });
    if (ua !== null) {
        vm.runInContext(js('asset-plan.js'), context);
    }
    vm.runInContext(js('client-precache.js'), context);
    return { win, asked, fields, storage, state, timers, run: () => win.bwClientPrecache.boot() };
}

test('the page asks for the precache once its fill is done, and records the complete version', async () => {
    const page = precachePage();
    assert.equal(await page.run(), 'complete');
    assert.deepEqual(page.asked, ['sw-info', 'client-precache']);
    assert.equal(JSON.parse(page.storage.get('bw-client-precache')).complete, true);
});

test('a fill still running after 20 s does not hold the precache back: an app opened for a minute gets the client', async () => {
    const page = precachePage({ filled: () => new Promise(() => undefined) });
    const done = page.run();
    await new Promise(resolve => setTimeout(resolve, 0));
    assert.deepEqual(page.asked, [], 'it waits for the fill at first');
    const wait = page.timers.find(t => t.ms === 20000);
    assert.ok(wait, 'for at most 20 s');
    wait.fn();
    assert.equal(await done, 'complete');
    assert.deepEqual(page.asked, ['sw-info', 'client-precache']);
});

test('Save-Data, no version, no partition, a degraded ledger or no offline wall: no precache', async () => {
    const cases = {
        'Save-Data': { saveData: true }, 'no version meta': { version: null },
        none: { active: 'none' }, degraded: { degraded: true }, 'no offline wall': { walls: 0 },
        'a kiosk with no wall': { active: 'k-' + 'k'.repeat(20), walls: 0 },
    };
    for (const [name, options] of Object.entries(cases)) {
        const page = precachePage(options);
        assert.equal(await page.run(), 'skipped', name);
        assert.deepEqual(page.asked.filter(t => t === 'client-precache'), [], name);
    }
    assert.equal(await precachePage({ active: 'anon' }).run(), 'complete', 'a share viewer with a wall precaches');
    assert.equal(await precachePage({ active: 'k-' + 'k'.repeat(20) }).run(), 'complete', 'a kiosk tablet with its wall precaches (PR 3.15)');
});

test('an old worker (no client field) or none is left alone; a complete one is not asked again', async () => {
    const old = precachePage({ worker: {} });
    assert.equal(await old.run(), 'unsupported');
    assert.equal(await precachePage({ worker: null }).run(), 'unsupported');
    const done = precachePage({ worker: { client: VERSION } });
    assert.equal(await done.run(), 'complete');
    assert.deepEqual(done.asked, ['sw-info']);
});

test('the precache waits as long as the guard for a worker that has to start first', async () => {
    const page = precachePage();
    const ask = page.win.bwAssetStore.askWorker;
    page.win.bwAssetStore.PATIENT_MS = 4000;
    page.win.bwAssetStore.askWorker = (w, type = 'sw-info', reply = type, ms = 0, ...rest) => (type === 'sw-info' && !(ms >= 4000) ? Promise.resolve(null) : ask(w, type, reply, ms, ...rest));
    assert.equal(await page.run(), 'complete');
    assert.match(js('sw-guard.js'), /PING_MS = 4000;/);
    assert.match(js('asset-store.js'), /PATIENT_MS = 4000;/);
});

test('a silent worker is reported, and the precache runs once more when it answers', async () => {
    const said = [];
    let info = null;
    const page = precachePage();
    page.win.bwWorkerWatch = { suspect: (reason, silent) => said.push([reason, silent]) };
    const ask = page.win.bwAssetStore.askWorker;
    page.win.bwAssetStore.askWorker = (w, type = 'sw-info', ...rest) => (type === 'sw-info' ? Promise.resolve(info) : ask(w, type, ...rest));
    assert.equal(await page.run(), 'unsupported');
    assert.deepEqual(said, [['precache', true]]);
    info = { proto: 1, type: 'sw-info', client: null };
    page.win.listeners['bw:worker-answers']();
    await new Promise(resolve => setTimeout(resolve, 0));
    assert.equal(await page.win.bwClientPrecache.done, 'complete');
    assert.equal(said.length, 1);
});

test('a failed attempt is not retried for 10 minutes, then is', async () => {
    const storage = new Map();
    assert.equal(await precachePage({ storage, answer: { complete: false, version: null } }).run(), 'failed');
    const again = precachePage({ storage });
    assert.equal(await again.run(), 'waiting');
    assert.deepEqual(again.asked, ['sw-info']);
    storage.set('bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now() - 11 * 60 * 1000, complete: false }));
    assert.equal(await precachePage({ storage }).run(), 'complete');
    assert.equal(await precachePage({ storage, worker: { client: null } }).run(), 'complete',
        'a marker never stops a worker that lost its copy from being asked again');
});

test('an attempt whose page was left is asked for again at once, whether its fill still runs or ended with its worker', async () => {
    for (const filling of [true, false]) {
        const storage = new Map([['bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now(), complete: false })]]);
        const page = precachePage({ storage, worker: { client: null, filling } });
        assert.equal(await page.run(), 'complete', `filling: ${filling}`);
        assert.deepEqual(page.asked, ['sw-info', 'client-precache']);
        assert.equal(JSON.parse(storage.get('bw-client-precache')).complete, true);
    }
});

test('a fill that still runs is joined even after an earlier failure', async () => {
    const storage = new Map([['bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now(), complete: false, failed: true })]]);
    assert.equal(await precachePage({ storage, worker: { client: null, filling: true } }).run(), 'complete');
    storage.set('bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now(), complete: false, failed: true }));
    assert.equal(await precachePage({ storage, worker: { client: null, filling: false } }).run(), 'waiting');
});

test('a complete copy whose 3D code failed to come is asked for at once when the worker lost it', async () => {
    const storage = new Map([['bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now(), complete: true, failed: true })]]);
    assert.equal(await precachePage({ storage, worker: { client: null } }).run(), 'complete');
});

test('a worker that ends without an answer is no failure: the next page asks again', async () => {
    const storage = new Map();
    assert.equal(await precachePage({ storage, answer: null }).run(), 'failed');
    assert.equal(await precachePage({ storage }).run(), 'complete');
});

const DESKTOP = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36';
const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1';
const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Mobile Safari/537.36';
const group3dOf = page => page.fields.find(f => f.type === 'client-precache')?.group3d;

test("the 3D code: a desktop precaches it, a phone or tablet only once 3D was opened there, never without the opt-in", async () => {
    const cases = { desktop: [{ ua: DESKTOP }, 'precache'], iPhone: [{ ua: IPHONE }, 'opened'], Android: [{ ua: ANDROID }, 'opened'],
        'desktop, no 3D opt-in': [{ ua: DESKTOP, keep3d: false }, 'none'], 'phone, no 3D opt-in': [{ ua: IPHONE, keep3d: false }, 'none'],
        'no asset plan': [{}, 'opened'] };
    for (const [name, [options, group]] of Object.entries(cases)) {
        const page = precachePage(options);
        assert.equal(await page.run(), 'complete', name);
        assert.equal(group3dOf(page), group, name);
    }
});

test('a kiosk tablet precaches the 3D code whatever the device, the 3D setting or Save-Data says', async () => {
    const KIOSK = 'k-' + 'k'.repeat(20);
    for (const options of [{ ua: IPHONE }, { ua: ANDROID, keep3d: false }, { ua: DESKTOP, saveData: true }, { ua: IPHONE, keep3d: false, saveData: true }]) {
        const page = precachePage({ active: KIOSK, fetchedAt: [Date.now()], ...options });
        assert.equal(await page.run(), 'complete', JSON.stringify(options));
        assert.equal(group3dOf(page), 'precache', JSON.stringify(options));
    }
});

test('a complete version is asked once more on a desktop that went without the 3D code, never on a phone', async () => {
    const storage = new Map([['bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now(), complete: true })]]);
    const desktop = precachePage({ ua: DESKTOP, storage, worker: { client: VERSION } });
    assert.equal(await desktop.run(), 'complete');
    assert.equal(group3dOf(desktop), 'precache');
    assert.equal(JSON.parse(storage.get('bw-client-precache')).with3d, true);
    const again = precachePage({ ua: DESKTOP, storage, worker: { client: VERSION } });
    await again.run();
    assert.deepEqual(again.asked, ['sw-info'], 'not again once it has the 3D code');
    const left = new Map([['bw-client-precache', JSON.stringify({ version: VERSION, at: Date.now(), complete: false })]]);
    const reloaded = precachePage({ ua: DESKTOP, storage: left, worker: { client: VERSION } });
    assert.equal(await reloaded.run(), 'complete', 'the page that asked was gone before the answer: no retry wait');
    assert.equal(group3dOf(reloaded), 'precache');
    const phone = precachePage({ ua: IPHONE, storage: new Map(), worker: { client: VERSION } });
    await phone.run();
    assert.deepEqual(phone.asked, ['sw-info']);
});

test('without the opt-in, a wall saved for offline 3D makes the device `opened`: the 3D code stays across versions', async () => {
    for (const ua of [DESKTOP, IPHONE]) {
        const page = precachePage({ ua, keep3d: false, saved3d: true });
        await page.run();
        assert.equal(group3dOf(page), 'opened', ua);
    }
});

test('store3d() asks the worker as the device is, and never without the opt-in and no wall saved for 3D', async () => {
    const cases = [[{ ua: DESKTOP }, 'precache'], [{ ua: IPHONE }, 'opened'], [{ ua: IPHONE, keep3d: false, saved3d: true }, 'opened'],
        [{ ua: DESKTOP, keep3d: false }, null]];
    for (const [options, group] of cases) {
        const page = precachePage(options);
        await page.win.bwClientPrecache.store3d();
        assert.deepEqual(page.fields.filter(f => f.type === 'client-store-3d').map(f => f.group3d), group ? [group] : [], JSON.stringify(options));
    }
});

test('a desktop top-up whose 3D code failed is asked again only after 10 minutes', async () => {
    const storage = new Map();
    const first = precachePage({ ua: DESKTOP, storage, worker: { client: VERSION }, answer: { complete: true, version: VERSION, with3d: false } });
    assert.equal(await first.run(), 'complete');
    assert.equal(group3dOf(first), 'precache');
    const soon = precachePage({ ua: DESKTOP, storage, worker: { client: VERSION } });
    await soon.run();
    assert.deepEqual(soon.asked, ['sw-info'], 'not on every page');
    const marker = JSON.parse(storage.get('bw-client-precache'));
    storage.set('bw-client-precache', JSON.stringify({ ...marker, at3d: Date.now() - 11 * 60 * 1000 }));
    const later = precachePage({ ua: DESKTOP, storage, worker: { client: VERSION } });
    await later.run();
    assert.equal(group3dOf(later), 'precache');
});

// sw-guard.js: `answers` is how the controller answers each sw-info in turn (true answers, false stays silent).
function guardPage({ controller = true, answers = [true], alive = true, editing = false, lastReload = null, active = null, signedInTablet = false } = {}) {
    const timers = [];
    const session = new Map(lastReload === null ? [] : [['bw-sw-guard-reload', String(lastReload)]]);
    const page = { reloads: 0, events: [], attr: null, pings: 0 };
    class MessageChannel {
        constructor() {
            this.port1 = {};
            this.port2 = { postMessage: m => this.port1.onmessage({ data: m }) };
        }
    }
    const worker = {
        postMessage: (message, [port]) => {
            const answer = answers[Math.min(page.pings++, answers.length - 1)];
            if (answer) {
                queueMicrotask(() => port.postMessage({ proto: 1, type: 'sw-info' }));
            }
        },
    };
    const win = {
        __bwSwGuardManual: true,
        navigator: { serviceWorker: { controller: controller ? worker : null } },
        MessageChannel,
        setTimeout: (fn, ms) => { const t = { fn, ms }; timers.push(t); setTimeout(() => t.fn(), 0); return timers.length; },
        clearTimeout: id => { timers[id - 1].fn = () => undefined; },
        fetch: async url => { page.fetched = url; if (!alive) { throw new TypeError('down'); } return { ok: true }; },
        sessionStorage: { getItem: k => session.get(k) ?? null, setItem: (k, v) => session.set(k, v) },
        location: { reload: () => { page.reloads++; } },
        document: { visibilityState: 'visible', activeElement: active, getElementById: id => (signedInTablet && id === 'bw-kiosk-release' ? {} : null), addEventListener: () => undefined, documentElement: { setAttribute: (k, v) => { page.attr = v; } } },
        dispatchEvent: e => page.events.push(e.type),
        CustomEvent: class { constructor(type) { this.type = type; } },
        bwEditGuard: { isEditing: () => editing },
    };
    vm.runInNewContext(js('sw-guard.js'), { window: win, Date, Number, String, Promise, queueMicrotask, setTimeout });
    return { page, session, check: () => win.bwSwGuard.boot() };
}

test('a live controller, or none, is left alone', async () => {
    assert.equal(await guardPage().check(), 'alive');
    assert.equal(await guardPage({ answers: [false, true] }).check(), 'alive', 'one silent ask is not a loss');
    const none = guardPage({ controller: false });
    assert.equal(await none.check(), 'uncontrolled');
    assert.equal(none.page.reloads, 0);
});

test('a controller that answers nothing twice reloads the page once the server is reachable', async () => {
    const lost = guardPage({ answers: [false] });
    assert.equal(await lost.check(), 'reloading');
    assert.equal(lost.page.reloads, 1);
    assert.equal(lost.page.fetched, '/alive');
    assert.ok(Number(lost.session.get('bw-sw-guard-reload')) > 0);
});

test('a lost worker falls back instead of reloading: server down, an editor open, or a reload within 5 minutes', async () => {
    const cases = {
        'server down': { alive: false }, editing: { editing: true }, 'somebody signed in on the tablet': { signedInTablet: true }, 'reloaded just now': { lastReload: Date.now() - 1000 },
        'text typed in an input': { active: { tagName: 'INPUT', value: 'a comment' } },
        'text typed in a textarea': { active: { tagName: 'TEXTAREA', value: 'beta notes' } },
        'text in a contenteditable': { active: { tagName: 'DIV', isContentEditable: true, textContent: ' draft ' } },
    };
    for (const [name, options] of Object.entries(cases)) {
        const guard = guardPage({ answers: [false], ...options });
        assert.equal(await guard.check(), 'lost', name);
        assert.equal(guard.page.reloads, 0, name);
        assert.equal(guard.page.attr, 'lost', name);
        assert.deepEqual(guard.page.events, ['bw-worker-lost'], name);
    }
    assert.equal(await guardPage({ answers: [false], lastReload: Date.now() - 6 * 60 * 1000 }).check(), 'reloading');
    assert.equal(await guardPage({ answers: [false], active: { tagName: 'INPUT', value: '' } }).check(), 'reloading', 'an empty focused field');
});

test('deploy() posts deploy-pending or deploy-done to the controller, and does nothing without one', async () => {
    const posted = [];
    const win = {
        __bwSwGuardManual: true,
        navigator: { serviceWorker: { controller: { postMessage: m => posted.push(m) } } },
    };
    vm.runInNewContext(js('sw-guard.js'), { window: win, Date, Number, String, Promise });
    assert.equal(win.bwSwGuard.deploy(true), true);
    assert.equal(win.bwSwGuard.deploy(false), true);
    assert.deepEqual(posted.map(m => ({ ...m })), [{ proto: 1, type: 'deploy-pending' }, { proto: 1, type: 'deploy-done' }]);
    win.navigator.serviceWorker.controller = null;
    assert.equal(win.bwSwGuard.deploy(true), false);
});

test('a kiosk page stamps its last online fill for the worker; no other label, and no successful round, stamps', async () => {
    const KIOSK = 'k-' + 'k'.repeat(20);
    const tablet = precachePage({ active: KIOSK, walls: 1, fetchedAt: [1234] });
    await tablet.run();
    assert.deepEqual(JSON.parse(JSON.stringify(await tablet.win.bwClientPrecache.stamped)), { label: KIOSK, at: 1234, wall: 'w0' });
    assert.equal(tablet.state.get('bw-sw-state /__bw/kiosk-fresh'), JSON.stringify({ label: KIOSK, at: 1234, wall: 'w0' }));
    const two = precachePage({ active: KIOSK, walls: 2, fetchedAt: [1, 2] });
    await two.run();
    assert.equal((await two.win.bwClientPrecache.stamped).wall, null, 'two walls under the label: no wall of its own to open');

    for (const options of [{ active: ALICE, fetchedAt: [1234] }, { active: KIOSK, fetchedAt: [undefined] }, { active: KIOSK, degraded: true, fetchedAt: [1] }]) {
        const page = precachePage(options);
        await page.run();
        assert.equal(await page.win.bwClientPrecache.stamped, null, JSON.stringify(options));
        assert.equal(page.state.size, 0, JSON.stringify(options));
    }
});

test('storage that failed at first and works now (asset-retry.js) gets the precache after all', async () => {
    const ledger = { degraded: true };
    const page = precachePage();
    const { active, env } = page.win.bwAssetCache.state();
    page.win.bwAssetCache.state = () => ({ active, env: { ledger: Object.assign(env.ledger, ledger) } });
    assert.equal(await page.run(), 'skipped');

    ledger.degraded = false;
    page.win.listeners['bw:asset-cache-restarted']();
    await new Promise(resolve => setImmediate(resolve)); // no run() in between: that would start it itself
    assert.deepEqual(page.asked, ['sw-info', 'client-precache']);
    assert.equal(await page.run(), 'complete');
});
