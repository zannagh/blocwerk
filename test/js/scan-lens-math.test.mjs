// scan-lens-math.js: from a photo point to a place on the scan mesh. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-lens-math.js', import.meta.url), 'utf8');
const lens = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

// Turned 30 degrees about y, with the lens of a real wide-angle photo.
const C = Math.cos(Math.PI / 6), S = Math.sin(Math.PI / 6);
const CAMERA = { f: 1594.79, cx: 2016, cy: 1512, k1: -0.01156, k2: 0.00423, r: [C, 0, S, 0, 1, 0, -S, 0, C], t: [100, -50, 2500] };

/** A BWM1 piece: one square of 100 mm in the plane z = `z`, its corner at (x, y). */
function piece(x, y, z) {
    const buffer = new ArrayBuffer(36 + 4 * 12 + 6 * 2), view = new DataView(buffer);
    [0x42, 0x57, 0x4d, 0x31].forEach((b, i) => view.setUint8(i, b));
    view.setUint32(4, 4, true);
    view.setUint32(8, 6, true);
    [x, y, z, 100, 100, 1].forEach((v, i) => view.setFloat32(12 + i * 4, v, true));
    [[0, 0], [65535, 0], [65535, 65535], [0, 65535]].forEach(([a, b], v) => {
        view.setUint16(36 + v * 8, a, true);
        view.setUint16(38 + v * 8, b, true);
    });
    [0, 1, 2, 0, 2, 3].forEach((v, i) => view.setUint16(36 + 48 + i * 2, v, true));
    return buffer;
}

const chunk = (name, x, y, z) => ({ name, min: [x, y, z], max: [x + 100, y + 100, z + 1], data: piece(x, y, z) });
const STRAIGHT = { origin: [50, 50, -1000], direction: [0, 0, 1] };

test('a photo pixel becomes a ray through exactly that pixel, at the photo corners too', () => {
    for (const [x, y] of [[2016, 1512], [5, 5], [4027, 3019], [300, 2800]]) {
        const ray = lens.photoRay(CAMERA, x, y);
        const point = ray.origin.map((v, i) => v + ray.direction[i] * 1800);
        const back = lens.worldToPixel(CAMERA, point);
        assert.ok(Math.hypot(back[0] - x, back[1] - y) < 0.01, `${x},${y} came back as ${back}`);
    }
});

test('a point behind the camera has no pixel', () => {
    const ray = lens.photoRay(CAMERA, 2016, 1512);
    assert.equal(lens.worldToPixel(CAMERA, ray.origin.map((v, i) => v - ray.direction[i] * 500)), null);
});

test('a piece is read with its real positions', () => {
    const read = lens.readChunk(piece(1000, 2000, 30));
    assert.deepEqual(Array.from(read.positions.slice(0, 3)), [1000, 2000, 30]);
    assert.deepEqual(Array.from(read.positions.slice(6, 9)), [1100, 2100, 30]);
});

test('a broken piece is refused', () => {
    assert.throws(() => lens.readChunk(new ArrayBuffer(10)));
    assert.throws(() => lens.readChunk(piece(0, 0, 0).slice(0, 60)));
    const wild = piece(0, 0, 0);
    new DataView(wild).setUint16(36 + 48, 9, true);
    assert.throws(() => lens.readChunk(wild));
});

test('the spot is the nearest hit, and pieces behind it are not loaded', async () => {
    const loaded = [];
    const chunks = [chunk('behind', 0, 0, 500), chunk('front', 0, 0, 0), chunk('beside', 400, 0, 0)];
    const spot = await lens.findSpot(STRAIGHT, chunks, async c => {
        loaded.push(c.name);
        return lens.readChunk(c.data);
    });
    assert.deepEqual(spot, [50, 50, 0]);
    assert.deepEqual(loaded, ['front']);
});

test('a ray through a hole goes on to the piece behind', async () => {
    const empty = { ...chunk('hole', 0, 0, 0), data: piece(90, 90, 0) };
    const spot = await lens.findSpot(STRAIGHT, [empty, chunk('behind', 0, 0, 500)], async c => lens.readChunk(c.data));
    assert.deepEqual(spot, [50, 50, 500]);
});

test('no mesh under the finger gives no spot', async () => {
    assert.equal(await lens.findSpot(STRAIGHT, [chunk('beside', 400, 0, 0)], async c => lens.readChunk(c.data)), null);
});

test('the pieces around a spot are those whose box is near enough', () => {
    const chunks = [chunk('here', 0, 0, 0), chunk('near', 300, 0, 0), chunk('far', 900, 0, 0)];
    assert.deepEqual(lens.chunksNear([50, 50, 0], chunks, 400).map(c => c.name), ['here', 'near']);
});

// A good face on the right, a bad one on the left, as in a photo whose left edge does not fit the mesh.
const FACES = [
    { id: '0', lens: true, outline: [[500, 0], [2000, 0], [2000, 1000], [500, 1000]] },
    { id: '1', lens: false, outline: [[0, 0], [500, 0], [500, 1000], [0, 1000]] },
];

test('3D is allowed only on a face that fits', () => {
    assert.equal(lens.lensAllowed(FACES, 1200, 500, 280), true);
    assert.equal(lens.lensAllowed(FACES, 250, 500, 280), false);
});

test('3D is refused where a bad face comes into the magnifier', () => {
    assert.equal(lens.lensAllowed(FACES, 630, 500, 280), false);
    assert.equal(lens.lensAllowed(FACES, 650, 500, 280), true);
});

test('3D is refused when a small bad face lies inside the magnifier', () => {
    const small = { id: '2', lens: false, outline: [[1250, 480], [1270, 480], [1260, 500]] };
    assert.equal(lens.lensAllowed([...FACES, small], 1200, 500, 280), false);
});

test('3D is refused off every face and without faces', () => {
    assert.equal(lens.lensAllowed(FACES, 2500, 500, 280), false);
    assert.equal(lens.lensAllowed([], 1200, 500, 280), false);
    assert.equal(lens.lensAllowed(undefined, 1200, 500, 280), false);
});
