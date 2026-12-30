// The suggested pull directions in the wall editor without its overlay: outlines read from it, and where the arrows stand
// (wall-pull-suggestions.js; the rule itself: pull-arrow-fit.test.mjs). Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { pathsOf, placesOf, ringOf, shapesOf } from '../../src/Blocwerk.Web/wwwroot/js/wall-pull-suggestions.js';

const W = 1000, H = 500;        // the overlay is 100 by 100, whatever the photo's shape
const of = attributes => name => attributes[name] ?? null;
const circle = (id, cx, cy, r = 2) => ({ id, ring: ringOf('circle', of({ cx, cy, r })) });
const right = (x, y, mark = 'sure') => ({ x, y, dx: .05, dy: 0, mark });
const place = (rings, suggested, chosen = null, width = W, height = H) =>
    placesOf(shapesOf(rings, new Map(Object.entries(suggested)), width, height), chosen, width, height);

test('an outline is read as it stands on the overlay', () => {
    assert.deepEqual(ringOf('polygon', of({ points: '1,2 3,4 5.5,6' })), [[1, 2], [3, 4], [5.5, 6]]);
    assert.deepEqual(ringOf('rect', of({ x: '1', y: '2', width: '3', height: '4' })), [[1, 2], [4, 2], [4, 6], [1, 6]]);
    assert.equal(ringOf('polygon', of({ points: '' })), null);
    assert.equal(ringOf('path', of({ d: 'M0 0' })), null);
    circle('a', 50, 50).ring.forEach(([x, y]) => assert.ok(Math.abs(Math.hypot(x - 50, y - 50) - 2) < 1e-9));
});

test('directions are those of the photo, not of the stretched overlay', () => {
    const [{ ux, uy }] = place([circle('a', 50, 50)], { a: { x: .5, y: .5, dx: .03, dy: .06, mark: 'sure' } });
    assert.ok(Math.abs(ux - Math.SQRT1_2) < 1e-9 && Math.abs(uy - Math.SQRT1_2) < 1e-9);
});

test('only holds with a suggestion get a mark, and each mark its kind', () => {
    const rings = [circle('a', 20, 50), circle('b', 50, 50), circle('c', 80, 50), circle('d', 50, 90)];
    const places = place(rings, { a: right(.2, .5), b: right(.5, .5, 'unsure'), c: right(.8, .5, 'none') });
    assert.deepEqual(places.map(p => [p.id, p.mark]), [['a', 'sure'], ['b', 'unsure'], ['c', 'none']]);
});

test('without room an arrow is left out, comes back when the photo is larger, and is there for the chosen hold', () => {
    const rings = [circle('a', 50, 50), circle('b', 54.6, 50)], suggested = { a: right(.5, .5) };
    assert.equal(place(rings, suggested).length, 0);
    assert.equal(place(rings, suggested, null, W * 8, H * 8).length, 1);
    const [chosen] = place(rings, suggested, 'a');
    assert.equal(chosen.chosen, true);
});

test('what a hold sits on is not in its way', () => {
    const rings = [circle('volume', 50, 50, 15), circle('a', 50, 50)];
    assert.equal(place(rings, { a: right(.5, .5) }).length, 1);
});

test('shafts and heads are drawn apart, so that a dashed arrow has a whole head', () => {
    const places = place([circle('a', 20, 50), circle('b', 50, 50)], { a: right(.2, .5), b: right(.5, .5) });
    const { shafts, heads } = pathsOf(places);
    assert.equal(shafts.split('M').length - 1, 2);
    assert.equal(heads.split('L').length - 1, 4);
    assert.doesNotMatch(shafts + heads, /NaN/);
});
