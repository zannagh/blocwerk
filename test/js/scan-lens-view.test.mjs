// scan-lens-view.js: how far the 3D magnifier turns and zooms. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { DEGREES, covered, drags, viewModule, viewOf, wall } from './fixtures/scan-lens-walls.mjs';

const { MAX_VIEW, MAX_ZOOM, HOLE_TILT, FRAME_REACH, clampView, holeShows, viewAngle } = viewModule;
const view = (shape = {}, across = 440) => viewOf([wall(shape)], { across });

/** Every drag keeps the view in front of the wall and the lens filled. */
function assertLimits(shape, across) {
    const v = view(shape, across), start = viewAngle(v, [0, 0]);
    for (const drag of drags()) {
        const shown = clampView(v, drag), angle = viewAngle(v, shown.turn);
        assert.ok(angle <= Math.max(MAX_VIEW, start) + 1e-5, `${drag} looks ${angle / DEGREES} degrees off`);
        assert.ok(angle < 90 * DEGREES);
        assert.ok(shown.zoom >= 1 && shown.zoom <= MAX_ZOOM, `${drag} zooms ${shown.zoom}`);
        assert.ok(covered(shape, v, shown), `${drag} leaves the lens partly empty at zoom ${shown.zoom}`);
    }
}

/** Moves the finger through the points a little at a time, a frame each; the picture may never jump. */
function follow(v, points, check = () => { }) {
    let finger = [0, 0], shown = clampView(v, finger);
    for (const point of points) {
        const frames = Math.max(1, Math.ceil(Math.hypot(point[0] - finger[0], point[1] - finger[1]) / 0.02));
        const from = finger;
        for (let i = 1; i <= frames; i++) {
            finger = from.map((x, k) => x + (point[k] - x) * i / frames);
            const next = clampView(v, finger, shown.turn, FRAME_REACH);
            const moved = Math.hypot(next.turn[0] - shown.turn[0], next.turn[1] - shown.turn[1]);
            assert.ok(moved < 0.15, `jumped ${moved} at ${finger}`);
            assert.ok(Math.abs(next.zoom - shown.zoom) < 0.2, `zoom ${shown.zoom} to ${next.zoom} at ${finger}`);
            shown = next;
            check(shown, finger);
        }
    }

    return shown;
}

/** Points on a circle of that radius, once around. */
const circle = radius => Array.from({ length: 73 }, (_, i) => [radius * Math.cos(i * 5 * DEGREES), radius * Math.sin(i * 5 * DEGREES)]);

for (const oblique of [0, 25, 45, -40]) {
    for (const across of [200, 440, 880]) {
        test(`wall ${oblique} degrees off the photo, lens ${across} mm: never behind the wall, always filled`, () => {
            assertLimits({ oblique: oblique * DEGREES }, across);
        });
    }
}

for (const overhang of [20, 40, 55, -30]) {
    test(`overhang of ${overhang} degrees: tilting about the horizontal stays in front of the wall`, () => {
        const shape = { overhang: overhang * DEGREES }, v = view(shape);
        assert.ok(Math.abs(viewAngle(v, [0, 0]) - Math.abs(overhang) * DEGREES) < 1e-3);
        assertLimits(shape, 440);
        // Both ways about the horizontal: one runs into the limit, the other first passes straight-on.
        for (const drag of [[0, 2], [0, -2]]) {
            const angle = viewAngle(v, clampView(v, drag).turn);
            assert.ok(Math.abs(angle - Math.max(MAX_VIEW, Math.abs(overhang) * DEGREES)) < 0.02, `${drag}: ${angle / DEGREES}`);
        }
    });
}

test('a small drag is followed exactly; a long one stops at the angle limit in the same direction', () => {
    const v = view();
    const small = clampView(v, [0.3, -0.2]).turn;
    assert.ok(Math.hypot(small[0] - 0.3, small[1] + 0.2) < 2e-3);
    for (const drag of [[3, 0], [0, -3], [2, 2]]) {
        const { turn } = clampView(v, drag);
        assert.ok(Math.abs(viewAngle(v, turn) - MAX_VIEW) < 0.01, `${drag} stops at ${viewAngle(v, turn)}`);
        assert.ok(Math.abs(Math.atan2(turn[1], turn[0]) - Math.atan2(drag[1], drag[0])) < 0.05);
    }
});

