// scan-lens-wall.js: which way the wall faces, how far its mesh reaches, and its holes. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { DEGREES, DISTANCE, RADIUS, SPOT, axes, drags, grid, viewModule, viewOf, wall, wallModule } from './fixtures/scan-lens-walls.mjs';

const { wallNormal, fitNormal, segmentRim, segmentHoles } = wallModule;
const TOWARDS = [0, 0, -1];
const apart = (a, b) => Math.acos(Math.min(1, a[0] * b[0] + a[1] * b[1] + a[2] * b[2])) / DEGREES;

/** A volume's face 260 mm square, the spot in its middle, turned 55 degrees off the plywood 110 mm behind it. */
function volume() {
    const c = Math.cos(55 * DEGREES), s = Math.sin(55 * DEGREES);
    const face = grid({ left: -130, right: 130, top: -130, bottom: 130 }, (u, v) => [u * c, v, DISTANCE - u * s]);
    const plywood = grid({}, (u, v) => [u, v, DISTANCE + 110], (u, v) => Math.abs(u) < 80 && Math.abs(v) < 130);
    return [face, plywood];
}

test('the fitted normal points out of the wall towards the camera, whichever way the triangles wind', () => {
    for (const shape of [{}, { oblique: 30 * DEGREES }, { overhang: 40 * DEGREES }, { overhang: -25 * DEGREES }]) {
        const piece = wall(shape), reversed = { positions: piece.positions, index: piece.index.slice().reverse() };
        for (const mesh of [piece, reversed]) {
            assert.ok(apart(fitNormal([mesh], SPOT, TOWARDS, RADIUS), axes(shape).out) < 0.1);
        }
    }
});

test('a volume under the finger does not turn the wall: the fit goes by the whole segment', () => {
    assert.ok(apart(fitNormal(volume(), SPOT, TOWARDS, RADIUS), TOWARDS) < 3);
});

test("the geometry model's facet normal wins, whatever the mesh around the spot looks like", () => {
    const outline = [[-10, -10], [10, -10], [10, 10], [-10, 10]];
    const elsewhere = { normal: [1, 0, 0], outline: [[50, 50], [60, 50], [60, 60]] };
    // Given pointing into the wall: it is turned towards the camera.
    const faces = [elsewhere, { normal: [0, 0, 1], outline }];
    const ask = list => wallNormal({ faces: list, px: 0, py: 0, pieces: volume(), spot: SPOT, origin: [0, 0, 0], radius: RADIUS });

    assert.ok(apart(ask(faces), TOWARDS) < 1e-3);
    // Two faces over the pressed pixel: the one the mesh agrees with.
    assert.ok(apart(ask([{ normal: [0.9, 0, -0.436], outline }, ...faces]), TOWARDS) < 1e-3);
});

test('with a big volume next to the spot, no drag looks more than the limit off the wall behind it', () => {
    const outline = [[-10, -10], [10, -10], [10, 10], [-10, 10]];
    for (const faces of [[{ normal: [0, 0, -1], outline }], undefined]) {
        const view = viewOf(volume(), { faces });
        for (const drag of drags()) {
            const { turn } = viewModule.clampView(view, drag);
            const off = viewModule.viewAngle({ ...view, normal: TOWARDS }, turn);
            assert.ok(off <= viewModule.MAX_VIEW + 3 * DEGREES, `${drag} looks ${off / DEGREES} degrees off the wall`);
        }
    }
});

test('the rim goes round the loaded mesh and stops at the loaded radius', () => {
    const rim = segmentRim([wall({ right: 100 })], SPOT, TOWARDS, RADIUS);
    assert.ok(Math.max(...rim.map(p => Math.hypot(p[0], p[1]))) <= RADIUS + 1e-6);
    assert.ok(Math.max(...rim.map(p => p[0])) <= 100 + 1e-6);
    assert.ok(Math.min(...rim.map(p => p[0])) < -390);
});

test('a whole wall has no holes, also where it ends near the spot or faces away at an angle', () => {
    for (const shape of [{}, { right: 120 }, { right: 0 }, { oblique: 40 * DEGREES }, { overhang: 40 * DEGREES }]) {
        assert.deepEqual(segmentHoles([wall(shape)], SPOT, axes(shape).out, RADIUS), [], JSON.stringify(shape));
    }
});

test('a gap inside the mesh is found where it is', () => {
    const holes = segmentHoles([wall({ hole: [240, 340, -60, 60] })], SPOT, TOWARDS, RADIUS);
    assert.ok(holes.length >= 8);
    assert.ok(holes.every(([x, y]) => x > 230 && x < 350 && Math.abs(y) < 70));
});
