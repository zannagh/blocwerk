// scan-lens-marks.js: the boulder's marked holds in the 3D magnifier. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

// scan-lens-marks.js imports scan-lens-math.js; both are loaded as data URLs with the import pointed at the other.
const math = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-lens-math.js', import.meta.url), 'utf8');
const mathUrl = 'data:text/javascript;base64,' + Buffer.from(math).toString('base64');
const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-lens-marks.js', import.meta.url), 'utf8')
    .replace("'./scan-lens-math.js'", JSON.stringify(mathUrl));
const marks = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));
const { readChunk } = await import(mathUrl);

// A camera at the origin looking along +z, no lens distortion: pixel (cx + f x / z, cy + f y / z).
const CAMERA = { f: 1000, cx: 500, cy: 500, k1: 0, k2: 0, r: [1, 0, 0, 0, 1, 0, 0, 0, 1], t: [0, 0, 0] };

/** A BWM1 piece: one square of `side` mm in the plane z = `z`, its corner at (x, y). */
function piece(x, y, z, side) {
    const buffer = new ArrayBuffer(36 + 4 * 12 + 6 * 2), view = new DataView(buffer);
    [0x42, 0x57, 0x4d, 0x31].forEach((b, i) => view.setUint8(i, b));
    view.setUint32(4, 4, true);
    view.setUint32(8, 6, true);
    [x, y, z, side, side, 1].forEach((v, i) => view.setFloat32(12 + i * 4, v, true));
    [[0, 0], [65535, 0], [65535, 65535], [0, 65535]].forEach(([a, b], v) => {
        view.setUint16(36 + v * 8, a, true);
        view.setUint16(38 + v * 8, b, true);
    });
    [0, 1, 2, 0, 2, 3].forEach((v, i) => view.setUint16(36 + 48 + i * 2, v, true));
    return { chunk: { min: [x, y, z], max: [x + side, y + side, z + 1] }, piece: readChunk(buffer) };
}

const ring = points => ({ rings: [points], stroke: 'rgb(255, 0, 0)', strokeOpacity: 1, opacity: 1, width: 3.5, scales: false });

test('only the marks near the pressed point are kept', () => {
    const near = ring([[510, 520], [530, 520]]), far = ring([[900, 900]]);
    assert.deepEqual(marks.marksNear([near, far], 500, 500, 50), [near]);
    assert.deepEqual(marks.marksNear(undefined, 500, 500, 50), []);
});

test('each outline point lands where its photo ray meets the mesh', () => {
    const wall = piece(-500, -500, 2000, 1000);
    const [placed] = marks.placeMarks([ring([[500, 500], [600, 450]])], CAMERA, [wall], [0, 0, 2000]);
    assert.deepEqual(placed.rings[0].map(p => p.map(v => Math.round(v))), [[0, 0, 2000], [200, -100, 2000]]);
    assert.equal(placed.stroke, 'rgb(255, 0, 0)');
});

test('the nearer piece wins, and off the mesh the point keeps the spot distance', () => {
    const wall = piece(-500, -500, 2000, 1000), volume = piece(-50, -50, 1500, 100);
    const [placed] = marks.placeMarks([ring([[500, 500], [1500, 500]])], CAMERA, [wall, volume], [0, 0, 2000]);
    assert.deepEqual(placed.rings[0][0].map(v => Math.round(v)), [0, 0, 1500]);
    const off = placed.rings[0][1];
    assert.equal(Math.round(Math.hypot(...off)), 2000);
    assert.ok(off[0] > 0 && Math.abs(off[1]) < 1e-6);
});

test('a mark off the loaded mesh is kept, at the spot distance', () => {
    const wall = piece(-500, -500, 2000, 1000);
    const [placed] = marks.placeMarks([ring([[1500, 500], [1600, 500]])], CAMERA, [wall], [0, 0, 2000]);
    assert.equal(placed.rings[0].length, 2);
    placed.rings[0].forEach(p => assert.equal(Math.round(Math.hypot(...p)), 2000));
});

test('mesh points found before are reused, misses are cast again', () => {
    const wall = piece(-500, -500, 2000, 1000), hits = new Map();
    marks.placeMarks([ring([[500, 500], [1500, 500]])], CAMERA, [wall], [0, 0, 2000], hits);
    assert.deepEqual([...hits.keys()], ['500.0,500.0']);
    // Without pieces a new cast could not find the mesh: the remembered point is used.
    const [again] = marks.placeMarks([ring([[500, 500]])], CAMERA, [], [0, 0, 1000], hits);
    assert.deepEqual(again.rings[0][0].map(v => Math.round(v)), [0, 0, 2000]);
});

