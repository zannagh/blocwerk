// The pull-direction drag's geometry (hold-pull-geometry.js), run by node with no dependencies:
//
//     node --test test/js/
//
// A press on a hold's centre dot and a drag give the direction from the centre to where the pointer is let go; a
// release too close to the centre means nothing. The arrow drawn while dragging ends exactly at the pointer.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { pullFromDrag, arrow, MIN_DRAG_PX } = require('../../src/Blocwerk.Web/wwwroot/js/hold-pull-geometry.js');

const centre = { x: 200, y: 150 };

test('a drag gives the vector from the centre to the pointer, whatever the drag went through', () => {
    assert.deepEqual(pullFromDrag(centre, { x: 260, y: 150 }), { dx: 60, dy: 0 });
    assert.deepEqual(pullFromDrag(centre, { x: 200, y: 110 }), { dx: 0, dy: -40 });
    assert.deepEqual(pullFromDrag(centre, { x: 170, y: 190 }), { dx: -30, dy: 40 });
});

test('a release near the centre sets nothing', () => {
    assert.equal(pullFromDrag(centre, centre), null);
    assert.equal(pullFromDrag(centre, { x: 200 + MIN_DRAG_PX - 1, y: 150 }), null);
    assert.notEqual(pullFromDrag(centre, { x: 200 + MIN_DRAG_PX, y: 150 }), null);
    assert.equal(pullFromDrag(centre, { x: 230, y: 150 }, 40), null);
});

test('a pointer outside the page (NaN) sets nothing', () => {
    assert.equal(pullFromDrag(centre, { x: Number.NaN, y: 10 }), null);
});

test('the live arrow runs from the centre to the pointer with a head of two equal barbs behind the tip', () => {
    const a = arrow(centre, { x: 300, y: 150 });
    assert.deepEqual(a.shaft, [[200, 150], [300, 150]]);
    assert.deepEqual(a.head[1], [300, 150]);
    const [left, , right] = a.head;
    assert.ok(left[0] < 300 && right[0] < 300, 'both barbs behind the tip');
    assert.ok(Math.abs(Math.hypot(left[0] - 300, left[1] - 150) - Math.hypot(right[0] - 300, right[1] - 150)) < 1e-9);
    assert.ok(Math.abs((left[1] - 150) + (right[1] - 150)) < 1e-9, 'symmetric about the shaft');
});

test('a short arrow keeps its head inside the shaft, and no arrow for no length', () => {
    const a = arrow(centre, { x: 204, y: 150 }, 7);
    assert.ok(a.head[0][0] >= 200 - 1e-9);
    assert.equal(arrow(centre, centre), null);
});
