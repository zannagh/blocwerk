// The service worker's static routes (service-worker.js, install): what its fetch handler never answers goes past the
// worker entirely, so Chromium does not lose Blazor's disconnect beacon on pagehide. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { loadWorker, dispatchFetch } from './fixtures/sw-sandbox.mjs';

// Runs the install handler; `addRoutes` is the browser's (undefined: an engine without static routing).
async function install(worker, addRoutes) {
    let pending;
    const event = { waitUntil: p => { pending = p; } };
    if (addRoutes) {
        event.addRoutes = addRoutes;
    }
    worker.listeners.install(event);
    await pending;
}

test('install routes /_blazor/ and every non-GET request to the network, past the worker', async () => {
    const worker = loadWorker();
    const added = [];
    await install(worker, routes => { added.push(...routes); return Promise.resolve(); });

    assert.ok(added.every(r => r.source === 'network'));
    assert.deepEqual(JSON.parse(JSON.stringify(added.map(r => r.condition))), [
        { urlPattern: '/_blazor/*' },
        { requestMethod: 'POST' }, { requestMethod: 'PUT' }, { requestMethod: 'PATCH' }, { requestMethod: 'DELETE' },
    ]);
    assert.ok(worker.caches.added.length > 0, 'the precache still runs');
});

test('a browser that refuses a route, or has no static routing, still installs the worker', async () => {
    for (const addRoutes of [
        routes => (routes[0].condition.requestMethod ? Promise.reject(new TypeError('unknown condition')) : Promise.resolve()),
        () => { throw new TypeError('not in install'); },
        undefined,
    ]) {
        const worker = loadWorker();
        await install(worker, addRoutes);
        assert.ok(worker.caches.added.length > 0);
    }
});

test('without static routing the fetch handler still leaves the beacon and other writes to the network', () => {
    const worker = loadWorker();
    assert.equal(dispatchFetch(worker, '/_blazor/disconnect', { method: 'POST' }).handled, false);
    assert.equal(dispatchFetch(worker, '/api/me/walls/w1/mine', { method: 'PUT' }).handled, false);
});
