// Which hold a tap on the wall page picks where two overlap (hold-tap-hit.js), run by node with no dependencies:
//
//     node --test test/js/
//
// The lists come as the photo is drawn, back to front (HoldStackOrder.cs, tested in HoldStackOrderTests.cs): the
// hold on top is the one picked, as in the editors, where the browser gives the tap to what is drawn last.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const window = {};
new Function('window', readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/hold-tap-hit.js', import.meta.url), 'utf8'))(window);

const circle = (r, on = null) => ({ x: 5000, y: 5000, r, p: null, s: on });
const picked = items => window.bwHoldHit.findAt(items, 5000, 5000, 0.1, 0.1);

test('a small hold on a large one is picked', () => {
    assert.equal(picked([circle(400), circle(100)]), 1);
});

test('of two holds of one size the one drawn on top is picked', () => {
    assert.equal(picked([circle(200), circle(200)]), 1);
});

test('what sits on a hold is picked before it, also when it is larger', () => {
    assert.equal(picked([circle(100), circle(400, 0)]), 1);
});

test('a small hold beside a stack is picked before the stacked one it overlaps', () => {
    assert.equal(picked([circle(400), circle(200, 0), circle(100)]), 2);
});
