// gym-map-lens.js: when the magnifier shows, by the finger's speed.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Pace, lensPlace } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-lens.js';

/* Moves at `speed` px a second up to `to` ms, a step each 10 ms. */
function move(pace, state, speed, to) {
    while (state.t < to) {
        state.t += 10;
        state.x += speed / 100;
        pace.moved([state.x, 0], state.t);
    }
    return pace.shown;
}

test('gym-map-lens: it shows after 150 ms of resting or slowness, goes after 80 ms of speed', () => {
    const pace = new Pace();
    const state = { t: 0, x: 0 };
    pace.began([0, 0], 0);
    assert.equal(move(pace, state, 30, 140), false);
    assert.equal(move(pace, state, 30, 150), true);
    assert.equal(move(pace, state, 150, 400), true, 'neither slow nor fast changes nothing');
    assert.equal(move(pace, state, 600, 470), true);
    assert.equal(move(pace, state, 600, 600), false);
    assert.equal(move(pace, state, 0, 700), false);
    assert.equal(move(pace, state, 0, 900), true);
});

test('gym-map-lens: above the finger, near the top beside it and inside the canvas', () => {
    const map = { w: 390, h: 400 };
    assert.deepEqual(lensPlace(map, [200, 300]), [132, 128]);
    assert.deepEqual(lensPlace(map, [100, 20]), [136, 0]);
    assert.deepEqual(lensPlace(map, [350, 150]), [178, 82]);
});
