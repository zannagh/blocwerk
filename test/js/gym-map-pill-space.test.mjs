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
