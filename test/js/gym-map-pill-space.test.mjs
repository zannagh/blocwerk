// Where a visitor's pill may move to, on a section whose box is much larger than its shape (gym-map-pill-space.js decide()).
// Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { decide } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-pill-space.js';

const rect = (left, top, right, bottom) => ({ left, top, right, bottom });
const name = rect(90, 5, 130, 17); // 12 px high, in a band 20 px high
const band = [[0, 0], [200, 0], [200, 20], [0, 20]];
const shapeAndBox = ring => ({ left: 0, top: 0, right: 200, bottom: 200, ring });
// Something of another section covers the pill's own place and the first steps either way.
const blocked = [rect(80, -50, 140, 30)];

test('a pill moves only to a place in or beside its own shape, not anywhere in a box the shape winds through', () => {
    const where = decide({ name, count: null, section: shapeAndBox(band) }, blocked);
    assert.equal(where.dy, 0, 'it stays rather than standing 30 px below its band');
});

test('without the shape it moves within the box as before', () => {
    const where = decide({ name, count: null, section: shapeAndBox(null) }, blocked);
    assert.ok(where.dy > 20, `moved ${where.dy}`);
});

test('a place beside its shape is taken when it is clear', () => {
    const where = decide({ name, count: null, section: shapeAndBox(band) }, [rect(80, -50, 140, 8)]);
    assert.ok(Math.abs(where.dy - 9.6) < 1e-9, `moved ${where.dy}`);
});

test('where the server put the pill is kept with its number, though that spot lies off a winding shape', () => {
    const name = rect(90, 105, 130, 117);
    const count = rect(95, 119, 125, 131);
    // An L: the pill stands at the middle of its box, in the notch of the L, 80 px from the shape.
    const ell = [[0, 0], [200, 0], [200, 20], [20, 20], [20, 200], [0, 200]];
    const where = decide({ name, count, section: shapeAndBox(ell) }, []);
    assert.equal(where.dy, 0);
    assert.notEqual(where.layout.count, null, 'the number stays');
});

test('a pill with a number moves up or down only within its shape', () => {
    const name = rect(90, 5, 130, 17);
    const count = rect(95, 19, 125, 31);
    const where = decide({ name, count, section: shapeAndBox(band) }, [rect(80, -50, 140, 40)]);
    assert.equal(where.dy, 0);
});

test('a pill over the edge of the floor moves in by what it stands out, on either side', () => {
    const at = floor => decide({ name, count: null, section: null }, [], floor).dx;
    assert.equal(at(rect(100, 0, 300, 200)), 10);
    assert.equal(at(rect(0, 0, 120, 200)), -10);
    assert.equal(Math.abs(at(rect(0, 0, 200, 200))), 0);
    assert.equal(at(null), 0);
});

test('a pill wider than the floor stays, and one moved in still gives way to the others', () => {
    assert.equal(decide({ name, count: null, section: null }, [], rect(100, 0, 120, 200)).dx, 0);
    // Its own place is free, but not the one the edge moves it to.
    const where = decide({ name, count: null, section: null }, [rect(134, 5, 150, 17)], rect(100, 0, 300, 200));
    assert.equal(where.dx, 10);
    assert.notEqual(where.dy, 0);
});

test('a number that would hang over the lower edge of the floor stands beside its name', () => {
    const at = rect(90, 170, 130, 182);
    const count = rect(100, 184, 120, 196);
    const section = { left: 40, top: 150, right: 240, bottom: 190, ring: null };
    const where = decide({ name: at, count, section }, [], rect(0, 0, 300, 190));
    assert.equal(where.dy, 0);
    assert.equal(where.layout.count[0], 34, 'to the right of the name');
    assert.notEqual(decide({ name: at, count, section }, [], rect(0, 0, 300, 200)).layout.count[0], 34, 'under it where there is room');
});
