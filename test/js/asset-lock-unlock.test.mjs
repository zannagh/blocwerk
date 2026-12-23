// A session expired, the partition is locked on disk, and the same user signs in again on a page whose storage fails
// (WebKit loses IndexedDB for a moment): the unlock reaches only the identity mirror. The next start with storage must
// unlock, not take the mirror's missing lock for a Clear and delete what the lock kept. A real Clear, a sign-out and another
// person still delete everything, in whatever order they come. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fakeIndexedDB } from './fixtures/fake-idb.mjs';
import { USER_A, USER_B, fakeCaches, loadPage } from './fixtures/page-sandbox.mjs';
import { W1, W2, memberPage } from './fixtures/asset-pages.mjs';

const DB = 'blocwerk-assets';
const MARKER = '/__bw/locked';
const down = () => new Response('', { status: 503 });
// Nothing can be fetched again, so what is on the device afterwards was never deleted.
const unreachable = { [`/api/walls/${W1}/manifest`]: down, [`/api/walls/${W2}/manifest`]: down };

/** One browser across page loads: its disk (`refuse`: IndexedDB fails), caches and localStorage. */
function browser() {
    const idb = fakeIndexedDB();
    const it = { refuse: false, caches: fakeCaches(), storage: new Map() };
    const indexedDB = {
        open: (name, version) => {
            if (!it.refuse) {
                return idb.open(name, version);
            }
            const request = {};
            setImmediate(() => { request.error = Object.assign(new Error('Connection to the server lost'), { name: 'UnknownError' }); request.onerror(); });
            return request;
        },
    };
    const quiet = { warn: () => undefined, log: () => undefined, error: () => undefined };
    const shared = { degraded: true, indexedDB, console: quiet, caches: it.caches, storage: it.storage };
    const boot = async (page, refuse) => {
        it.refuse = !!refuse;
        await page.boot();
        return page;
    };
    const person = (label, user) => ({ refuse } = {}) => boot(loadPage(Object.assign({
        swReply: 'none', label, user, path: '/', summary: { wallsWith3d: 0, walls: [W1, W2] }, routes: unreachable
    }, shared)), refuse);
    it.alice = person(USER_A, 'alice');
    it.bob = person(USER_B, 'bob');
    it.signedOut = ({ refuse, reason = 'expired' } = {}) => boot(loadPage(Object.assign({ swReply: 'none', label: 'anon', path: '/oauth-select', signOut: reason }, shared)), refuse);
    it.fill = () => boot(memberPage(Object.assign({ user: 'alice' }, shared)));
    it.held = label => ({
        walls: idb.rows(DB, 'walls').filter(w => w.partition === label).length,
        kept3d: idb.rows(DB, 'walls').filter(w => w.partition === label && w.keepOffline).length,
        caches: [...it.caches.stores.keys()].filter(name => name.startsWith(`bw-a1-${label}-`)).length,
    });
    it.meta = () => idb.rows(DB, 'meta')[0];
    it.marker = () => it.caches.stores.get('bw-sw-state')?.get(MARKER);
    return it;
}

const NOTHING = { walls: 0, kept3d: 0, caches: 0 };

// Alice's device with both walls, one of them saved for offline use, after her session expired.
async function lockedDevice() {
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

async function unlocked(it, before) {
    assert.deepEqual(it.held(USER_A), before, 'all of it is still there');
    assert.deepEqual([it.meta().activePartition, it.meta().locked ?? null], [USER_A, null], 'and unlocked on disk');
    assert.equal(it.marker(), undefined, 'the worker serves it again');
}

test('signed in again while the storage fails: the next page unlocks, and nothing is deleted', async () => {
    const { it, before } = await lockedDevice();
    await it.alice({ refuse: true });
    await it.alice();
    await unlocked(it, before);
});

test('signed in again while the storage fails, and it works again on the same page', async () => {
    const { it, before } = await lockedDevice();
    const page = await it.alice({ refuse: true });
    it.refuse = false;
    await page.fireLong();
    await unlocked(it, before);
});

test('several pages without storage in between change nothing', async () => {
    const { it, before } = await lockedDevice();
    await it.alice({ refuse: true });
    await it.alice({ refuse: true });
    await it.alice();
    await unlocked(it, before);
});

test('the worker\'s marker goes too when it could not be deleted while the storage failed', async () => {
    const { it, before } = await lockedDevice();
    it.caches.failOpen = true;
    await it.alice({ refuse: true });
    it.caches.failOpen = false;
    assert.ok(it.marker(), 'still there');
    await it.alice();
    await unlocked(it, before);
});

// What must delete, always: each on pages without storage, then a start with storage.
const REFUSED = { refuse: true };
const deletes = {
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
for (const [what, act] of Object.entries(deletes)) {
    test(`${what}, without storage: the next start deletes it all`, async () => {
        for (const next of ['alice', 'bob', 'signedOut']) {
            const { it } = await lockedDevice();
            await act(it);
            await it[next]();
            assert.deepEqual(it.held(USER_A), NOTHING, `the next start is ${next}'s`);
            assert.equal((it.meta().locked || {}).label ?? null, null, `no lock is left (${next})`);
        }
    });
}

test('after an unlock without storage, another person or a sign-out as the next start deletes it', async () => {
    for (const next of [it => it.bob(), it => it.signedOut({ reason: 'signed-out' }), it => it.signedOut({ reason: 'gone' })]) {
        const { it } = await lockedDevice();
        await it.alice(REFUSED);
        await next(it);
        assert.deepEqual(it.held(USER_A), NOTHING);
    }
});

test('after an unlock without storage, a session that expires again locks it again', async () => {
    const { it, before } = await lockedDevice();
    await it.alice(REFUSED);
    await it.signedOut();
    assert.deepEqual(it.held(USER_A), before);
    assert.deepEqual([it.meta().activePartition, it.meta().locked.label], ['anon', USER_A]);
    assert.ok(it.marker(), 'the worker refuses it');
});

test('a mirror that does not say why the lock is gone deletes, as before', async () => {
    const { it } = await lockedDevice();
    it.storage.set('blocwerk-asset-identity', JSON.stringify({ activePartition: USER_A, userTag: 'x', locked: null }));
    await it.alice();
    assert.deepEqual(it.held(USER_A), NOTHING);
});
