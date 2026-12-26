// gym-map-snap.js at 10 px per unit: what a point holds on to, in its order, and which lines cross.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { crosses, snapTo } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-snap.js';

const view = { s: 10, toS: p => [p[0] * 10, p[1] * 10], toW: p => [p[0] / 10, p[1] / 10] };
const floor = { outline: null, walls: [], sections: [{ id: 'a', points: [[10, 10], [20, 10], [20, 20]] }] };
const at = (p, options) => snapTo(view, floor, p, options);

test('gym-map-snap: the first point before a point, a point before a line, a line before straight', () => {
    assert.equal(at([110, 100], { first: [10, 10] }).kind, 'start');
    assert.deepEqual(at([110, 100]), { p: [10, 10], kind: 'point' });
    const edge = at([150, 108], { near: [[15.3, 0]] });
    assert.deepEqual([edge.kind, edge.p], ['edge', [15, 10]]);
    assert.deepEqual(at([155, 50], { near: [[15, 0], [0, 4.4]] }), { p: [15, 4.4], kind: '', guides: [[15, 0], [0, 4.4]] });
});

test('gym-map-snap: points within 16 px, lines within 12, straight within 8', () => {
    assert.equal(at([85, 100]).kind, 'point');
    assert.equal(at([83, 100]).kind, '');
    assert.equal(at([150, 89]).kind, 'edge');
    assert.equal(at([150, 87]).kind, '');
    assert.equal(at([157, 50], { near: [[15, 0]] }).p[0], 15);
    assert.equal(at([159, 50], { near: [[15, 0]] }).p[0], 15.9);
});

test('gym-map-snap: what moves with the finger is skipped, and holding on can be off', () => {
    assert.equal(at([110, 100], { skip: (kind, id, i) => id === 'a' && i === 0 }).kind, '');
    assert.deepEqual(at([110, 100], { on: false }), { p: [11, 10], kind: '' });
});

test('gym-map-snap: lines that cross, not those that only share a corner', () => {
    assert.ok(crosses([[0, 0], [4, 4], [4, 0], [0, 4]], true));
    assert.ok(!crosses([[0, 0], [4, 0], [4, 4], [0, 4]], true));
    assert.ok(crosses([[0, 0], [4, 0], [0, 4], [4, 4]], true));
    assert.ok(!crosses([[0, 0], [4, 0], [0, 4], [4, 4]], false), 'the closing line is not there yet');
});

test('gym-map-snap: a climbing wall holds on to the slanted lines and corners of a section, and a section to its corners', () => {
    const slanted = { outline: null, walls: [], mats: [], climbing: [{ id: 'c', points: [[4, 20], [9, 26], [2, 26]] }],
        sections: [{ id: 's', points: [[1, 3], [6, 1], [11, 4], [9, 9], [5, 7], [2, 8]] }] };
    const held = p => snapTo(view, slanted, p);
    assert.deepEqual(held([112, 47]), { p: [11, 4], kind: 'point' });
    const edge = held([84, 32]);          // near the line from 6, 1 to 11, 4
    assert.equal(edge.kind, 'edge');
    const [x, y] = edge.p;
    assert.ok(Math.abs((y - 1) - (x - 6) * 0.6) < 0.02, `${edge.p} is on the line`);
    assert.deepEqual(held([92, 263]), { p: [9, 26], kind: 'point' });
});
