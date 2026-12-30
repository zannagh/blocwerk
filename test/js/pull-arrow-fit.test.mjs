// Where a suggested pull arrow stands (pull-arrow-fit.js): clear of the other holds, shorter or gone where there is no room.
// Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { arrowLines, edgeAt, fitArrow as fit, unitOf } from '../../src/Blocwerk.Web/wwwroot/js/pull-arrow-fit.js';

const DOWN = { x: 0, y: 1 };
const PHOTO = { width: 1000, height: 1000 };
const fitArrow = (shape, shapes, unit, always = false, photo = PHOTO) => fit(shape, shapes, unit, photo, always);
const near = (a, b) => assert.ok(Math.abs(a - b) < 1e-9, `${a} is not ${b}`);

/** A square hold, 40 wide unless said otherwise. */
function hold(id, x, y, mark = null, { half = 20, volume = false } = {}) {
    const box = [x - half, y - half, x + half, y + half], [x0, y0, x1, y1] = box;
    return { id, x, y, r: half, box, rings: [[[x0, y0], [x1, y0], [x1, y1], [x0, y1]]], volume, pull: mark && { ...DOWN, mark } };
}

/** How long the arrow of `shape`, pulled down, is with a neighbour whose upper side is at `top`; null: left out. */
const lengthAbove = (shape, top) => fitArrow(shape, [shape, hold(2, 100, top + 20)], 1)?.length ?? null;

test('an arrow starts outside its own outline and is as long as the hold is large, within limits', () => {
    const arrow = fitArrow(hold(1, 100, 100, 'sure'), [], 1);
    assert.deepEqual([arrow.x, arrow.y, arrow.length, arrow.head], [100, 124.5, 17, 6.4]);
    assert.equal(fitArrow(hold(1, 100, 100, 'sure', { half: 5 }), [], 1).length, 15);
    assert.equal(fitArrow(hold(1, 100, 100, 'unsure', { half: 5 }), [], 1).length, 23);
    assert.equal(fitArrow(hold(1, 100, 100, 'sure', { half: 90 }), [], 1).length, 27);
});

test('a neighbour in the way makes it shorter, and a close one leaves it out', () => {
    // It starts at 124.5: tips at 141.5, 138.1, 134.7 and, at its shortest, 134.5, each with 2.5 of air below.
    const shape = hold(1, 100, 100, 'sure');
    assert.equal(lengthAbove(shape, 145), 17);
    near(lengthAbove(shape, 142), 17 * .8);
    near(lengthAbove(shape, 138), 17 * .6);
    near(lengthAbove(shape, 137.1), 10);
    assert.equal(lengthAbove(shape, 136), null);
    assert.equal(lengthAbove(shape, 121), null);
});

test('no arrow gets shorter than the shortest that can be read; dashes need more', () => {
    // It starts at 112.5, and is 23 long where there is room.
    const small = hold(1, 100, 100, 'unsure', { half: 8 });
    assert.equal(lengthAbove(small, 140), 23);
    near(lengthAbove(small, 135), 23 * .8);
    assert.equal(lengthAbove(small, 131.5), 16);
    assert.equal(lengthAbove(small, 130), null);
});

test('a neighbour beside the shaft counts too, by the air around the line and the head', () => {
    const shape = hold(1, 100, 100, 'sure'), beside = left => [shape, hold(2, left + 20, 140)];
    assert.equal(fitArrow(shape, beside(101), 1), null);
    assert.equal(fitArrow(shape, beside(110), 1).length, 17);
});

test('an arrow inside a large neighbour is left out, one on a volume is not', () => {
    const shape = hold(1, 100, 100, 'sure');
    assert.equal(fitArrow(shape, [shape, hold(2, 100, 100, null, { half: 200 })], 1), null);
    assert.equal(fitArrow(shape, [shape, hold(2, 100, 100, null, { half: 200, volume: true })], 1).length, 17);
});

