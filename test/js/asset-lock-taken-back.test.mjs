// WebKit's crash can take back what a page wrote last into localStorage (seen in CI, 23 Dec 2026), so the disk and the
// identity mirror contradict each other. The rule: a delete that was asked for wins; where the notes are missing or older
// than the disk's, the copy is neither shown nor deleted but stays locked, until the same person signs in or somebody
// clears it. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A } from './fixtures/page-sandbox.mjs';
import { NOTHING, REFUSED, browser, lockedDevice, unlocked } from './fixtures/lock-device.mjs';

// Alice's walls are locked on disk, and the mirror still says that she is signed in and nothing is locked.
async function lockTakenBack() {
    const it = browser();
    await it.fill();
    const before = it.held(USER_A);
    assert.equal(before.walls, 2);
    await it.takenBack(() => it.signedOut());
    assert.equal(it.meta().locked.label, USER_A);
    assert.equal(it.mirror().locked, null);
    return { it, before };
}

// Locked on disk, Alice signed in again without storage and signed out, and the note of the sign-out is gone.
async function signOutTakenBack() {
    const { it, before } = await lockedDevice();
    const page = await it.alice(REFUSED);
    await it.takenBack(() => page.win.bwAssetWipe.signedOut());
    return { it, before };
}

const stillLocked = (it, before) => {
    assert.equal(it.held(USER_A).walls, before.walls, 'not deleted');
    assert.equal(it.meta().locked.label, USER_A, 'and still locked');
};

test('the lock\'s note is taken back: another page that says `expired` keeps the lock', async () => {
    const { it, before } = await lockTakenBack();
    await it.signedOut();
    assert.deepEqual(it.held(USER_A), before);
    stillLocked(it, before);
});

test('the lock\'s note is taken back: the same person signs in and has everything', async () => {
    const { it, before } = await lockTakenBack();
    await it.alice();
    await unlocked(it, before);
});

test('the lock\'s note is taken back: the offline view says locked, and deletes nothing', async () => {
    const { it, before } = await lockTakenBack();
    const { state, walls } = await it.client().store.snapshot();
    assert.deepEqual([state, walls.length], ['locked', 0]);
    stillLocked(it, before);
    await it.alice();
    await unlocked(it, before);
});

test('the note of a sign-out is taken back: the offline view shows none of it', async () => {
    const { it, before } = await signOutTakenBack();
    const { state, walls } = await it.client().store.snapshot();
    assert.deepEqual([state, walls.length], ['locked', 0]);
    stillLocked(it, before);
});

// Known, as in the releases before: disk and mirror agree that Alice is signed in. Item 80 cures it.
test('the note of a sign-out is taken back, and nothing was ever locked: the offline view shows none of it', { todo: 'item 80' }, async () => {
    const it = browser();
    await it.fill();
    await it.takenBack(async () => (await it.alice(REFUSED)).win.bwAssetWipe.signedOut());
    const { walls } = await it.client().store.snapshot();
    assert.equal(walls.length, 0);
});

for (const [what, device] of Object.entries({ 'the lock\'s note': lockTakenBack, 'the note of a sign-out': signOutTakenBack })) {
    test(`${what} is taken back: another person, a sign-out or a Clear deletes it`, async () => {
        const events = [
            it => it.bob(),
            it => it.signedOut({ reason: 'signed-out' }),
            it => it.signedOut({ reason: 'forced' }),
            async it => { await it.client().store.clear(); },
        ];
        for (const act of events) {
            const { it } = await device();
            await act(it);
            assert.deepEqual(it.held(USER_A), NOTHING, String(act));
        }
    });
}

test('the locked person signed in without storage: her next page keeps the drafts, anybody else\'s clears them', async () => {
    for (const [next, announced] of [['alice', 0], ['bob', 1], ['signedOut', 1]]) {
        const { it } = await lockedDevice();
        await it.alice(REFUSED);
        let told = 0;
        await it[next]({ before: page => { page.win.bwDeployDrafts = { clearAll: () => { told++; } }; } });
        assert.equal(told, announced, next);
    }
});

test('the worker refuses the label again when the lock stands after a page without storage', async () => {
    for (const next of [it => it.signedOut(), it => it.client().store.snapshot()]) {
        const { it } = await lockedDevice();
        await it.alice(REFUSED);
        assert.equal(it.marker(), undefined);
        await next(it);
        assert.ok(it.marker());
    }
});

test('a page that gives the marker back just after the lock was unlocked in another tab takes it away again', async () => {
    const { it, before } = await lockedDevice();
    const { locked } = it.meta();
    const late = await it.signedOut();
    await it.alice();
    await late.win.bwAssetLock.sync(locked, false);
    await unlocked(it, before);
});

test('a note of the release before, `locked: null` without a mark, is a Clear, also after pages without storage', async () => {
    const old = JSON.stringify({ activePartition: 'anon', userTag: '', locked: null, kiosk: false });
    for (const between of [async () => undefined, it => it.signedOut(REFUSED), it => it.alice(REFUSED)]) {
        for (const next of [it => it.alice(), it => it.signedOut(), it => it.client().store.snapshot()]) {
            const { it } = await lockedDevice();
            it.storage.set('blocwerk-asset-identity', old);
            await between(it);
            await next(it);
            assert.deepEqual(it.held(USER_A), NOTHING);
        }
    }
});
