// The density rule of the gym map's dots (gym-map-density.js, docs/gym-map-density.md). Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { LARGE_RADIUS, MIN_RADIUS, SHARE, capAt, largeAt, spacingOf } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-density.js';

const row = (n, gap) => Array.from({ length: n }, (_, i) => [i * gap, 0]);

test('the spacing is how close the closer tenth of the dots stand, not the mean', () => {
    // Ten dots 2 apart and ten of them in a tight clump 0.5 apart.
    const places = [...row(10, 2).map(([x]) => [x, 50]), ...row(10, 0.5)];
    assert.equal(spacingOf(places), 0.5);
    assert.equal(spacingOf(row(10, 2)), 2);
});

test('a floor with fewer than two dots, or dots on one spot, has no spacing and no cap', () => {
    assert.equal(spacingOf([]), Infinity);
    assert.equal(spacingOf([[1, 1]]), Infinity);
    assert.equal(spacingOf([[1, 1], [1, 1]]), Infinity);
    assert.equal(capAt(20, Infinity), Infinity);
});

test('a dense floor caps its dots below the ones the zoom gives, and two capped dots do not touch', () => {
    const spacing = 0.55;
    const cap = capAt(29, spacing);
    assert.ok(cap < 6 && cap >= MIN_RADIUS);
    assert.ok(2 * cap < spacing * 29, 'the gap between two dots is open');
    assert.equal(cap, SHARE * spacing * 29);
});

test('a cap never makes a dot smaller than the visible mark', () => {
    assert.equal(capAt(2, 0.05), MIN_RADIUS);
});

test('a sparse floor is not changed: its cap lies above the dot the zoom gives', () => {
    assert.ok(capAt(10, 3) > 2.75);
    assert.ok(capAt(21, 3) > 13);
});

test('dots are large (grade, tap) only with the scale for it and room for them, and a dense floor gets them by zooming in', () => {
    assert.equal(largeAt(25, 0.55, 21), false);
    assert.equal(largeAt(25, 3, 21), true);
    assert.equal(largeAt(22, 1.3, 21), true);
    assert.equal(largeAt(10, 3, 21), false);
    assert.ok(capAt(80, 0.55) >= LARGE_RADIUS);
    assert.equal(largeAt(80, 0.55, 21), true);
});
