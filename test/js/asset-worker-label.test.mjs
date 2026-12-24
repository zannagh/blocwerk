// The worker's last label from the server as the second witness of whose copy it is (asset-mirror.js): where nothing was
// locked, a sign-out whose note is lost leaves ledger and mirror agreeing on the person who left. The offline client then
// says "locked", shows nothing and deletes nothing. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A, USER_B, loadPage } from './fixtures/page-sandbox.mjs';
import { W1 } from './fixtures/asset-pages.mjs';
import { REFUSED, browser } from './fixtures/lock-device.mjs';
import { TOKEN, device } from './fixtures/client-device.mjs';
import { device3d } from './fixtures/client-3d-device.mjs';

const never = () => new Promise(() => undefined);
const moment = () => new Promise(resolve => setTimeout(resolve, 150));
const hangOpen = page => { page.win.bwAssetLedger.open = never; };
const shown = async it => { const { state, walls } = await it.client().store.snapshot(); return [state, walls.length]; };

async function filled() {
    const it = browser();
    await it.fill();
    assert.deepEqual([await it.workerLabel(), ...(await shown(it))], [USER_A, 'ready', 2]);
    return it;
}

test('the signed-out page has the worker ask even when IndexedDB hangs and its note is lost: locked, nothing deleted', async () => {
    const it = await filled();
    const page = await it.alice(REFUSED);
    hangOpen(page);
    it.cookie = 'anon';
    await it.takenBack(async () => { page.win.bwAssetWipe.signedOut(); await moment(); });
    assert.equal(await it.workerLabel(), 'anon');
    assert.deepEqual(await shown(it), ['locked', 0]);
    assert.equal(it.held(USER_A).walls, 2);
    await it.alice();
    assert.deepEqual(await shown(it), ['ready', 2], 'one page of hers opens it again');
});

test('the tap on "Sign out" takes the worker\'s label away, and nothing writes it back while the cookie is still hers', async () => {
    for (const before of [hangOpen, () => undefined]) {
        const it = await filled();
        const page = await it.alice();
        before(page);
        const link = { href: 'https://blocwerk.test/account/logout', getAttribute: () => '/account/logout' };
        await it.takenBack(async () => {
            page.docEvent('click', { target: { closest: () => link }, preventDefault: () => undefined });
            await moment();
        });
        assert.equal(await it.workerLabel(), null);
        assert.equal((await shown(it))[1], 0);
        await it.alice();
        assert.equal(await it.workerLabel(), USER_A, 'she never left: the next page has the worker ask');
    }
});

test('an expired page and another person\'s, IndexedDB hangs and the note is lost: the worker asks, and nothing is shown', async () => {
    for (const visit of ['signedOut', 'bob']) {
        const it = await filled();
        const { storage } = it;
        const before = new Map(storage);
        it[visit]({ before: hangOpen });
        await moment();
        storage.clear();
        before.forEach((value, key) => storage.set(key, value));
        assert.deepEqual(await shown(it), ['locked', 0], visit);
    }
});

for (const reason of ['expired', 'forced']) {
    test(`her open page is refused (401 ${reason}), closed while its ledger hangs, and the note is lost: nothing is shown`, async () => {
        for (const call of ['getMeta', 'setMeta']) {
            const it = await filled();
            const page = await it.alice();
            const before = new Map(it.storage);
            const state = page.cache.state();
            state.env = { ...state.env, ledger: Object.assign(Object.create(state.env.ledger), { [call]: never }) };
            it.cookie = 'anon';
            page.win.bwAssetLock.refused(state, { status: 401, headers: { get: () => reason } });
            await moment();
            it.storage.clear();
            before.forEach((value, key) => it.storage.set(key, value));
            assert.equal(await it.workerLabel(), 'anon', `${call} hangs`);
            assert.deepEqual(await shown(it), ['locked', 0], `${call} hangs`);
            assert.equal(it.held(USER_A).walls, 2, 'nothing is deleted');
        }
    });
}

test('a page whose label the worker knows does not ask, one of another label asks once, and one without a label of its own never', async () => {
    const it = await filled();
    const asked = page => page.posted.filter(m => m.type === 'sw-refresh-partition').length;
    assert.equal(asked(await it.alice()), 0);
    await (await it.caches.open('bw-sw-state')).put('/__bw/partition', new Response('anon'));
    assert.equal(asked(await it.alice()), 1);
    for (const label of ['none', 'unknown', 'offline']) {
        const page = loadPage({ swReply: 'none', label, caches: it.caches });
        page.win.bwAssetSession.arriving(page.win);
        await moment();
        assert.equal(asked(page), 0, label);
    }
});

test('a first visit: the page asks once when the worker takes it over, and the offline client then shows the copy', async () => {
    const it = await filled();
    (await it.caches.open('bw-sw-state')).delete('/__bw/partition');
    const page = await it.alice({ swLater: true });
    const asked = () => page.posted.filter(m => m.type === 'sw-refresh-partition').length;
    await moment();
    assert.deepEqual([asked(), ...(await shown(it))], [0, 'locked', 0], 'nobody is there to ask');
    page.takeOver();
    page.takeOver();
    await moment();
    assert.deepEqual([asked(), await it.workerLabel(), ...(await shown(it))], [1, USER_A, 'ready', 2]);
});

test('a first visit that ends with a tap on "Sign out": the worker that comes then is not asked', async () => {
    const it = await filled();
    (await it.caches.open('bw-sw-state')).delete('/__bw/partition');
    const page = await it.alice({ swLater: true });
    const link = { href: 'https://blocwerk.test/account/logout', getAttribute: () => '/account/logout' };
    page.docEvent('click', { target: { closest: () => link }, preventDefault: () => undefined });
    page.takeOver();
    await moment();
    assert.equal(page.posted.filter(m => m.type === 'sw-refresh-partition').length, 0);
    assert.equal(await it.workerLabel(), null);
});

for (const [what, workerLabel] of [['anonymous', 'anon'], ['another person', USER_B], ['none', 'none'], ['not known', null]]) {
    test(`the worker's label is ${what}: locked, no document is read, and Clear removes all of it`, async () => {
        const { client, ledger } = await device(USER_A, { workerLabel });
        assert.equal((await client.store.snapshot()).state, 'locked');
        assert.equal(await client.store.docs(USER_A, W1), null);
        assert.equal((await ledger.wallsOf(USER_A)).length, 2, 'nothing is deleted');
        assert.equal(await client.store.clear(), 'cleared');
        assert.equal((await ledger.wallsOf(USER_A)).length, 0);
        assert.equal((await client.store.snapshot()).state, 'empty', 'nothing is left to sign in for');
    });
}

test('a label that cannot be read is no confirmation', async () => {
    const { client, caches } = await device(USER_A);
    const open = caches.open;
    caches.open = async name => { if (name === 'bw-sw-state') { throw new Error('UnknownError'); } return open(name); };
    assert.equal((await client.store.snapshot()).state, 'locked');
});

test('a share link asks for no confirmation', async () => {
    const { client } = await device('anon', { path: `/v/walls/${W1}/shared/${TOKEN}`, workerLabel: null });
    assert.equal((await client.store.snapshot()).state, 'ready');
    assert.ok(await client.store.docs('anon', W1));
});

test('the 3D view opens for the label the worker confirms, and for no other', async () => {
    const state = async workerLabel => { const { three } = await device3d(USER_A, { workerLabel }); return JSON.stringify(await three.status(USER_A, W1)); };
    assert.match(await state(USER_A), /"ready"|true/);
    assert.notEqual(await state('anon'), await state(USER_A));
    assert.equal(await state('anon'), await state(null));
});
