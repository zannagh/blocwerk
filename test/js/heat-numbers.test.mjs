// Which of the wall page's heat map numbers fit (heat-numbers.js), run by node with no dependencies:
//
//     node --test test/js/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const window = {};
new Function('window', readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/heat-numbers.js', import.meta.url), 'utf8'))(window);

const hold = (x, y, c, r = 0.01) => ({ x: x, y: y, r: r, c: c });
const chosen = (holds, width = 400, height = 400) => window.bwHeatNumbers.choose(holds, width, height, c => String(c).length * 7.5);
const counts = list => list.map(n => n.c);

test('of two numbers that would touch, the busier hold keeps its own', () => {
    assert.deepEqual(counts(chosen([hold(0.5, 0.5, 2), hold(0.53, 0.5, 7)])), [7]);
});

test('zoomed in, the other one comes too, at the same size', () => {
    const near = chosen([hold(0.5, 0.5, 2), hold(0.53, 0.5, 7)], 1600, 1600);
    assert.deepEqual(counts(near), [7, 2]);
    assert.deepEqual(near.map(n => n.radius), [10, 10]);
});

test('with the same count the larger hold goes first', () => {
    const [first] = chosen([hold(0.5, 0.5, 3, 0.01), hold(0.51, 0.5, 3, 0.02)]);
    assert.ok(first.x > 0.52 * 400);
});

test('no two numbers touch on a crowded photo that is wider than high', () => {
    const wall = Array.from({ length: 800 }, (_, i) => hold((i % 40) / 40, Math.floor(i / 40) / 20, 1 + (i % 120)));
    const list = chosen(wall, 390, 260);
    assert.ok(list.length > 50, `${list.length}`);
    for (const [i, a] of list.entries()) {
        assert.ok(a.x >= a.radius && a.x <= 390 - a.radius && a.y >= a.radius && a.y <= 260 - a.radius, 'whole on the photo');
        for (const b of list.slice(i + 1)) {
            assert.ok(Math.hypot(a.x - b.x, a.y - b.y) >= a.radius + b.radius, `${a.c} and ${b.c}`);
        }
    }
});

test('a number of any length lies inside its disc, line and all', () => {
    for (const [count, width] of [[8, 9], [12, 14], [27, 17], [120, 24]]) {
        const [disc] = window.bwHeatNumbers.choose([hold(0.5, 0.5, count)], 400, 400, () => width);
        assert.ok(Math.hypot(width / 2, 4.7) <= disc.radius - 0.75, `${count} in ${disc.radius}`);      // digits of 13 px are 9.4 high
    }
});
