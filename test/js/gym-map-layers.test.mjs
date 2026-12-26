// gym-map-layers.js and its place in gym-map-draw.js: what is drawn over what, on a fake canvas. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { drawFloor } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draw.js';
import { stairCorners, stepCount, wallWidth } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-layers.js';

const view = { s: 10, toS: p => [p[0] * 10, p[1] * 10], toW: p => [p[0] / 10, p[1] / 10] };
const colours = Object.fromEntries(['floor', 'older', 'line', 'head', 'mats', 'matsEdge', 'climb', 'climbEdge', 'stairs'].map(c => [c, c]));
const area = [[1, 3], [6, 1], [11, 4], [9, 9]];
const floor = { outline: area, sections: [{ id: 's', name: '', points: area, lines: [] }], labels: [], walls: [[[0, 0], [5, 0]]] };

/** The colours in the order in which they are filled and stroked. */
function drawn(shown) {
    const done = [];
    const g = new Proxy({ measureText: () => ({ width: 0 }) }, {
        get: (target, name) => target[name] ?? (name === 'fill' ? () => done.push(target.fillStyle)
            : name === 'stroke' ? () => done.push(`${target.strokeStyle} ${target.lineWidth}`) : () => {}),
    });
    drawFloor(g, view, shown, colours);
    return done;
}

test('gym-map-layers: mats lie under the sections, climbing walls and stairs over them, lines over all', () => {
    const parts = { mats: [{ points: area }], climbing: [{ points: area }], stairs: [{ x: 5, y: 5, width: 2, height: 3, turn: 30 }] };
    const thick = [{ points: [[0, 0], [5, 0]], thickness: 'thick' }];
    assert.deepEqual(drawn({ ...floor, ...parts, walls: thick }),
        ['floor', 'mats', 'matsEdge 1.2', 'older', 'line 1.4', 'climb', 'climbEdge 1.2', 'stairs', 'line 1.2', 'head 2.6', 'head 5.6000000000000005']);
    assert.deepEqual(drawn(floor), ['floor', 'older', 'line 1.4', 'head 2.6', 'head 3.5'], 'an old map is drawn as before');
});

test('gym-map-layers: stairs turn clockwise around their middle, and show fewer steps when small', () => {
    const turned = stairCorners({ x: 5, y: 5, width: 2, height: 4, turn: 90 }).map(p => p.map(n => Math.round(n * 1000) / 1000));
    assert.deepEqual(turned, [[7, 4], [7, 6], [3, 6], [3, 4]]);
    assert.deepEqual([[3, 20], [3, 5], [0.2, 5], [500, 40]].map(([height, scale]) => stepCount({ height }, scale)), [5, 3, 2, 60]);
});

test('gym-map-layers: a wall line is thin, normal or thick at every scale', () => {
    for (const s of [2, 10, 40]) {
        const [thin, normal, thick] = ['thin', undefined, 'thick'].map(thickness => wallWidth({ s }, { thickness }));
        assert.ok(thin < normal && normal < thick, `${s}: ${thin} ${normal} ${thick}`);
    }
});
