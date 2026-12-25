// gym-map-shapes.js: what lies in a section's shape and where its words start. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { heart, inside, room } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-shapes.js';

// An L: the middle of its box lies in the notch, outside the shape.
const ELL = [[0, 0], [10, 0], [10, 3], [3, 3], [3, 10], [0, 10]];

test('gym-map-shapes: a point is inside an arm of the L and not in its notch', () => {
    assert.equal(inside(ELL, [8, 1]), true);
    assert.equal(inside(ELL, [1, 8]), true);
    assert.equal(inside(ELL, [5, 5]), false);
    assert.equal(inside(ELL, [-1, 1]), false);
});

test('gym-map-shapes: the heart of an L lies inside it, with room around', () => {
    const spot = heart(ELL);
    assert.equal(inside(ELL, spot), true);
    assert.ok(room(ELL, spot) > 1, `room ${room(ELL, spot)}`);
});
