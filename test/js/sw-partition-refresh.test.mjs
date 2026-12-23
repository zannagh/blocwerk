// The worker's answer to `sw-refresh-partition` (sw-asset-cache.js, service-worker.js): run by `node --test test/js/`.
// The page waits for `partition-refreshed` so a page whose worker served another identity can fill at once.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { loadWorker, response } from './fixtures/sw-sandbox.mjs';

const ALICE = 'u-' + 'a'.repeat(20);
const BOB = 'u-' + 'b'.repeat(20);
const PARTITION = '/api/me/cache-partition';

function refresh(worker) {
    const sent = [];
    let pending;
    worker.listeners.message({
        data: { proto: 1, type: 'sw-refresh-partition' }, ports: [{ postMessage: m => sent.push(m) }],
        source: { id: 'tab-1' }, waitUntil: p => { pending = p; }
    });
    return pending.then(() => sent);
}

test('a refresh is answered with partition-refreshed and the label the worker now serves', async () => {
    let label = ALICE;
    const worker = loadWorker({ routes: { [PARTITION]: () => response(200, JSON.stringify({ partition: label }), { 'content-type': 'application/json' }) } });
    assert.deepEqual((await refresh(worker)).map(m => ({ ...m })), [{ proto: 1, type: 'partition-refreshed', partition: ALICE }]);
    label = BOB;
    assert.deepEqual((await refresh(worker)).map(m => ({ ...m })), [{ proto: 1, type: 'partition-refreshed', partition: BOB }]);
});

test('an unreachable server still gets an answer: the label the worker keeps serving', async () => {
    const worker = loadWorker({ routes: { [PARTITION]: () => { throw new TypeError('Failed to fetch'); } } });
    const [reply] = await refresh(worker);
    assert.equal(reply.type, 'partition-refreshed');
    assert.notEqual(reply.partition, BOB);
});

// Disk and memory differ after a write that failed: the refresh writes, although the worker learns nothing new.
test('a refresh writes the label again when the disk has another one or none', async () => {
    for (const onDisk of [BOB, null]) {
        const worker = loadWorker({ routes: { [PARTITION]: () => response(200, JSON.stringify({ partition: ALICE }), { 'content-type': 'application/json' }) } });
        await refresh(worker);
        const state = worker.stored.get('bw-sw-state');
        if (onDisk) {
            state.set('/__bw/partition', response(200, onDisk));
        } else {
            state.delete('/__bw/partition');
        }
        await refresh(worker);
        assert.equal(await state.get('/__bw/partition').clone().text(), ALICE);
    }
});

test('an unreachable server writes nothing', async () => {
    let reachable = true;
    const worker = loadWorker({ routes: { [PARTITION]: () => { if (!reachable) { throw new TypeError('Failed to fetch'); } return response(200, JSON.stringify({ partition: ALICE }), { 'content-type': 'application/json' }); } } });
    await refresh(worker);
    worker.stored.get('bw-sw-state').delete('/__bw/partition');
    reachable = false;
    await refresh(worker);
    assert.equal(worker.stored.get('bw-sw-state').get('/__bw/partition'), undefined);
});

test('a refresh is answered only once the label is written', async () => {
    const worker = loadWorker({ routes: { [PARTITION]: () => response(200, JSON.stringify({ partition: ALICE }), { 'content-type': 'application/json' }) } });
    const { open } = worker.caches;
    let written;
    const disk = new Promise(resolve => { written = resolve; });
    worker.caches.open = async name => { const cache = await open(name); return { ...cache, put: async (key, value) => { await disk; return cache.put(key, value); } }; };
    let answered = false;
    const done = refresh(worker).then(() => { answered = true; });
    await new Promise(resolve => setTimeout(resolve, 50));
    assert.equal(answered, false);
    written();
    await done;
    assert.equal(await worker.stored.get('bw-sw-state').get('/__bw/partition').clone().text(), ALICE);
});

// WebKit on a disk: of two writes at once both stay, and a later one replaces only one of them. Here every put adds.
test('after a change of label only the new one is left, also in a cache that keeps every write', async () => {
    let label = ALICE;
    const worker = loadWorker({ routes: { [PARTITION]: () => response(200, JSON.stringify({ partition: label }), { 'content-type': 'application/json' }) } });
    const { open } = worker.caches;
    let entries = [];
    worker.caches.open = async name => ({
        ...await open(name),
        put: async (key, value) => { entries.push([String(key), await value.text()]); },
        delete: async key => { const before = entries.length; entries = entries.filter(([k]) => k !== String(key)); return entries.length < before; }
    });
    const labels = () => [...new Set(entries.filter(([key]) => key === '/__bw/partition').map(([, value]) => value))];
    await Promise.all([refresh(worker), refresh(worker)]);
    assert.deepEqual(labels(), [ALICE]);
    label = 'anon';
    await Promise.all([refresh(worker), refresh(worker)]);
    assert.deepEqual(labels(), ['anon']);
});
