// The density rule of the gym map's dots (gym-map-density.js, docs/gym-map-density.md). Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { LARGE_RADIUS, releaseAt, MIN_RADIUS, SHARE, capAt, largeAt, marksAt, spacingOf } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-density.js';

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
    const cap = capAt(9, spacing);
    assert.ok(cap < 3 && cap >= MIN_RADIUS);
    assert.ok(2 * cap < spacing * 9, 'the gap between two dots is open');
    assert.equal(cap, SHARE * spacing * 9);
});

test('a cap never makes a dot smaller than the visible mark', () => {
    assert.equal(capAt(2, 0.05), MIN_RADIUS);
});

test('a sparse floor is not changed: its cap lies above the dot the zoom gives', () => {
    assert.ok(capAt(10, 3) > 2.75);
    assert.ok(capAt(20, 3) > 12);
});

test('dots are large (grade, tap) with room for them, and on any floor once zoomed in on it', () => {
    assert.equal(largeAt(25, 3, 12), true);
    assert.equal(largeAt(20.9, 3, 5), false);
    assert.equal(largeAt(10, 3, 5), false);
    // A dense floor whose whole shows at 26 px per unit: no grades there, nor with room for them (spacing 0.55) before 51,
    // but at twice the whole's scale on, whatever the spacing.
    assert.equal(largeAt(26, 0.55, 26), false);
    assert.equal(largeAt(40, 0.2, 26), false);
    assert.equal(largeAt(52, 0.2, 26), true);
    assert.equal(largeAt(52, 0.55, 26), true);
    assert.equal(largeAt(80, 0.05, 60), true);
    assert.equal(largeAt(21, 0.05, 0), true);
});

test('the release is twice the whole floor’s scale, at least 21 and at most 70', () => {
    assert.equal(releaseAt(0), 21);
    assert.equal(releaseAt(5), 21);
    assert.equal(releaseAt(26), 52);
    assert.equal(releaseAt(60), 70);
});

test('the cap gives way to the large dot as the zoom nears the release, with no jump', () => {
    const [spacing, whole] = [0.05, 26];
    assert.equal(capAt(52, spacing, whole), Infinity);
    assert.ok(Math.abs(capAt(51.999, spacing, whole) - LARGE_RADIUS) < 0.01);
    assert.equal(capAt(26, spacing, whole), MIN_RADIUS);
    assert.ok(capAt(45, spacing, whole) > capAt(35, spacing, whole));
});

test('the small marks show from a little beyond the whole floor on, and always where the whole is not known', () => {
    assert.equal(marksAt(10, 10), false);
    assert.equal(marksAt(11.4, 10), false);
    assert.equal(marksAt(11.6, 10), true);
    assert.equal(marksAt(3), true);
});
