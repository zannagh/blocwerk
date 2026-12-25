// The usage step of a count, and which holds are too small for their marks (usage-colours.js), run by node with no dependencies:
//
//     node --test test/js/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const window = {};
new Function('window', readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/usage-colours.js', import.meta.url), 'utf8'))(window);

const steps = [0, 1, 2, 4, 6].map(from => ({ from: from }));
const from = count => window.bwUsageColours.stepOf(count, steps).from;

test('every count has the step it reaches', () => {
    assert.deepEqual([0, 1, 2, 3, 4, 5, 6, 40].map(from), [0, 1, 2, 2, 4, 4, 6, 6]);
});

test('a hold without a count is used by none', () => {
    assert.equal(from(undefined), 0);
});

test('small on screen, a used hold is a plain dot and an unused one is left out', () => {
    // On a photo of 1000 x 500 css pixels a hold of 1.4 x 2.8 units is 14 x 14.
    const hold = (width, quiet) => ({ quiet: quiet, box: { width: width, height: width * 2 } });
    const holds = [hold(1.4, false), hold(1.39, false), hold(1.2, true), hold(1.19, true)];
    const parts = window.bwUsageColours.split(holds, { w: 1000, h: 500 });
    assert.deepEqual(parts.marked, [holds[0], holds[2]]);
    assert.deepEqual(parts.small, [holds[1]]);
});