test('points off the mesh are remembered per set of pieces, and cast again when the pieces change', () => {
    const wall = piece(-500, -500, 2000, 1000), side = piece(1000, -500, 2000, 1000), hits = new Map(), misses = new Set();
    const off = ring([[1500, 500]]);
    const first = marks.placeMarks([off], CAMERA, [wall], [0, 0, 2000], hits, misses);
    assert.equal(misses.size, 1);
    // Remembered as a miss: it is placed at the new spot's distance without a cast.
    const again = marks.placeMarks([off], CAMERA, [wall], [0, 0, 3000], hits, misses);
    assert.equal(Math.round(Math.hypot(...first[0].rings[0][0])), 2000);
    assert.equal(Math.round(Math.hypot(...again[0].rings[0][0])), 3000);
    assert.equal(misses.size, 1);
    // Another set of pieces: the point is cast again and now meets the mesh.
    const [found] = marks.placeMarks([off], CAMERA, [wall, side], [0, 0, 2000], hits, misses);
    assert.equal(Math.round(found.rings[0][0][2]), 2000);
    assert.ok(hits.has('1500.0,500.0'));
});

test('both caches stay within their caps, dropping the oldest', () => {
    const wall = piece(-500, -500, 2000, 1000);
    const hits = new Map(Array.from({ length: marks.MAX_HITS }, (_, i) => ['h' + i, [0, 0, 0]]));
    const misses = new Set(Array.from({ length: marks.MAX_MISSES }, (_, i) => 'm' + i));
    marks.placeMarks([ring([[500, 500], [1500, 500]])], CAMERA, [wall], [0, 0, 2000], hits, misses);
    assert.equal(hits.size, marks.MAX_HITS);
    assert.equal(hits.has('h0'), false);
    assert.ok(hits.has('500.0,500.0'));
    assert.equal(misses.size, marks.MAX_MISSES);
    assert.equal(misses.has('m0'), false);
});

test('a point used again is trimmed after the ones left unused', () => {
    const wall = piece(-500, -500, 2000, 1000), hits = new Map(), misses = new Set();
    const place = points => marks.placeMarks([ring(points)], CAMERA, [wall], [0, 0, 2000], hits, misses);
    place([[500, 500], [1500, 500]]);
    const miss = [...misses][0];
    for (let i = hits.size; i < marks.MAX_HITS; i++) hits.set('h' + i, [0, 0, 0]);
    for (let i = misses.size; i < marks.MAX_MISSES; i++) misses.add('m' + i);
    place([[500, 500], [1500, 500]]);           // both reused: now the newest
    place([[510, 500], [1510, 500]]);           // one new hit and one new miss: one of each goes
    assert.ok(hits.has('500.0,500.0'));
    assert.ok(misses.has(miss));
    assert.equal(hits.has('h1'), false);
    assert.equal(misses.has('m1'), false);
});

test('marks are drawn in their own colour and width, and a scaling stroke follows the photo', () => {
    const calls = [];
    const ctx = new Proxy({}, {
        get: (target, name) => name in target ? target[name] : (...args) => calls.push([name, ...args]),
        set: (target, name, value) => { calls.push(['set ' + String(name), value]); return true; },
    });
    const fixed = ring([[0, 0, 1], [1, 0, 1]]);
    const scaling = { ...ring([[0, 0, 1], [1, 0, 1], [2, 0, 1]]), width: 0.25, scales: true, dash: [0.6, 0.4] };
    marks.drawMarks(ctx, [fixed, scaling], p => (p[0] === 1 ? null : [p[0] * 10, p[1] * 10]), 20);

    const widths = calls.filter(c => c[0] === 'set lineWidth').map(c => c[1]);
    assert.deepEqual(widths, [3.5, 5]);
    assert.equal(calls.some(c => c[0] === 'set filter'), false);
    assert.deepEqual(calls.filter(c => c[0] === 'setLineDash').map(c => c[1]), [[], [12, 8]]);
    assert.deepEqual(calls.filter(c => c[0] === 'set strokeStyle').map(c => c[1]), ['rgb(255, 0, 0)', 'rgb(255, 0, 0)']);
    // A point that does not project breaks the outline: the next one starts a new line.
    const path = calls.filter(c => c[0] === 'moveTo' || c[0] === 'lineTo').map(c => c[0]);
    assert.deepEqual(path, ['moveTo', 'moveTo', 'moveTo']);
});

test('a blurred stroke (the glow) is drawn wider and fainter, without a canvas filter', () => {
    const calls = [];
    const ctx = new Proxy({}, {
        get: (target, name) => (...args) => calls.push([name, ...args]),
        set: (target, name, value) => { calls.push(['set ' + String(name), value]); return true; },
    });
    marks.drawMarks(ctx, [{ ...ring([[0, 0, 1], [1, 0, 1]]), width: 11, strokeOpacity: 0.38, blur: 2 }], p => [p[0], p[1]], 1);
    assert.deepEqual(calls.filter(c => c[0] === 'set lineWidth').map(c => c[1]), [15]);
    assert.equal(calls.find(c => c[0] === 'set globalAlpha')[1].toFixed(3), (0.38 * 0.7).toFixed(3));
    assert.equal(calls.some(c => c[0] === 'set filter'), false);
});
