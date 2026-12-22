// "Clear offline data" inside the client when the device refuses: the shared modules swallow a refused delete, so
// clear() asks the device what is left. Every failure here is the storage's own, never a faked answer of clear().
// Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { loadClient } from './fixtures/client-sandbox.mjs';
import { USER_A } from './fixtures/page-sandbox.mjs';
import { bodyCaches } from './fixtures/client-sandbox.mjs';
import { cacheNames, device } from './fixtures/client-device.mjs';

const CACHE = `bw-a1-${USER_A}-3d`;
const KEYS = { walls: ['partition', 'wallId'], assets: ['partition', 'key'], mine: ['partition', 'wallId'] };
const lock = () => ({ label: USER_A, since: Date.now() });

// The device's IndexedDB as asset-ledger.js calls it; `refuse` (a store's name) makes that store's deletes fail.
function disk() {
    const stores = { walls: new Map(), assets: new Map(), mine: new Map(), meta: new Map() };
    const id = key => [].concat(key).join('|');
    const idOf = (store, row) => (KEYS[store] ? id(KEYS[store].map(k => row[k])) : row.id);
    const backend = {
        kind: 'idb', refuse: null, stores,
        get: async (store, key) => structuredClone(stores[store].get(id(key))),
        put: async (store, row) => { stores[store].set(idOf(store, row), structuredClone(row)); },
        delete: async (store, key) => {
            if (backend.refuse === store) {
                throw new Error('UnknownError');
            }
            stores[store].delete(id(key));
        },
        all: async store => [...stores[store].values()].map(row => structuredClone(row)),
        clear: async store => { stores[store].clear(); },
        update: async (store, key, change) => {
            const next = change(structuredClone(stores[store].get(id(key))));
            if (next) {
                stores[store].set(idOf(store, next), structuredClone(next));
            }
            return next;
        },
    };
    return backend;
}

const opened = backend => loadClient().win.bwAssetLedger.create(backend);

function refuseCaches(caches) {
    const real = caches.delete;
    caches.delete = async () => { throw new Error('UnknownError'); };
    return () => { caches.delete = real; };
}

test('a cache the browser will not delete is a failed clear, and the next one works', async () => {
    const { client, caches } = await device(USER_A);
    const allow = refuseCaches(caches);

    assert.equal(await client.store.clear(), 'failed');
    assert.ok(cacheNames(caches).includes(CACHE));

    allow();
    assert.equal(await client.store.clear(), 'cleared');
    assert.ok(!cacheNames(caches).includes(CACHE));
});

test('on a locked device the locked label is asked too, and tried again though its lock is gone', async () => {
    const { client, caches, ledger } = await device('anon', { others: [USER_A], meta: { activePartition: null, locked: lock() } });
    const allow = refuseCaches(caches);

    assert.equal(await client.store.clear(), 'failed');
    assert.equal((await ledger.getMeta()).locked, null, 'nothing names the label any more but the clear itself');
    assert.equal(await client.store.clear(), 'failed');

    allow();
    assert.equal(await client.store.clear(), 'cleared');
    assert.ok(!cacheNames(caches).includes(CACHE));
});

for (const store of ['walls', 'assets', 'mine']) {
    test(`a row of ${store} the browser will not delete asks for a new page, whose start and clear finish it`, async () => {
        const backend = disk();
        const storage = new Map([['blocwerk-asset-identity', JSON.stringify({ activePartition: USER_A })]]);
        const { client, caches, ledger } = await device(USER_A, { ledger: opened(backend), storage });
        await ledger.putAsset({ partition: USER_A, key: 'a', bytes: 1 });
        await client.store.start();
        backend.refuse = store;

        assert.equal(await client.store.clear(), 'reopen');
        assert.equal(await client.store.clear(), 'reopen', 'this page stays on memory');
        assert.ok(backend.stores[store].size > 0, 'the rows are still on the device');

        backend.refuse = null;
        const next = loadClient({ storage, caches, ledger: opened(backend) });
        assert.equal(await next.store.clear(), 'cleared');
        for (const name of ['walls', 'assets', 'mine']) {
            assert.equal(backend.stores[name].size, 0, name);
        }
    });
}

test('a Server tab that fills again after `cleared`, and an empty cache, do not make a good clear look failed', async () => {
    const caches = bodyCaches();
    const { client } = await device(USER_A, { caches });
    const drop = caches.delete;
    caches.delete = async name => { const had = await drop(name); caches.stores.set(name, new Map()); return had; };
    const heard = [];
    client.win.bwAssetClear.announce = message => {
        heard.push(message.type);
        if (message.type === 'cleared') {
            caches.stores.set(CACHE, new Map([['again', new Response('x')]]));
        }
    };

    assert.equal(await client.store.clear(), 'cleared');
    assert.deepEqual(heard, ['clearing', 'cleared']);
    assert.equal(caches.stores.get(CACHE).size, 1);
});