test('changing direction at the limit slides along it, without jumps or sticking', () => {
    const v = view();
    follow(v, [[2, 0], ...circle(2)], (shown, finger) => {
        assert.ok(viewAngle(v, shown.turn) <= MAX_VIEW + 1e-5);
        const off = Math.atan2(shown.turn[1], shown.turn[0]) - Math.atan2(finger[1], finger[0]);
        if (Math.hypot(...finger) > 1.9) {
            assert.ok(Math.abs(Math.atan2(Math.sin(off), Math.cos(off))) < 0.35, `stuck at ${shown.turn} with ${finger}`);
        }
    });
    const back = follow(v, [[2, 0], [0, 2], [-2, -0.3], [0.2, 0.1]]);
    assert.ok(Math.hypot(back.turn[0] - 0.2, back.turn[1] - 0.1) < 0.01);
});

test('the picture follows the finger without jumps near an edge of the wall and around a hole', () => {
    for (const shape of [{ oblique: 30 * DEGREES, right: 240 }, { hole: [240, 340, -60, 60] }, { hole: [-120, 40, 260, 340] }]) {
        follow(view(shape), [[2, 0], ...circle(2), [-2, 1], [1, -2], ...circle(0.6), [0, 0]]);
    }
});

test('a drag that jumps far in one frame stops at the first limit on the way', () => {
    const v = view({ hole: [240, 340, -60, 60] });
    const one = clampView(v, [2, 0]);
    const slow = follow(v, [[2, 0]]);
    assert.ok(Math.hypot(one.turn[0] - slow.turn[0], one.turn[1] - slow.turn[1]) < 0.05);
});

test('a picture that is behind the finger catches up over several frames', () => {
    const v = view();
    let shown = { turn: [0, 0], more: true }, frames = 0;
    for (; shown.more && frames < 100; frames++) {
        const next = clampView(v, [0.7, 0], shown.turn, FRAME_REACH);
        assert.ok(next.turn[0] - shown.turn[0] <= FRAME_REACH + 0.04);
        shown = next;
    }

    assert.ok(frames > 5 && Math.abs(shown.turn[0] - 0.7) < 2e-3, `${frames} frames to ${shown.turn}`);
});

test('tilting stops before a hole comes into the lens; other directions keep the whole range', () => {
    const v = view({ hole: [250, 350, -60, 60] });
    assert.equal(holeShows(v, [0, 0], 1), false);
    for (const drag of drags()) {
        const { turn, zoom } = clampView(v, drag);
        assert.ok(Math.hypot(...turn) <= HOLE_TILT + 1e-6 || !holeShows(v, turn, zoom), `${drag} shows the hole`);
    }

    const shortened = [[2, 0], [-2, 0]].map(drag => viewAngle(v, clampView(v, drag).turn));
    assert.ok(Math.min(...shortened) < MAX_VIEW - 5 * DEGREES, `${shortened}`);
    assert.ok(Math.abs(viewAngle(v, clampView(v, [0, 2]).turn) - MAX_VIEW) < 0.02);
});

test('with a hole already in the lens the picture tilts only a little', () => {
    const v = view({ hole: [80, 180, -60, 60] });
    assert.equal(holeShows(v, [0, 0], 1), true);
    for (const drag of drags()) {
        assert.ok(Math.hypot(...clampView(v, drag).turn) <= HOLE_TILT + 2e-3);
    }

    assert.ok(Math.hypot(...clampView(v, [2, 0]).turn) > HOLE_TILT - 0.01);
});

test('a lens wider than the segment zooms in until the segment fills it', () => {
    const v = view({}, 1000);
    const shown = clampView(v, [0, 0]);
    assert.ok(shown.zoom > 1.2);
    assert.ok(covered({}, v, shown));
});

test('near the wall edge it zooms in, and tilting stops where zoom alone can no longer fill the lens', () => {
    const shape = { right: 120 }, v = view(shape);
    assertLimits(shape, 440);
    assert.ok(clampView(v, [0, 0]).zoom > 1.7);
    assert.ok(viewAngle(v, clampView(v, [2, 0]).turn) < MAX_VIEW);
});

test('on the very edge of the mesh the picture does not turn', () => {
    assert.deepEqual(clampView(view({ right: 0 }), [1, 1]), { turn: [0, 0], zoom: 1, more: false });
});
