// The offline client's 3D reads (Phase 3 PR 3.13, client-3d.js): 3D shows only when the device holds the view3d
// document AND every texture and mask it draws (cache.match, never a fetch); without the 3D opt-in it is hidden unless
// the wall is saved for offline 3D or the device is a kiosk tablet; photo-real only with a cached splat level, and the view's ladder keeps only cached levels;
// the share token rides on every URL; a boulder lights its holds by role; a lock, another label or another share
// link's wall reads nothing. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { USER_A, USER_B, KIOSK, ORIGIN } from './fixtures/page-sandbox.mjs';
import { W1, W2 } from './fixtures/asset-pages.mjs';
import { TOKEN, plain, sha } from './fixtures/client-device.mjs';
import { device3d, DOC, OLD_DOC, TEXTURE, MASK, LEVELS } from './fixtures/client-3d-device.mjs';

const ready = photoReal => ({ state: 'ready', sha: DOC, photoReal });

test('a cached document with its texture and mask is ready, with photo-real when a splat level is cached', async () => {
    const { three } = await device3d(USER_A);
    assert.deepEqual(plain(await three.status(USER_A, W1)), ready(true));
    assert.deepEqual(JSON.parse(await three.statusJson(USER_A, W1)), ready(true));
});

test('a wall whose row lists no view3d document has no 3D on this device', async () => {
    const { three } = await device3d(USER_A);
    assert.deepEqual(plain(await three.status(USER_A, W2)), { state: 'none', sha: null, photoReal: false });
});

test('a missing texture, mask or document is missing: nothing is fetched to fill it', async () => {
    for (const gone of [TEXTURE, MASK, DOC]) {
        const { three, client } = await device3d(USER_A, { missing: [gone] });
        let fetched = 0;
        client.win.fetch = () => { fetched++; return Promise.reject(new Error('offline')); };
        assert.equal((await three.status(USER_A, W1)).state, 'missing', gone);
        assert.equal(await three.view(USER_A, W1, DOC, null, null), null);
        assert.equal(fetched, 0);
    }
});

test("a model is ready only with all the 3D code in the client's cache, whatever navigator.onLine says", async () => {
    assert.deepEqual(plain(await (await device3d(USER_A)).three.status(USER_A, W1)), ready(true));
    for (const code of [false, ['/js/wall3d.js']]) {
        const { three } = await device3d(USER_A, { code });
        assert.equal((await three.status(USER_A, W1)).state, 'missing', JSON.stringify(code));
        assert.equal(await three.view(USER_A, W1, DOC, null, null), null);
    }
});

test('an older document cached in full stands in when the newest is not', async () => {
    const { three } = await device3d(USER_A, { docs: [OLD_DOC, DOC] });
    assert.deepEqual(plain(await three.status(USER_A, W1)), ready(true));
});

test('without a cached splat level (or a splat matrix) photo-real is not offered, and the view has no ladder', async () => {
    const none = await device3d(USER_A, { missing: LEVELS });
    assert.deepEqual(plain(await none.three.status(USER_A, W1)), ready(false));
    const view = await none.three.view(USER_A, W1, DOC, null, null);
    assert.deepEqual(plain(view.splatLevels), []);
    assert.equal(view.splatUrl, null);
    assert.equal(view.splatMobileUrl, null);

    const noMatrix = await device3d(USER_A, { doc: { splatMatrix: null } });
    assert.deepEqual(plain(await noMatrix.three.status(USER_A, W1)), ready(false));
});

test('the view keeps only the cached splat levels, so photo-real never downloads one', async () => {
    const { three } = await device3d(USER_A, { missing: [LEVELS[1]] });
    const view = await three.view(USER_A, W1, DOC, null, null);
    assert.deepEqual(plain(view.splatLevels.map(l => l.url)), [`/api/walls/${W1}/a/${LEVELS[0]}`]);
});

test('without the 3D opt-in no 3D shows, whatever is cached; a wall saved for offline 3D still shows', async () => {
    for (const cookie of ['', 'theme=dark; blocwerk-cache-3d=off']) {
        const off = await device3d(USER_A, { cookie });
        assert.deepEqual(plain(await off.three.status(USER_A, W1)), { state: 'off', sha: null, photoReal: false }, cookie);
        assert.equal(await off.three.view(USER_A, W1, DOC, null, null), null);
    }

    const saved = await device3d(USER_A, { cookie: 'blocwerk-cache-3d=off', save3d: true });
    assert.deepEqual(plain(await saved.three.status(USER_A, W1)), ready(true));
    const on = await device3d(USER_A, { cookie: 'blocwerk-cache-3d=on' });
    assert.deepEqual(plain(await on.three.status(USER_A, W1)), ready(true));
});

test('a kiosk tablet shows its cached 3D with no opt-in, whatever the cookie says', async () => {
    for (const cookie of ['', 'blocwerk-cache-3d=off']) {
        const { three } = await device3d(KIOSK, { cookie, walls: [W1] });
        assert.deepEqual(plain(await three.status(KIOSK, W1)), ready(true), cookie);
    }
});

test('a lock, another label than the active one, or a refused ledger reads nothing', async () => {
    const { three, ledger } = await device3d(USER_A);
    assert.equal((await three.status(USER_B, W1)).state, 'none');
    await ledger.setMeta({ locked: { label: USER_B, since: Date.now() } });
    assert.equal((await three.status(USER_A, W1)).state, 'none');
    assert.equal(await three.view(USER_A, W1, DOC, null, null), null);
});

