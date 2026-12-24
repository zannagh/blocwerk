// The offline view checks whose copy it is (asset-session.js checkOwner): the ledger and the identity mirror must name the
// same label. And two clears running beside each other in one page. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A, USER_B } from './fixtures/page-sandbox.mjs';
import { cacheNames, device, same } from './fixtures/client-device.mjs';

const mirror = value => new Map([['blocwerk-asset-identity', JSON.stringify(value)]]);

for (const [what, named] of [['another label', USER_B], ['no label', null], ['a share link', 'anon']]) {
    test(`a mirror naming ${what} shows nothing, and the ledger's partition goes`, async () => {
        const { client, ledger, caches } = await device(USER_A, { storage: mirror({ activePartition: named }) });
        const snap = await client.store.snapshot();
        assert.equal(snap.state, 'empty');
        same(snap.walls, []);
        same(await ledger.wallsOf(USER_A), []);
        same(await ledger.mineOf(USER_A), []);
        assert.ok(!cacheNames(caches).some(name => name.includes(USER_A)));
    });
}

test('the check holds whatever the caches answer', async () => {
    const { client, caches } = await device(USER_A, { storage: mirror({ activePartition: USER_B }) });
    caches.delete = async () => { throw new Error('UnknownError'); };
    assert.equal((await client.store.snapshot()).state, 'empty');
    assert.equal(await client.store.docs(USER_A, '11111111-1111-1111-1111-111111111111'), null);
});

test('a change while the view is open counts from the next look', async () => {
    const storage = mirror({ activePartition: USER_A });
    const { client } = await device(USER_A, { storage });
    assert.equal((await client.store.snapshot()).state, 'ready');
    storage.set('blocwerk-asset-identity', JSON.stringify({ activePartition: USER_B }));
    assert.equal((await client.store.snapshot()).state, 'empty');
});

test('a page starting in another tab, between its two writes, loses nothing', async () => {
    const storage = mirror({ activePartition: USER_B });
    const { client, ledger } = await device(USER_A, { storage });
    const real = ledger.getMeta;
    let looks = 0;
    ledger.getMeta = async () => { // the second write comes right after the first look
        const meta = await real.call(ledger);
        looks++;
        setImmediate(() => storage.set('blocwerk-asset-identity', JSON.stringify({ activePartition: USER_A })));
        return meta;
    };

    assert.equal((await client.store.snapshot()).state, 'ready');
    assert.ok(looks > 1);
    assert.equal((await real.call(ledger)).activePartition, USER_A);
    assert.equal((await ledger.wallsOf(USER_A)).length, 2);
});

test('the same label, or a mirror that names none at all, shows the copy', async () => {
    for (const storage of [mirror({ activePartition: USER_A }), mirror({}), new Map()]) {
        const { client, ledger } = await device(USER_A, { storage });
        assert.equal((await client.store.snapshot()).state, 'ready');
        assert.equal((await ledger.wallsOf(USER_A)).length, 2);
    }
});

test('a label only the mirror holds locked is locked and kept for its owner', async () => {
    const lock = { label: USER_A, since: Date.now() };
    const { client, ledger } = await device(USER_A, { storage: mirror({ activePartition: 'anon', locked: lock }) });
    assert.equal((await client.store.snapshot()).state, 'locked');
    assert.equal((await ledger.wallsOf(USER_A)).length, 2);
    same((await ledger.getMeta()).locked, lock);
});

test('two clears side by side: the first to end does not take the list from the second', async () => {
    const { client, caches } = await device(USER_A);
    const real = caches.delete;
    let deletes = 0;
    const begun = new Promise(resolve => { caches.delete = async name => { if (++deletes === 2) { resolve(); } return real(name); }; });
    const first = client.store.clear();
    await begun; // the first has deleted its caches; the second's deletes are refused once the first has ended
    caches.delete = async () => { await first; throw new Error('UnknownError'); };
    const second = client.store.clear();

    assert.equal(await first, 'cleared');
    await caches.putText(`bw-a1-${USER_A}-3d`, 'https://blocwerk.test/__bw/x', 'x');
    assert.equal(await second, 'failed');
});
