// The offline client (/v/) on a device whose lock pages without storage unlocked or dropped (asset-lock-unlock.test.mjs):
// it follows the same rule as a Server page's start. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A } from './fixtures/page-sandbox.mjs';
import { NOTHING, REFUSED, deletes, lockedDevice, unlocked } from './fixtures/lock-device.mjs';

test('the client leaves a lock alone that nobody touched', async () => {
    const { it, before } = await lockedDevice();
    assert.equal((await it.client().store.snapshot()).state, 'locked');
    assert.deepEqual(it.held(USER_A), before);
});

test('after a sign-in without storage the client says locked and deletes nothing, until her next page', async () => {
    const { it, before } = await lockedDevice();
    await it.alice(REFUSED);
    const { state, walls } = await it.client().store.snapshot();
    assert.deepEqual([state, walls.length], ['locked', 0]);
    assert.deepEqual(it.held(USER_A), before);
    await it.alice();
    await unlocked(it, before);
    assert.equal((await it.client().store.snapshot()).walls.length, before.walls);
});

test('the storage is lost while the client catches up: the next start still unlocks', async () => {
    const { it, before } = await lockedDevice();
    await it.alice(REFUSED);
    await it.losing(0, () => it.client().store.snapshot());
    await it.alice();
    await unlocked(it, before);
});

for (const [what, act] of Object.entries(deletes)) {
    test(`${what}, without storage: the client shows none of it and deletes it`, async () => {
        const { it } = await lockedDevice();
        await act(it);
        const { partition, walls } = await it.client().store.snapshot();
        assert.deepEqual([walls.length, it.held(USER_A)], [0, NOTHING], `under ${partition}`);
        assert.equal((it.meta().locked || {}).label ?? null, null);
    });
}
