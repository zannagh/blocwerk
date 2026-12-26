// gym-map-stairs.js: moving, sizing and turning stairs, what they hold on to and the floor's edge.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { movedStairs, resizedStairs, stairHandles, turnedStairs } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-stairs.js';
import { stairCorners } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-layers.js';

const floor = { width: 20, height: 20, outline: null, sections: [], walls: [] };
const stairs = { id: 's', x: 10, y: 10, width: 2, height: 4, turn: 0 };
const near = (a, b) => a.forEach((n, i) => assert.ok(Math.abs(n - b[i]) < 0.02, `${a} is not ${b}`));

test('gym-map-stairs: moved as far as every turned corner stays on the floor', () => {
    const moved = movedStairs({ ...stairs, turn: 90 }, [-50, 3], floor);
    assert.deepEqual([moved.x, moved.y], [2, 13]);
});

test('gym-map-stairs: a corner sizes them and the one across stays, also turned', () => {
    for (const turn of [0, 30, 90, 225]) {
        const from = { ...stairs, turn };
        const fixed = stairCorners(from)[0];
        const corner = stairCorners(from)[2];
        const to = [fixed[0] + (corner[0] - fixed[0]) * 1.5, fixed[1] + (corner[1] - fixed[1]) * 1.5];
        const sized = resizedStairs(from, 2, to, floor);
        near([sized.width, sized.height], [3, 6]);
        near(stairCorners(sized)[0], fixed);
    }
    const least = resizedStairs(stairs, 2, [0, 0], floor);
    assert.deepEqual([least.width, least.height], [0.4, 0.4]);
});

test('gym-map-stairs: what would leave the floor is not taken', () => {
    assert.equal(resizedStairs(stairs, 2, [30, 30], floor), null);
    assert.equal(turnedStairs({ ...stairs, x: 1 }, 90, floor), null);
});

test('gym-map-stairs: turned freely, held within 6 degrees of the 45s when snapping', () => {
    assert.equal(turnedStairs(stairs, 41, floor).turn, 41);
    assert.equal(turnedStairs(stairs, 41, floor, 20).turn, 45);
    assert.equal(turnedStairs(stairs, 37, floor, 20).turn, 37);
    assert.equal(turnedStairs(stairs, 358, floor, 20).turn, 0);
    assert.equal(turnedStairs(stairs, -90, floor).turn, 270);
});

test('gym-map-stairs: a free turn is sent with the digits the server stores', () => {
    const stored = n => Math.round(n * 1000) / 1000; // GymMapCleaning
    assert.equal(turnedStairs(stairs, 0.01, floor).turn, 0.01);
    assert.equal(turnedStairs(stairs, 359.999, floor).turn, 0);
    for (let i = -18000; i < 36000; i += 7) {
        const { turn } = turnedStairs(stairs, i / 100 + 0.0012, floor);
        assert.equal(JSON.stringify(turn), JSON.stringify(stored(turn)));
    }
});

test('gym-map-stairs: held to the direction of a line near by, not of one far off', () => {
    const wall = y => ({ ...floor, walls: [{ points: [[5, y], [15, y + 10 * Math.tan(20 * Math.PI / 180)]] }] });
    assert.ok(Math.abs(turnedStairs(stairs, 23, wall(11), 20).turn - 20) < 0.01);
    assert.ok(Math.abs(turnedStairs(stairs, 113, wall(11), 20).turn - 110) < 0.01);
    assert.equal(turnedStairs(stairs, 23, wall(16), 20).turn, 23);
});

test('gym-map-stairs: the turning handle goes below when above is off the canvas', () => {
    const view = { s: 10, w: 300, h: 300, toS: p => [p[0] * 10, p[1] * 10] };
    near(stairHandles(view, stairs).knob, [100, 46]);
    near(stairHandles(view, { ...stairs, y: 3 }).knob, [100, 84]);
});
