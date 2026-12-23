// A session expired, the partition is locked on disk, and the same user signs in again on a page whose storage fails
// (WebKit loses IndexedDB for a moment): the unlock reaches only the identity mirror. The next start with storage must
// unlock, not take the mirror's missing lock for a Clear and delete what the lock kept. A real Clear, a sign-out and another
// person still delete everything, in whatever order they come. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A, USER_B } from './fixtures/page-sandbox.mjs';
import { NOTHING, REFUSED, browser, deletes, lockedDevice, unlocked } from './fixtures/lock-device.mjs';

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

test('another person without storage, when nothing was locked: the same user finds nothing afterwards', async () => {
    const it = browser();
    await it.fill();
    assert.equal(it.held(USER_A).walls, 2);
    await it.bob(REFUSED);
    await it.alice();
    assert.deepEqual(it.held(USER_A), NOTHING);
});

test('what is owed stays through every page without storage, for several people, and goes with the next start', async () => {
    const { it } = await lockedDevice();
    await it.bob(REFUSED);
    assert.equal(it.mirror().cleared, USER_A, 'one label is a string, as an older client reads it');
    await it.alice(REFUSED);
    assert.deepEqual(it.mirror().cleared, [USER_A, USER_B]);
    assert.equal(it.mirror().unlocked, null, 'an owed delete is no unlock');
    await it.alice();
    assert.deepEqual([it.mirror().cleared, it.mirror().unlocked], [null, null]);
});

test('no page notes an unlock of what is owed, and a mark beside another active label keeps nothing', async () => {
    const { it } = await lockedDevice();
    await deletes['a Clear, a sign-in, and the session expires again'](it);
    await it.alice(REFUSED);
    assert.deepEqual([it.mirror().cleared, it.mirror().unlocked], [USER_A, null]);

    const { it: other } = await lockedDevice();
    other.storage.set('blocwerk-asset-identity', JSON.stringify({ activePartition: null, locked: null, unlocked: USER_A }));
    await other.alice();
    assert.deepEqual(other.held(USER_A), NOTHING);
});

test('a 401 on a page without storage: `expired` locks again, anything else owes the delete', async () => {
    for (const [reason, kept] of [['expired', true], ['forced', false]]) {
        const { it, before } = await lockedDevice();
        const page = await it.alice(REFUSED);
        await page.win.bwAssetLock.refused(page.cache.state(), { status: 401, headers: { get: () => reason } });
        assert.equal(it.mirror().unlocked, null);
        await it.alice();
        assert.deepEqual(it.held(USER_A), kept ? before : NOTHING, reason);
    }
});
