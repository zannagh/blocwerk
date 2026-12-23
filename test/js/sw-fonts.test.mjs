// The web fonts in the service worker (service-worker.js, respondWithFont): from its shell cache first, the network only for
// what is missing there. Run by `node --test test/js/`, in the sandbox of fixtures/sw-sandbox.mjs.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { loadWorker, dispatchFetch, response, ORIGIN } from './fixtures/sw-sandbox.mjs';

const wwwroot = new URL('../../src/Blocwerk.Web/wwwroot/', import.meta.url);
const SHELL = /const CACHE = '([^']+)'/.exec(readFileSync(new URL('js/service-worker.js', wwwroot), 'utf8'))[1];
const FONT = '/fonts/manrope-latin.woff2';

// The font files as devices keep them under this shell cache name.
const KEPT = {
    shell: 'blocwerk-shell-v6',
    fonts: {
        'bricolage-latin-ext.woff2': '96c1fa3cdfb324f41f07141f5888000dc614e137a632bd7e7b407b2ace00793c',
        'bricolage-latin.woff2': '65ffe4c5e697be6eaf9207c1ffd7c34c9f81f31c3eb533a4d3d05186a2419c44',
        'bricolage-vietnamese.woff2': '9d681d29405990cd54bd3d9074b6ec3c910ef38b6917a1e15070d01281d5f18e',
        'manrope-cyrillic-ext.woff2': 'a16c490a58444b7846af9d5837295fd58e9ff9dda2577e2acfe781a35682e6a9',
        'manrope-cyrillic.woff2': '7cb07f97bcfbe26bfa9161a3d8457c6e1f2ca47ef66a14e2a5d79e866034cd38',
        'manrope-greek.woff2': '16b39739a7f80d6844b9a289c8ddbb78f9c5c7327e38d53cca5133335498856b',
        'manrope-latin-ext.woff2': '61e6d48e645c253af26c692ebf5fde48508e05f9a5714cdd19725a627d52bee9',
        'manrope-latin.woff2': '87c009dcf43a3f34812562d46635f1205bd6830bbaea071a6434b3709d1e5589',
        'manrope-vietnamese.woff2': '0888f02648f69813bf7243a8c6fe7131620293c5114c99f0def86273454d5b31',
    },
};

const font = body => response(200, body, { 'content-type': 'font/woff2' });
const stored = () => new Promise(resolve => setTimeout(resolve, 0));

test('a changed font has a new file name, or the shell cache has one', () => {
    const now = Object.fromEntries(readdirSync(new URL('fonts/', wwwroot)).filter(name => name.endsWith('.woff2')).sort()
        .map(name => [name, createHash('sha256').update(readFileSync(new URL('fonts/' + name, wwwroot))).digest('hex')]));
    if (SHELL === KEPT.shell) {
        for (const [name, hash] of Object.entries(now)) {
            assert.equal(hash, KEPT.fonts[name] ?? hash, `${name} changed under its old name: devices keep the old file. `
                + 'Give it a new name, or CACHE in service-worker.js a new one');
        }
    }
    assert.deepEqual({ shell: SHELL, fonts: now }, KEPT, 'write the new names and hashes into KEPT');
});

test('a font in the shell cache is served from it, without the network and without storing it again', async () => {
    const worker = loadWorker({ caches: { [SHELL]: { [ORIGIN + FONT]: font('kept') } }, routes: { [FONT]: () => font('server') } });
    worker.caches.failPut = new Error('nothing is stored');
    const event = dispatchFetch(worker, FONT, { mode: 'cors' });
    assert.equal(event.handled, true);
    assert.equal(await (await event.settle()).text(), 'kept');
    assert.deepEqual(worker.fetches, []);
});

test('a missing font is fetched once and kept', async () => {
    const worker = loadWorker({ routes: { [FONT]: () => font('server') } });
    assert.equal(await (await dispatchFetch(worker, FONT).settle()).text(), 'server');
    await stored();
    delete worker.routes[FONT];
    assert.equal(await (await dispatchFetch(worker, FONT).settle()).text(), 'server', 'also without a connection');
    assert.equal(worker.fetches.length, 1);
});

test("an older shell's font is never served, and is gone once this worker is active", async () => {
    const old = 'blocwerk-shell-v0';
    const worker = loadWorker({ caches: { [old]: { [ORIGIN + FONT]: font('old') } }, routes: { [FONT]: () => font('new') } });
    assert.equal(await (await dispatchFetch(worker, FONT).settle()).text(), 'new');
    await stored();
    let pending;
    worker.listeners.activate({ waitUntil: p => { pending = p; } });
    await pending;
    assert.deepEqual([...worker.stored.keys()], [SHELL]);
    assert.equal(await (await dispatchFetch(worker, FONT).settle()).text(), 'new');
});

test('a cache that cannot be read leaves the font to the network', async () => {
    const worker = loadWorker({ routes: { [FONT]: () => font('server') } });
    worker.caches.failMatch = new Error('storage failed');
    assert.equal(await (await dispatchFetch(worker, FONT).settle()).text(), 'server');
});
