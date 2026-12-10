// scan-lens-view.js: how far the 3D magnifier turns and zooms. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-lens-view.js', import.meta.url), 'utf8');
const lens = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

const DEGREES = Math.PI / 180;
// A camera at the origin looking along +z; the wall is the plane z = DISTANCE (or turned about the spot).
const CAMERA = { r: [1, 0, 0, 0, 1, 0, 0, 0, 1], t: [0, 0, 0] };
const DISTANCE = 2500, SPOT = [0, 0, DISTANCE], RADIUS = 400;

/** A flat wall through the spot, `oblique` radians turned about y, from `left` to `right` mm along it, in 20 mm squares. */
function wall({ oblique = 0, left = -500, right = 500, top = -500, bottom = 500 } = {}) {
    const positions = [], index = [], step = 20;
    const columns = Math.round((right - left) / step), rows = Math.round((bottom - top) / step);
    for (let j = 0; j <= rows; j++) {
        for (let i = 0; i <= columns; i++) {
            const u = left + i * step, v = top + j * step;
            positions.push(u * Math.cos(oblique), v, DISTANCE + u * Math.sin(oblique));
        }
    }

    for (let j = 0; j < rows; j++) {
        for (let i = 0; i < columns; i++) {
            const a = j * (columns + 1) + i, b = a + 1, c = a + columns + 2, d = a + columns + 1;
            index.push(a, b, c, a, c, d);
        }
    }

    return { positions: new Float32Array(positions), index: new Uint32Array(index) };
}

/** The view of the spot on that wall, with a lens that shows `across` mm of it when not zoomed. */
function view(shape = {}, across = 440) {
    const pieces = [wall(shape)], origin = [0, 0, 0], normal = lens.wallNormal(pieces, SPOT, origin);
    return {
        camera: CAMERA, origin, spot: SPOT, normal, rim: lens.segmentRim(pieces, SPOT, normal, RADIUS),
        centre: [0, 0], half: across / 2 / DISTANCE,
    };
}

/** Drags in every direction, from none to far past any limit. */
function drags() {
    const list = [];
    for (let direction = 0; direction < 360; direction += 15) {
        for (const length of [0, 0.2, 0.5, 0.8, 1, 1.4, 2, 5, 40]) {
            list.push([length * Math.cos(direction * DEGREES), length * Math.sin(direction * DEGREES)]);
        }
    }

    return list;
}

/** Whether every point on the rim of the round lens shows wall: its ray meets the wall inside the wall's own square. */
function covered(shape, v, { turn, zoom }) {
    const { oblique = 0, left = -500, right = 500, top = -500, bottom = 500 } = shape;
    const at = p => lens.turnPoint(CAMERA, SPOT, turn, p);
    const along = at([Math.cos(oblique), 0, DISTANCE + Math.sin(oblique)]).map((x, i) => x - SPOT[i]);
    const down = at([0, 1, DISTANCE]).map((x, i) => x - SPOT[i]);
    const n = [
        along[1] * down[2] - along[2] * down[1], along[2] * down[0] - along[0] * down[2], along[0] * down[1] - along[1] * down[0]];
    const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    for (let angle = 0; angle < 360; angle += 3) {
        const ray = [v.half / zoom * Math.cos(angle * DEGREES), v.half / zoom * Math.sin(angle * DEGREES), 1];
        const t = dot(SPOT, n) / dot(ray, n);
        const hit = ray.map((x, i) => x * t - SPOT[i]);
        const u = dot(hit, along), w = dot(hit, down);
        if (!(t > 0 && u >= left - 1 && u <= right + 1 && w >= top - 1 && w <= bottom + 1)) {
            return false;
        }
    }

    return true;
}

test('the wall normal points out of the wall towards the camera, whichever way the triangles wind', () => {
    const flat = wall(), turned = wall({ oblique: 30 * DEGREES });
    assert.deepEqual(lens.wallNormal([flat], SPOT, [0, 0, 0]).map(v => Math.round(v * 1000) / 1000 + 0), [0, 0, -1]);
    const reversed = { positions: turned.positions, index: turned.index.slice().reverse() };
    for (const piece of [turned, reversed]) {
        const n = lens.wallNormal([piece], SPOT, [0, 0, 0]);
        assert.ok(Math.abs(n[0] - Math.sin(30 * DEGREES)) < 1e-3 && Math.abs(n[2] + Math.cos(30 * DEGREES)) < 1e-3, `${n}`);
    }
});

