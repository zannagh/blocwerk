// gym-map-sheet.js: the sheet's steps and where a drag ends. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { closes, height, next, snap } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-sheet.js';

test('gym-map-sheet: a tap on the grip steps low, half, full and round again', () => {
    assert.deepEqual(['low', 'half', 'full'].map(next), ['half', 'full', 'low']);
});

test('gym-map-sheet: low is fixed, half is capped, full leaves a strip of the map', () => {
    assert.deepEqual(['low', 'half', 'full'].map(at => height(at, 600)), [74, 336, 592]);
    assert.equal(height('half', 1000), 420);
});

test('gym-map-sheet: a drag ends at the nearest step', () => {
    assert.equal(snap('low', 400, 326, 800), 'half');
    assert.equal(snap('low', 700, 626, 800), 'full');
    assert.equal(snap('full', 100, -692, 800), 'low');
});

test('gym-map-sheet: past 40 px it goes one step further instead of falling back', () => {
    assert.equal(snap('half', 470, 50, 800), 'full');
    assert.equal(snap('half', 370, -50, 800), 'low');
    assert.equal(snap('full', 792, 50, 800), 'full');
});

test('gym-map-sheet: a short drag falls back', () => {
    assert.equal(snap('half', 430, 10, 800), 'half');
    assert.equal(snap('half', 380, -40, 800), 'half');
});

test('gym-map-sheet: without anything to show it has no height, and a tap on the grip never leads there', () => {
    assert.equal(height('none', 600), 0);
    assert.ok(!['low', 'half', 'full'].map(next).includes('none'));
});

test('gym-map-sheet: a section closes once dragged below its head, a boulder and the filter with any real drag down', () => {
    assert.equal(closes('section', 60, -300), false);
    assert.equal(closes('section', 51, -300), true);
    for (const shows of ['boulder', 'filter']) {
        assert.equal(closes(shows, 200, -40), false);
        assert.equal(closes(shows, 200, -41), true);
        assert.equal(closes(shows, 400, 120), false);
    }
});
