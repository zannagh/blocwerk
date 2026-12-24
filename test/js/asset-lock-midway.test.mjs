// The storage is lost in the middle of a start or a sign-out (the 401 lock, asset-lock-unlock.test.mjs): after any number
// of writes the next start still keeps what a sign-in unlocked, and deletes what another person or a sign-out had to.
// Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A } from './fixtures/page-sandbox.mjs';
import { NOTHING, lockedDevice, unlocked } from './fixtures/lock-device.mjs';

for (const writes of [0, 1, 2, 3]) {
    test(`lost after ${writes} writes of the sign-in's start: nothing is deleted`, async () => {
        const { it, before } = await lockedDevice();
        await it.losing(writes, () => it.alice());
        await it.alice();
        await unlocked(it, before);
    });

    test(`lost after ${writes} writes of another person's start: the next start deletes it all`, async () => {
        for (const next of ['alice', 'bob', 'signedOut']) {
            const { it } = await lockedDevice();
            await it.losing(writes, () => it.bob());
            await it[next]();
            assert.deepEqual(it.held(USER_A), NOTHING, `the next start is ${next}'s`);
        }
    });

    test(`lost after ${writes} writes of a sign-out: the next start deletes it all`, async () => {
        const { it, before } = await lockedDevice();
        const page = await it.alice();
        assert.deepEqual(it.held(USER_A), before);
        await it.losing(writes, () => page.win.bwAssetWipe.signedOut());
        await it.alice();
        assert.deepEqual(it.held(USER_A), NOTHING);
        assert.equal(it.mirror().cleared, null, 'nothing is owed any more');
    });
}

test('a sign-out whose page leaves before the deletes: the next start deletes it all', async () => {
    const { it } = await lockedDevice();
    const page = await it.alice();
    (await page.ledger()).deleteAllExcept = () => new Promise(() => undefined);
    it.caches.keys = async () => []; // it did not get to the caches either
    page.win.bwAssetWipe.signedOut();
    await page.settle();
    delete it.caches.keys;
    it.caches.keys = async () => [...it.caches.stores.keys()];
    await it.alice();
    assert.deepEqual(it.held(USER_A), NOTHING);
});
