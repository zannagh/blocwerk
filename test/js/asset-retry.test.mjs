// A page whose storage failed at its start tries again (asset-retry.js): it says why in the console, opens IndexedDB
// again after a while or when the app comes back into view, and then runs its whole start on it: the wipes first, then
// the manifests and the fill (the client's precache: client-precache.test.mjs). Never while an upgrade waits for another tab, and
// never once another tab's sign-in or sign-out has moved the device on. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fakeIndexedDB } from './fixtures/fake-idb.mjs';
import { USER_A, USER_B, loadPage } from './fixtures/page-sandbox.mjs';
import { W1, memberPage, names, standardCaches } from './fixtures/asset-pages.mjs';

const DB = 'blocwerk-assets';
const MIRROR = 'blocwerk-asset-identity';

/** A browser whose IndexedDB refuses while `down`; it survives the page loads, as the localStorage does. */
function browser() {
    const idb = fakeIndexedDB();
    const it = { down: false, opens: 0, warnings: [], storage: new Map(), rows: store => idb.rows(DB, store), idb };
    it.console = { warn: line => it.warnings.push(line), log: () => undefined, error: () => undefined };
    it.indexedDB = {
        open: (name, version) => {
            it.opens++;
            if (!it.down) {
                return idb.open(name, version);
            }
            const request = {};
            setImmediate(() => { request.error = Object.assign(new Error('Connection to the server lost'), { name: 'UnknownError' }); request.onerror(); });
            return request;
        },
    };
    it.page = (more = {}) => memberPage(Object.assign({ degraded: true, user: 'alice', indexedDB: it.indexedDB, console: it.console, storage: it.storage }, more));
    return it;
}

const manifests = page => page.fetches.filter(f => f.path === `/api/walls/${W1}/manifest`).length;

// Boots without waiting for a retry: the first timer fires within the settle, so a test that counts starts turns it off.
async function bootDown(it, more) {
    it.down = true;
    const page = it.page(more);
    await page.boot();
    assert.equal(manifests(page), 0, 'nothing is read while the storage fails');
    return page;
}

test('a storage that works again gives the page its offline copy, and the console says why it was missing', async () => {
    const it = browser();
    const page = await bootDown(it);
    assert.match(it.warnings[0], /storage failed \(open\): UnknownError: Connection to the server lost/);

    it.down = false;
    await page.fireLong();

    assert.equal(manifests(page), 1);
    assert.equal((await page.ledger()).degraded, false);
    assert.deepEqual(it.rows('walls').map(w => [w.partition, w.wallId]).filter(([, wall]) => wall === W1), [[USER_A, W1]]);
    assert.ok(it.rows('assets').length > 0, 'filled too');
});

test('back in view it tries at once', async () => {
    const it = browser();
    const page = await bootDown(it);
    it.down = false;
    page.docEvent('visibilitychange');
    await page.settle();
    await page.settle();
    assert.equal(manifests(page), 1);
});

test('a few tries, then it stops asking', async () => {
    const it = browser();
    const page = await bootDown(it);
    for (let i = 0; i < 6; i++) {
        await page.fireLong();
    }
    assert.equal(it.opens, 1 + page.win.bwAssetRetry.DELAYS_MS.length);
});

test('a storage that fails later in the page is tried again as well', async () => {
    const it = browser();
    const page = it.page();
    await page.boot();
    assert.equal(manifests(page), 1);
    it.idb.closeAll(DB); // the browser drops the connection: every later call throws
    await page.cache.manifestChanged(W1);
    await page.settle();
    assert.ok(it.warnings.some(line => /storage failed/.test(line)));

    page.docEvent('visibilitychange');
    await page.settle();
    await page.settle();
    assert.equal((await page.ledger()).degraded, false);
    assert.ok(manifests(page) >= 2);
});

test('the second start does everything a start does, and announces a change once', async () => {
    const it = browser();
    const caches = standardCaches();
    await it.page({ caches }).boot();
    assert.ok(it.rows('walls').some(w => w.partition === USER_A));

    const cleared = [];
    const bob = await bootDown(it, { caches, label: USER_B, user: 'bob', deployDrafts: { clearAll: () => cleared.push(1) } });
    assert.equal(cleared.length, 1);
    it.down = false;
    await bob.fireLong();

    assert.deepEqual([...new Set(it.rows('walls').map(w => w.partition))], [USER_B]);
    assert.equal(it.rows('meta')[0].activePartition, USER_B);
    assert.ok(!names(caches).some(name => name.includes(USER_A)));
    assert.equal(cleared.length, 1, 'the drafts written since the page opened stay');
});

test('a page another tab has overtaken leaves the device alone', async () => {
    const it = browser();
    const alice = await bootDown(it);
    for (let i = 0; i < 3; i++) {
        await alice.fireLong(); // its timers are used up, so only the view below asks again
    }

    it.down = false;
    await it.page({ label: USER_B, user: 'bob' }).boot();
    alice.docEvent('visibilitychange');
    await alice.settle();
    await alice.settle();

    assert.equal(it.rows('meta')[0].activePartition, USER_B);
    assert.deepEqual([...new Set(it.rows('walls').map(w => w.partition))], [USER_B]);
    assert.equal(manifests(alice), 0);
});

test('a session that expired in another tab stays locked, not wiped by an older signed-out page', async () => {
    const it = browser();
    const older = await bootDown(it, { label: 'anon', user: '' });
    for (let i = 0; i < 3; i++) {
        await older.fireLong();
    }

    it.down = false;
    await it.page().boot();
    await it.page({ label: 'anon', user: '', signOut: 'expired' }).boot();
    assert.equal(it.rows('meta')[0].locked.label, USER_A);
    older.docEvent('visibilitychange');
    await older.settle();
    await older.settle();

    assert.equal(it.rows('meta')[0].locked.label, USER_A);
    assert.ok(it.rows('walls').some(w => w.partition === USER_A));
});

test('a page remembers what it wrote itself, not what another tab writes right after', async () => {
    const it = browser();
    it.down = true;
    const page = it.page();
    const other = JSON.stringify({ activePartition: USER_B, userTag: 'other' });
    page.win.bwAssetLock.sync = async () => { it.storage.set(MIRROR, other); }; // begin still waits for the worker here
    await page.boot();

    it.down = false;
    page.docEvent('visibilitychange');
    await page.settle();
    await page.settle();
    assert.equal(manifests(page), 0);
    assert.equal(it.storage.get(MIRROR), other);
});

test('while an upgrade waits for another tab nothing is tried', async () => {
    const it = browser();
    const page = it.page({ indexedDB: { open: () => { it.opens++; const r = {}; setImmediate(() => r.onblocked()); return r; } } });
    await page.boot();
    page.docEvent('visibilitychange');
    await page.fireLong();
    assert.equal(it.opens, 1);
    assert.equal(page.win.bwAssetLedger.upgradePending(), true);
});

test('a mirror that cannot be written goes, so no outdated one stays behind', async () => {
    const page = loadPage({ storage: new Map([[MIRROR, JSON.stringify({ activePartition: USER_B })]]) });
    page.win.localStorage.setItem = () => { throw new Error('QuotaExceededError'); };
    await page.boot();
    assert.equal(page.storage.has(MIRROR), false);
});