test('the rim goes round the loaded mesh and stops at the loaded radius', () => {
    const rim = lens.segmentRim([wall({ right: 100 })], SPOT, [0, 0, -1], RADIUS);
    const out = rim.map(p => Math.hypot(p[0], p[1]));
    assert.ok(Math.max(...out) <= RADIUS + 1e-6);
    assert.ok(Math.max(...rim.map(p => p[0])) <= 100 + 1e-6);
    assert.ok(Math.min(...rim.map(p => p[0])) < -390);
});

for (const oblique of [0, 25, 45, -40]) {
    for (const across of [200, 440, 880]) {
        test(`wall ${oblique} degrees off the photo, lens ${across} mm: never behind the wall, always filled`, () => {
            const shape = { oblique: oblique * DEGREES }, v = view(shape, across);
            const start = lens.viewAngle(v, [0, 0]);
            assert.ok(Math.abs(start - Math.abs(oblique) * DEGREES) < 1e-3);
            for (const drag of drags()) {
                const shown = lens.clampView(v, drag);
                const angle = lens.viewAngle(v, shown.turn);
                assert.ok(angle <= Math.max(lens.MAX_VIEW, start) + 1e-5, `${drag} looks ${angle / DEGREES} degrees off`);
                assert.ok(angle < 90 * DEGREES);
                assert.ok(shown.zoom >= 1 && shown.zoom <= lens.MAX_ZOOM, `${drag} zooms ${shown.zoom}`);
                assert.ok(covered(shape, v, shown), `${drag} leaves the lens partly empty at zoom ${shown.zoom}`);
            }
        });
    }
}

test('a small drag is followed exactly; a long one stops at the angle limit in the same direction', () => {
    const v = view();
    assert.deepEqual(lens.clampView(v, [0.3, -0.2]).turn, [0.3, -0.2]);
    for (const drag of [[3, 0], [0, -3], [2, 2]]) {
        const { turn } = lens.clampView(v, drag);
        assert.ok(Math.abs(lens.viewAngle(v, turn) - lens.MAX_VIEW) < 0.01, `${drag} stops at ${lens.viewAngle(v, turn)}`);
        assert.ok(Math.abs(turn[0] * drag[1] - turn[1] * drag[0]) < 1e-9);
    }
});

test('the picture follows the finger without jumps, up to the limit and past it', () => {
    const v = view({ oblique: 30 * DEGREES, right: 240 }, 440);
    for (const [x, y] of [[1, 0], [-1, 0], [0.6, 0.8]]) {
        let last = lens.clampView(v, [0, 0]);
        for (let length = 0.012; length < 4; length += 0.012) {
            const next = lens.clampView(v, [x * length, y * length]);
            assert.ok(Math.hypot(next.turn[0] - last.turn[0], next.turn[1] - last.turn[1]) < 0.02);
            assert.ok(Math.abs(next.zoom - last.zoom) < 0.05, `zoom ${last.zoom} to ${next.zoom} at ${length}`);
            last = next;
        }
    }
});

test('a lens wider than the segment zooms in until the segment fills it', () => {
    const v = view({}, 1000);
    const shown = lens.clampView(v, [0, 0]);
    assert.ok(shown.zoom > 1.2);
    assert.ok(covered({}, v, shown));
});

test('near the wall edge it zooms in, and tilting stops where zoom alone can no longer fill the lens', () => {
    const shape = { right: 120 }, v = view(shape);
    for (const drag of drags()) {
        const shown = lens.clampView(v, drag);
        assert.ok(shown.zoom <= lens.MAX_ZOOM);
        assert.ok(covered(shape, v, shown), `${drag} leaves the lens partly empty`);
    }

    assert.ok(lens.clampView(v, [0, 0]).zoom > 1.7);
    const turned = lens.clampView(v, [2, 0]);
    assert.ok(lens.viewAngle(v, turned.turn) < lens.MAX_VIEW);
});

test('on the very edge of the mesh the picture does not turn', () => {
    const v = view({ right: 0 });
    assert.deepEqual(lens.clampView(v, [1, 1]), { turn: [0, 0], zoom: 1 });
});