test('zoomed in, the same lengths on the screen need less of the photo, so more fits', () => {
    const shape = hold(1, 100, 100, 'sure'), shapes = [shape, hold(2, 100, 152)];
    assert.equal(fitArrow(shape, shapes, 1), null);
    assert.notEqual(fitArrow(shape, shapes, 1 / 4), null);
});

test('the edge of the photo is like a neighbour: the arrow gets shorter, or is left out', () => {
    // Down from 124.5: tips at 141.5, 138.1, 134.7 and, at its shortest, 134.5, each with 2.5 of air to the edge.
    const shape = hold(1, 100, 100, 'sure');
    const length = height => fitArrow(shape, [shape], 1, false, { width: 1000, height })?.length ?? null;
    assert.equal(length(144), 17);
    near(length(143), 17 * .8);
    near(length(138), 17 * .6);
    near(length(137.1), 10);
    assert.equal(length(136), null);
    assert.equal(fitArrow(shape, [shape], 1, true, { width: 1000, height: 136 }).length, 17);
});

test('the head keeps clear of the edge beside it too, and so does the "?"', () => {
    const beside = (mark, width) => { const shape = hold(1, 100, 100, mark); return fitArrow(shape, [shape], 1, false, { width, height: 1000 }); };
    assert.equal(beside('sure', 108).length, 17);   // a barb reaches 5.12 to the side
    assert.equal(beside('sure', 105), null);
    assert.equal(beside('none', 110).mark, 'none');
    assert.equal(beside('none', 109), null);
});

test('the chosen hold has its full arrow whatever lies there', () => {
    const shape = hold(1, 100, 100, 'sure'), shapes = [shape, hold(2, 100, 141)];
    assert.equal(fitArrow(shape, shapes, 1), null);
    assert.equal(fitArrow(shape, shapes, 1, true).length, 17);
});

test('the "?" stands below the hold, or nowhere', () => {
    const shape = hold(1, 100, 100, 'none'), shapes = [shape, hold(2, 100, 155)];
    assert.deepEqual(fitArrow(shape, [shape], 1), { mark: 'none', x: 100, y: 130, r: 7.5 });
    assert.equal(fitArrow(shape, shapes, 1), null);
    assert.equal(fitArrow(shape, shapes, 1, true).mark, 'none');
    assert.equal(fitArrow(hold(1, 100, 100), [], 1), null);
});

test('the edge is the far side of the outline, also where the centre lies outside of it', () => {
    near(edgeAt(hold(1, 100, 100), 1, 0), 20);
    near(edgeAt(hold(1, 100, 100), Math.SQRT1_2, Math.SQRT1_2), 20 * Math.SQRT2);
    const bay = { ...hold(1, 100, 100), rings: [[[110, 80], [130, 80], [130, 120], [110, 120]]] };
    near(edgeAt(bay, 1, 0), 30);
    near(edgeAt(bay, -1, 0), 20); // nothing that way: the radius
});

test('the head ends at the tip, with a barb on each side', () => {
    const { shaft, head } = arrowLines({ x: 0, y: 0, ux: 0, uy: 1, length: 10, head: 5 });
    assert.deepEqual(shaft, [[0, 0], [0, 10]]);
    assert.deepEqual(head, [[-4, 5], [0, 10], [4, 5]]);
});

test('lines and arrows are smaller where the holds are small; volumes say nothing about that', () => {
    assert.equal(unitOf([hold(1, 0, 0, null, { half: 15 })], 1), 1);
    assert.equal(unitOf([hold(1, 0, 0, null, { half: 3 })], 1), .55);
    assert.equal(unitOf([hold(1, 0, 0, null, { half: 90 })], 2), 1.15 / 2);
    assert.equal(unitOf([hold(1, 0, 0, null, { half: 15 }), hold(2, 0, 0, null, { half: 400, volume: true })], 1), 1);
    assert.equal(unitOf([], 2), .5);
});
