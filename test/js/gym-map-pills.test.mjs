// gym-map-pills.js: where the sections' pills and the floor's labels go, at 7 px a character. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { drawPills as drawWords, nameAlpha } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-pills.js';

const view = (s = 10) => ({ s, toS: p => [p[0] * s, p[1] * s] });
const rect = (x, y, u, v) => [[x, y], [u, y], [u, v], [x, v]];
const section = (id, name, points, count = `${id}:9`) => ({ id, name, points, count });
const colours = { head: '#000000', text: '#222222', floor: '#fbfaf7', line: '#999999', soft: '#666666' };

/** Draws the floor and returns each written text with the box it covers on the screen, and the pills behind them. */
function words(floor, { s = 10, chosen } = {}) {
    const written = [];
    const pills = [];
    const saved = [];
    let at = { x: 0, y: 0 };
    const g = {
        globalAlpha: 1,
        save: () => saved.push({ ...at }),
        restore: () => { at = saved.pop(); },
        translate: (x, y) => { at = { x, y }; },
        rotate: () => { throw new Error('words stand upright'); },
        measureText: text => ({ width: text.length * 7 }),
        beginPath() {},
        moveTo: (x, y) => pills.push([at.x + x, at.y + y]),
        arcTo() {},
        closePath() {},
        fill() {},
        stroke() {},
        fillText(text, _, down) {
            const [w, h] = [text.length * 7, parseFloat(this.font.split(' ')[1])];
            written.push({ text, alpha: this.globalAlpha, box: [at.x - w / 2, at.y + down - h / 2, at.x + w / 2, at.y + down + h / 2] });
        },
    };
    drawWords(g, view(s), { sections: [], labels: [], walls: [], ...floor }, colours, { dots: [], memory: {}, chosen });
    return { written, pills };
}

const texts = ({ written }) => written.map(w => w.text);

test('gym-map-draw: no two texts overlap, also over sections that do', () => {
    const shape = rect(1, 1, 21, 13);
    const drawn = words({
        sections: [section('a', 'Slab', shape), section('b', 'Roof', shape)],
        labels: [{ text: 'Desk', at: [11, 7] }, { text: 'Door', at: [30, 3] }, { text: 'Stairs', at: [30, 8] }],
        walls: [[[25, 8], [35, 8]]],
    });
    assert.ok(['Slab', 'Roof', 'Door'].every(t => texts(drawn).includes(t)), `${texts(drawn)}`);
    assert.ok(!texts(drawn).includes('Desk'), 'a label under a section\'s words is left out');
    assert.ok(!texts(drawn).includes('Stairs'), 'a label on a wall is left out');
    for (const [i, { text, box: a }] of drawn.written.entries()) {
        for (const { text: other, box: b } of drawn.written.slice(i + 1)) {
            assert.ok(a[0] >= b[2] || a[2] <= b[0] || a[1] >= b[3] || a[3] <= b[1], `${text} lies over ${other}`);
        }
    }
});

test('gym-map-draw: a name stands in a pill with its number under it, upright', () => {
    const drawn = words({ sections: [section('a', 'Slab', rect(0, 0, 20, 10), '11/21')] });
    assert.deepEqual(texts(drawn), ['Slab', '11/21']);
    assert.equal(drawn.pills.length, 2);
    const [name, count] = drawn.written;
    assert.ok(count.box[1] >= name.box[3], 'the number is under the name');
});

test('gym-map-draw: the days of a section are not written on the map', () => {
    assert.ok(texts(words({ sections: [section('a', 'Slab', rect(0, 0, 20, 10))] })).every(t => !/old|ago|day/.test(t)));
});

test('gym-map-draw: a name in a narrow section sticks out over its edge instead of being left out', () => {
    const narrow = words({ sections: [section('a', 'Overhang', rect(10, 0, 12, 40))] });
    assert.ok(texts(narrow).includes('Overhang'), `${texts(narrow)}`);
    const { box } = narrow.written.find(w => w.text === 'Overhang');
    assert.ok(box[0] < 100 || box[2] > 120, 'wider than its section');
});

test('gym-map-draw: a long name that fits goes inside its section', () => {
    const drawn = words({ sections: [section('a', 'Overhang Cave', rect(0, 0, 30, 20))] });
    for (const { text, box } of drawn.written) {
        assert.ok(box[0] >= 0 && box[1] >= 0 && box[2] <= 300 && box[3] <= 200, `${text} at ${box}`);
    }
});

test('gym-map-draw: pills of near sections do not overlap, and one that has no room is left out', () => {
    const sections = [section('a', 'Slab', rect(0, 0, 3, 3)), section('b', 'Roof', rect(3, 0, 6, 3)), section('c', 'Cave', rect(0, 3, 3, 6))];
    const { written } = words({ sections });
    for (const [i, { text, box: a }] of written.entries()) {
        for (const { text: other, box: b } of written.slice(i + 1)) {
            assert.ok(a[0] >= b[2] || a[2] <= b[0] || a[1] >= b[3] || a[3] <= b[1], `${text} lies over ${other}`);
        }
    }
});

test('gym-map-draw: the chosen section is written like the others', () => {
    const sections = [section('a', 'Slab', rect(0, 0, 20, 10)), section('b', 'Roof', rect(30, 0, 50, 10))];
    assert.deepEqual(texts(words({ sections }, { chosen: 'a' })), ['Slab', 'a:9', 'Roof', 'b:9']);
});

test('gym-map-draw: names fade away as the dots take over, labels stay', () => {
    const floor = { sections: [section('a', 'Slab', rect(0, 0, 40, 20))], labels: [{ text: 'Desk', at: [50, 10] }] };
    assert.equal(nameAlpha(12), 1);
    assert.equal(nameAlpha(16), 0.5);
    assert.equal(nameAlpha(20), 0);
    // Relative to the whole floor's view of the screen: full there, whatever that scale is.
    for (const whole of [3, 12, 18, 40]) {
        assert.equal(nameAlpha(whole, whole), 1, `at ${whole}`);
        assert.ok(nameAlpha(Math.max(20, whole * 1.8), whole) === 0 && nameAlpha(Math.max(16, whole * 1.5), whole) < 1);
    }
    assert.deepEqual(words(floor, { s: 12 }).written.map(w => w.alpha), [1, 1, 1]);
    assert.ok(words(floor, { s: 16 }).written.filter(w => w.text !== 'Desk').every(w => w.alpha === 0.5));
    assert.deepEqual(texts(words(floor, { s: 20 })), ['Desk']);
});