test('a share link reads only its own wall, and its token rides on every texture and splat URL', async () => {
    const own = await device3d('anon', { path: `/v/walls/${W1}/shared/${TOKEN}/3d` });
    assert.deepEqual(plain(await own.three.status('anon', W1)), ready(true));
    const view = await own.three.view('anon', W1, DOC, 'a b', null);
    assert.equal(view.textures[0].url, `/api/walls/${W1}/a/${TEXTURE}?token=a%20b`);
    assert.equal(view.textures[0].maskUrl, `/api/walls/${W1}/a/${MASK}?token=a%20b`);
    assert.ok(view.splatLevels.every(l => l.url.endsWith('?token=a%20b')));

    const other = await device3d('anon', { path: `/v/walls/${W2}/shared/${TOKEN}/3d` });
    assert.equal((await other.three.status('anon', W1)).state, 'none', "another share link's wall");
});

test('a document of another wall is never drawn', async () => {
    const { three } = await device3d(USER_A, { doc: { wallId: W2 } });
    assert.equal((await three.status(USER_A, W1)).state, 'missing');
});

test("a boulder lights its holds by role; a folded hold takes its copies' strongest; the colour rule adds footholds", async () => {
    const { three } = await device3d(USER_A);
    const boulder = { id: 'B1', name: 'Crimp', roles: { h1: 'Hand', h2b: 'Start' }, colorFoot: ['H3'] };
    const view = await three.view(USER_A, W1, DOC, null, boulder);
    assert.equal(view.boulderId, 'b1');
    assert.equal(view.boulderName, 'Crimp');
    assert.deepEqual(plain(view.holds.map(h => h.role)), ['Hand', 'Start', 'ColorFoot']);
    assert.deepEqual(plain(three.withBoulder({ holds: [{ id: 'x' }] }, null)), { holds: [{ id: 'x' }] });
});

test('the reads touch the ledger and the caches only', async () => {
    const { three, client, caches } = await device3d(USER_A);
    let fetched = 0;
    client.win.fetch = () => { fetched++; return Promise.reject(new Error('no')); };
    await three.status(USER_A, W1);
    await three.view(USER_A, W1, DOC, null, null);
    assert.equal(fetched, 0);
    assert.ok(caches.stores.get(`bw-a1-${USER_A}-3d`).has(`${ORIGIN}/__bw/${DOC}`));
});

// The wall's scan mesh (a member's document of a wall with one): photo-real only once every piece and the texture are
// on the device, and the view then carries the mesh; anything missing leaves it out, so photo-real never downloads.
const MESH = { texture: sha('5'), textureWidth: 8, textureHeight: 8, chunks: [{ sha: sha('3'), bytes: 2, min: [0, 0, 0], max: [1, 1, 1] }, { sha: sha('4'), bytes: 2, min: [0, 0, 0], max: [1, 1, 1] }] };
const meshDoc = { scanMesh: MESH, splatLevels: [], splatMatrix: null };

async function meshDevice(held) {
    const made = await device3d(USER_A, { doc: meshDoc });
    for (const key of held) {
        await made.caches.putText(`bw-a1-${USER_A}-3d`, `${ORIGIN}/__bw/${key}`, 'mesh');
    }
    return made;
}

test('a cached scan mesh with all its pieces and its texture is photo-real, and the view carries it', async () => {
    const { three } = await meshDevice([sha('3'), sha('4'), sha('5')]);
    assert.deepEqual(plain(await three.status(USER_A, W1)), ready(true));
    assert.deepEqual(plain((await three.view(USER_A, W1, DOC, null, null)).scanMesh), MESH);
});

test('a scan mesh missing a piece or its texture is no photo-real, and the view leaves it out', async () => {
    for (const held of [[sha('3'), sha('5')], [sha('3'), sha('4')]]) {
        const { three } = await meshDevice(held);
        assert.deepEqual(plain(await three.status(USER_A, W1)), ready(false), JSON.stringify(held));
        assert.equal((await three.view(USER_A, W1, DOC, null, null)).scanMesh, null);
    }
});

// A member's document carries the mesh and the splat. Offline the mesh is used only when all of it is on the device; the
// splat then stays in the view as its fallback, and a mesh with a piece missing leaves the cached splat to photo-real.
test('offline, a member document with the mesh and the splat: whole mesh -> both; a piece missing -> the splat alone', async () => {
    const whole = await device3d(USER_A, { doc: { scanMesh: MESH } });
    for (const key of [sha('3'), sha('4'), sha('5')]) {
        await whole.caches.putText(`bw-a1-${USER_A}-3d`, `${ORIGIN}/__bw/${key}`, 'mesh');
    }
    const both = await whole.three.view(USER_A, W1, DOC, null, null);
    assert.deepEqual(plain(both.scanMesh), MESH);
    assert.equal(both.splatLevels.length, 2);

    const partial = await device3d(USER_A, { doc: { scanMesh: MESH } });
    await partial.caches.putText(`bw-a1-${USER_A}-3d`, `${ORIGIN}/__bw/${sha('3')}`, 'mesh');
    assert.deepEqual(plain(await partial.three.status(USER_A, W1)), ready(true));
    const splatOnly = await partial.three.view(USER_A, W1, DOC, null, null);
    assert.equal(splatOnly.scanMesh, null);
    assert.deepEqual(plain(splatOnly.splatLevels.map(l => l.url)), LEVELS.map(l => `/api/walls/${W1}/a/${l}`));

    const neither = await device3d(USER_A, { doc: { scanMesh: MESH }, missing: LEVELS });
    await neither.caches.putText(`bw-a1-${USER_A}-3d`, `${ORIGIN}/__bw/${sha('3')}`, 'mesh');
    assert.deepEqual(plain(await neither.three.status(USER_A, W1)), ready(false));
});
