// wall3d-scan-mesh.js: the 3D view's photo-real mode drawn from the wall's scan mesh. The pieces and the texture are
// read at the content-addressed asset route and joined into one geometry. Run by `node --test test/js/`.
import { afterEach, test } from 'node:test';
import assert from 'node:assert/strict';

const { joinPieces, scanMesh, scanMeshUrls } = await import(new URL('../../src/Blocwerk.Web/wwwroot/js/wall3d-scan-mesh.js', import.meta.url));

const realBitmap = globalThis.createImageBitmap;
afterEach(() => { globalThis.createImageBitmap = realBitmap; });

const WALL = 'e0959f0a-cc71-4da1-be39-889d8bbc4822';
const sha = c => c.repeat(64);

/** A BWM1 piece of one triangle whose corner is at x mm. */
function piece(x) {
    const buffer = new ArrayBuffer(36 + 3 * 12 + 3 * 2), view = new DataView(buffer);
    [0x42, 0x57, 0x4d, 0x31].forEach((b, i) => view.setUint8(i, b));
    view.setUint32(4, 3, true);
    view.setUint32(8, 3, true);
    [x, 0, 0, 100, 100, 1].forEach((v, i) => view.setFloat32(12 + i * 4, v, true));
    [[0, 0], [65535, 0], [0, 65535]].forEach(([a, b], v) => {
        view.setUint16(36 + v * 8, a, true);
        view.setUint16(38 + v * 8, b, true);
    });
    [0, 1, 2].forEach((v, i) => view.setUint16(36 + 36 + i * 2, v, true));
    return buffer;
}

const VIEW = {
    wallId: WALL,
    scanMesh: {
        texture: sha('c'), textureWidth: 4040, textureHeight: 3644,
        chunks: [{ sha: sha('a'), bytes: 78, min: [0, 0, 0], max: [100, 100, 1] }, { sha: sha('b'), bytes: 78, min: [500, 0, 0], max: [600, 100, 1] }],
    },
};

function files(missing = null) {
    const fetched = [], signals = [];
    const bodies = { [sha('a')]: piece(0), [sha('b')]: piece(500) };
    const fetchFile = async (url, signal) => {
        fetched.push(url);
        signals.push(signal);
        const key = url.split('/').pop();
        if (key === missing) return { ok: false, status: 404 };
        return { ok: true, arrayBuffer: async () => bodies[key], blob: async () => new Blob(['jpeg']) };
    };
    return { fetched, signals, fetchFile };
}

test('the mesh files are the pieces and the texture, at the wall\'s asset route', () => {
    assert.deepEqual(scanMeshUrls(VIEW), [sha('a'), sha('b'), sha('c')].map(s => `/api/walls/${WALL}/a/${s}`));
    assert.deepEqual(scanMeshUrls({ wallId: WALL, scanMesh: null }), []);
});

test('pieces are joined into one geometry, each index moved past the vertices before it', () => {
    const one = { positions: new Float32Array(9), uvs: new Uint16Array(6), index: new Uint16Array([0, 1, 2]) };
    const joined = joinPieces([one, one]);
    assert.equal(joined.positions.length, 18);
    assert.deepEqual([...joined.index], [0, 1, 2, 3, 4, 5]);
    assert.ok(joined.index instanceof Uint32Array);
});

test('the loader draws the whole wall as one mesh, reporting progress up to all of it', async () => {
    const sizes = [];
    globalThis.createImageBitmap = async (blob, size) => { sizes.push(size); return { width: size.resizeWidth, height: size.resizeHeight, close() {} }; };
    const { fetched, fetchFile } = files();
    const progress = [];
    const mesh = await scanMesh(VIEW, { maxTexture: 2048, fetchFile })(f => progress.push(f));
    assert.equal(mesh.geometry.getAttribute('position').count, 6);
    assert.equal(mesh.geometry.index.count, 6);
    assert.equal(mesh.geometry.getAttribute('position').getX(3), 500);
    assert.equal(progress.at(-1), 1);
    assert.equal(fetched.length, 3);
    assert.deepEqual(sizes, [{ resizeWidth: 2048, resizeHeight: 1847 }]);
    mesh.geometry.dispose();
});

test('a file the server refuses fails the load, aborts the other downloads and frees the texture', async () => {
    let closed = 0;
    globalThis.createImageBitmap = async () => ({ width: 8, height: 8, close() { closed++; } });
    const { fetchFile, signals } = files(sha('b'));
    await assert.rejects(scanMesh(VIEW, { fetchFile })(() => {}), /404/);
    await new Promise(resolve => setTimeout(resolve, 0));
    assert.ok(signals.every(s => s.aborted));
    assert.equal(closed, 1);
});

const { createMeshReal } = await import(new URL('../../src/Blocwerk.Web/wwwroot/js/wall3d-mesh.js', import.meta.url));

/** A controller whose loads are finished by hand; `made` counts what was added and freed. */
function controller() {
    const loads = [], added = [], freed = [];
    const object = () => {
        const geometry = { dispose() { freed.push(geometry); } };
        return { visible: true, traverse: fn => fn({ geometry }) };
    };
    class Cancelled extends Error {}
    const real = createMeshReal({
        scene: { add: m => added.push(m), remove() {} },
        facetParts: [],
        cancelled: () => new Cancelled(),
        load: (onProgress, signal) => new Promise(resolve => loads.push({ signal, finish: () => resolve(object()) })),
    });
    return { real, loads, added, freed, Cancelled };
}

test('cancel ends the switch at once, aborts the load, and a late mesh is freed instead of shown', async () => {
    const c = controller();
    const switching = c.real.setActive(true);
    c.real.cancel();
    await assert.rejects(switching, c.Cancelled);
    assert.equal(c.loads[0].signal.aborted, true);
    c.loads[0].finish();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(c.added.length, 0);
    assert.equal(c.freed.length, 1);
    assert.equal(c.real.active, false);

    const again = c.real.setActive(true);
    c.loads[1].finish();
    await again;
    assert.equal(c.added.length, 1);
    assert.equal(c.real.active, true);
});

test('dispose during a load ends the switch without an error', async () => {
    const c = controller();
    const switching = c.real.setActive(true);
    c.real.dispose();
    await switching;
    assert.equal(c.loads[0].signal.aborted, true);
    assert.equal(c.real.active, false);
});

test('an aborted scan mesh load rejects and frees its texture', async () => {
    let closed = 0;
    globalThis.createImageBitmap = async () => ({ close() { closed++; } });
    const f = files(), abort = new AbortController();
    const loading = scanMesh(VIEW, { fetchFile: f.fetchFile })(null, abort.signal);
    abort.abort();
    await assert.rejects(loading);
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(closed, 1);
    assert.ok(f.signals.every(s => s.aborted));
});

test('cancel ends every switch waiting for the load, and dispose does too', async () => {
    const c = controller();
    const first = c.real.setActive(true), second = c.real.setActive(true);
    c.real.cancel();
    await assert.rejects(first, c.Cancelled);
    await assert.rejects(second, c.Cancelled);

    const third = c.real.setActive(true), fourth = c.real.setActive(true);
    c.real.dispose();
    await Promise.all([third, fourth]);
});
