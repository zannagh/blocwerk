// A device whose session expired, for the tests of the 401 lock across pages without storage (asset-lock-*.test.mjs):
// Alice's walls are locked on its disk, and its IndexedDB fails when a test says so.
import assert from 'node:assert/strict';
import { fakeIndexedDB } from './fake-idb.mjs';
import { USER_A, USER_B, fakeCaches, loadPage } from './page-sandbox.mjs';
import { W1, W2, memberPage } from './asset-pages.mjs';
import { loadClient } from './client-sandbox.mjs';

const DB = 'blocwerk-assets';
const MARKER = '/__bw/locked';
const WORKER = '/__bw/partition';
const down = () => new Response('', { status: 503 });
// Nothing can be fetched again, so what is on the device afterwards was never deleted.
const unreachable = { [`/api/walls/${W1}/manifest`]: down, [`/api/walls/${W2}/manifest`]: down };

/**
 * One browser across page loads: its disk (`refuse`: IndexedDB does not open; `writesLeft`: it is lost after so many
 * writes), caches and localStorage.
 */
export function browser() {
    const idb = fakeIndexedDB();
    const it = { refuse: false, writesLeft: null, caches: fakeCaches(), storage: new Map(), cookie: null };
    // A connection that is lost at the write after `writesLeft` more, for reads too (null: never).
    const losing = db => {
        const begin = db.transaction;
        db.transaction = (names, mode) => {
            if (it.writesLeft !== null && (it.writesLeft < 0 || (mode === 'readwrite' && --it.writesLeft < 0))) {
                throw Object.assign(new Error('the database connection is closing'), { name: 'InvalidStateError' });
            }
            return begin(names, mode);
        };
        return db;
    };
    const indexedDB = {
        open: (name, version) => {
            if (!it.refuse) {
                const request = idb.open(name, version);
                let result;
                return Object.defineProperty(request, 'result', { get: () => result, set: db => { result = losing(db); } });
            }
            const request = {};
            setImmediate(() => { request.error = Object.assign(new Error('Connection to the server lost'), { name: 'UnknownError' }); request.onerror(); });
            return request;
        },
    };
    const quiet = { warn: () => undefined, log: () => undefined, error: () => undefined };
    // The worker: asked, it writes the label the server gives this browser's cookie (`it.cookie`).
    const swAsks = () => it.caches.open('bw-sw-state').then(cache => cache.put(WORKER, new Response(it.cookie))).catch(() => undefined);
    const shared = { degraded: true, indexedDB, console: quiet, caches: it.caches, storage: it.storage, swAsks };
    // `before(page)`: runs before the page starts.
    const boot = async (page, refuse, before) => {
        it.refuse = !!refuse;
        it.cookie = page.win.document.querySelector('meta[name="bw-partition"]').getAttribute('content');
        if (before) {
            before(page);
        }
        await page.boot();
        return page;
    };
    const person = (label, user) => ({ refuse, before, swLater } = {}) => boot(loadPage(Object.assign({
        swReply: 'none', swLater, label, user, path: '/', summary: { wallsWith3d: 0, walls: [W1, W2] }, routes: unreachable
    }, shared)), refuse, before);
    it.alice = person(USER_A, 'alice');
    it.bob = person(USER_B, 'bob');
    it.signedOut = ({ refuse, before, reason = 'expired' } = {}) => boot(loadPage(Object.assign({ swReply: 'none', label: 'anon', path: '/oauth-select', signOut: reason }, shared)), refuse, before);
    it.fill = () => boot(memberPage(Object.assign({ user: 'alice' }, shared)));
    it.held = label => ({
        walls: idb.rows(DB, 'walls').filter(w => w.partition === label).length,
        kept3d: idb.rows(DB, 'walls').filter(w => w.partition === label && w.keepOffline).length,
        caches: [...it.caches.stores.keys()].filter(name => name.startsWith(`bw-a1-${label}-`)).length,
    });
    it.meta = () => idb.rows(DB, 'meta')[0];
    it.mirror = () => JSON.parse(it.storage.get('blocwerk-asset-identity'));
    /** Runs `act` on a storage that is lost after `writes` more writes; it works again afterwards. */
    it.losing = async (writes, act) => {
        it.writesLeft = writes;
        await act();
        assert.ok(it.writesLeft < 0, 'it was lost');
        it.writesLeft = null;
    };
    /** Runs `act`; then the browser crashes and takes back everything it wrote into localStorage, and nothing else. */
    it.takenBack = async act => {
        const before = new Map(it.storage);
        await act();
        assert.notDeepEqual([...it.storage], [...before], 'something was written');
        it.storage.clear();
        before.forEach((value, key) => it.storage.set(key, value));
    };
    /** The offline client (/v/) on the same disk. */
    it.client = () => {
        it.refuse = false;
        const client = loadClient({ degraded: true, caches: it.caches, storage: it.storage });
        client.win.indexedDB = indexedDB;
        return client;
    };
    it.workerLabel = async () => { const found = it.caches.stores.get('bw-sw-state')?.get(WORKER); return found ? found.clone().text() : null; };
    it.marker = () => it.caches.stores.get('bw-sw-state')?.get(MARKER);
    return it;
}

