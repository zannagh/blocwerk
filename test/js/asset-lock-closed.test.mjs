// A page that is closed while the storage hangs (the 401 lock, asset-lock-unlock.test.mjs): what must delete is noted
// before the first wait, so the next thing opened deletes it, the offline client included. Every device here starts with
// Alice's walls locked on disk and Alice signed in again on a page without storage, so its mirror says "keep".
// Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A } from './fixtures/page-sandbox.mjs';
import { NOTHING, REFUSED, browser, lockedDevice, unlocked } from './fixtures/lock-device.mjs';

const never = () => new Promise(() => undefined);
const moment = () => new Promise(resolve => setTimeout(resolve, 150));
const hangOpen = page => { page.win.bwAssetLedger.open = never; };
const answer = reason => ({ status: 401, headers: { get: () => reason } });

// Runs `act` without waiting for it while the browser's caches hang, and closes the page.
async function closedHalfWay(it, act) {
    const { keys, delete: remove } = it.caches;
    Object.assign(it.caches, { keys: never, delete: never });
    act();
    await moment();
    Object.assign(it.caches, { keys, delete: remove });
}

const events = {
    'a sign-out, IndexedDB does not open': async (it, page) => { hangOpen(page); page.win.bwAssetWipe.signedOut(); await moment(); },
    'a tap on "Sign out", IndexedDB does not open': async (it, page) => {
        hangOpen(page);
        const link = { href: 'https://blocwerk.test/account/logout', getAttribute: () => '/account/logout' };
        page.docEvent('click', { target: { closest: () => link }, preventDefault: () => undefined });
        await moment();
    },
    'a sign-out, the caches hang': (it, page) => closedHalfWay(it, () => page.win.bwAssetWipe.signedOut()),
    'a Clear in the settings': (it, page) => closedHalfWay(it, () => page.win.bwAssetClear.clear()),
    'a forced 401': (it, page) => closedHalfWay(it, () => page.win.bwAssetLock.refused(page.cache.state(), answer('forced'))),
    'another person\'s page': it => closedHalfWay(it, () => it.bob(REFUSED)),
    'another person\'s page, with storage': it => closedHalfWay(it, () => it.bob()),
    'another person\'s page, IndexedDB does not open': async it => { it.bob({ before: hangOpen }); await moment(); },
    'a page after a forced sign-out, IndexedDB does not open': async it => { it.signedOut({ reason: 'forced', before: hangOpen }); await moment(); },
};

for (const [what, act] of Object.entries(events)) {
    test(`${what}, and the page is closed: the offline client shows none of it, and it goes`, async () => {
        const { it } = await lockedDevice();
        await act(it, await it.alice(REFUSED));
        const { walls } = await it.client().store.snapshot();
        assert.deepEqual([walls.length, it.held(USER_A)], [0, NOTHING]);
    });

    test(`${what}, and the page is closed: the same person's next page finds nothing`, async () => {
        const { it } = await lockedDevice();
        await act(it, await it.alice(REFUSED));
        await it.alice();
        assert.deepEqual(it.held(USER_A), NOTHING);
        assert.equal(it.mirror().cleared, null, 'nothing is owed any more');
    });
}

test('a sign-out on a device where nothing was ever locked, IndexedDB does not open: it goes too', async () => {
    const it = browser();
    const page = await it.fill();
    hangOpen(page);
    page.win.bwAssetWipe.signedOut();
    await moment();
    const { walls } = await it.client().store.snapshot();
    assert.deepEqual([walls.length, it.held(USER_A)], [0, NOTHING]);
});

test('the same person\'s page, or one that says `expired`, closed half way: nothing is deleted', async () => {
    for (const visit of ['alice', 'signedOut']) {
        const { it, before } = await lockedDevice();
        await it.alice(REFUSED);
        it[visit]({ before: hangOpen });
        await moment();
        await closedHalfWay(it, () => it[visit](REFUSED));
        await it.alice();
        await unlocked(it, before);
    }
});

test('an offline client that is open shows nothing of what another tab without storage cleared', async () => {
    const { it } = await lockedDevice();
    await it.alice();
    const { store } = it.client();
    const { walls } = await store.snapshot();
    assert.ok(walls.length > 0);
    await (await it.alice(REFUSED)).win.bwAssetClear.clear();
    it.refuse = false;
    const after = await store.snapshot();
    assert.deepEqual([after.state, after.walls.length], ['empty', 0]);
    assert.equal(await store.docs(USER_A, walls[0].wallId), null);
});