export const NOTHING = { walls: 0, kept3d: 0, caches: 0 };

// Alice's device with both walls, one of them saved for offline use, after her session expired.
export async function lockedDevice() {
    const it = browser();
    const page = await it.fill();
    await (await page.ledger()).updateWall(USER_A, W1, row => Object.assign(row, { keepOffline: true, save3d: true }));
    const before = it.held(USER_A);
    assert.deepEqual([before.walls, before.kept3d], [2, 1]);
    assert.ok(before.caches > 0);
    await it.signedOut();
    assert.deepEqual(it.held(USER_A), before, 'locked, all of it kept');
    assert.equal(it.meta().locked.label, USER_A);
    return { it, before };
}

export async function unlocked(it, before) {
    assert.deepEqual(it.held(USER_A), before, 'all of it is still there');
    assert.deepEqual([it.meta().activePartition, it.meta().locked ?? null], [USER_A, null], 'and unlocked on disk');
    assert.equal(it.marker(), undefined, 'the worker serves it again');
}

// What must delete, always: each on pages without storage, then a start with storage.
export const REFUSED = { refuse: true };
export const deletes = {
    'a Clear': async it => { await (await it.signedOut(REFUSED)).win.bwAssetLock.clear(); },
    'a Clear, then the same user signs in': async it => { await (await it.signedOut(REFUSED)).win.bwAssetLock.clear(); await it.alice(REFUSED); },
    'a Clear, a sign-in, and the session expires again': async it => {
        await (await it.signedOut(REFUSED)).win.bwAssetLock.clear();
        await it.alice(REFUSED);
        await it.signedOut(REFUSED);
    },
    'the same user signs in, then clears in the settings': async it => { await (await it.alice(REFUSED)).win.bwAssetClear.clear(); },
    'the same user signs in, then signs out': async it => { await (await it.alice(REFUSED)).win.bwAssetWipe.signedOut(); },
    'the same user signs in and out, and in again': async it => { await (await it.alice(REFUSED)).win.bwAssetWipe.signedOut(); await it.alice(REFUSED); },
    'a forced sign-out after the sign-in': async it => { await it.alice(REFUSED); await it.signedOut({ refuse: true, reason: 'forced' }); },
    'another person': async it => { await it.bob(REFUSED); },
    'another person, then the same user': async it => { await it.bob(REFUSED); await it.alice(REFUSED); },
    'the same user, then another person': async it => { await it.alice(REFUSED); await it.bob(REFUSED); },
    'the same user, another person, the same user': async it => { await it.alice(REFUSED); await it.bob(REFUSED); await it.alice(REFUSED); },
};
