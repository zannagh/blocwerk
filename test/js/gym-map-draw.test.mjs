// gym-map-draw.js: where the words of a floor go, at 7 px a character. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { drawFloor, drawWords } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draw.js';

const view = { toS: p => [p[0] * 10, p[1] * 10] };
const rect = (x, y, u, v) => [[x, y], [u, y], [u, v], [x, v]];
const section = (id, name, points) => ({ id, name, points, lines: [[`9 in ${id}`], [`${id}:9`]] });

/** Draws the floor and returns each written text with the box it covers on the screen. */
function words(floor, chosen) {
    const written = [];
    const saved = [];
    let at = { x: 0, y: 0, turned: false };
    const g = {
        save: () => saved.push({ ...at }),
        restore: () => { at = saved.pop(); },
        translate: (x, y) => { at = { ...at, x, y }; },
        rotate: () => { at.turned = true; },
        measureText: text => ({ width: text.length * 7 }),
        fillText(text, _, down) {
            const [w, h] = [text.length * 7, parseFloat(this.font.split(' ')[1])];
            const [x, y, wide, high] = at.turned ? [at.x + down, at.y, h, w] : [at.x, at.y + down, w, h];
            written.push({ text, box: [x - wide / 2, y - high / 2, x + wide / 2, y + high / 2] });
        },
    };
    drawWords(g, view, { sections: [], labels: [], walls: [], ...floor }, {}, chosen);
    return written;
}

const texts = written => written.map(w => w.text);

test('gym-map-draw: no two texts overlap, also over sections that do', () => {
    const shape = rect(1, 1, 21, 13);
    const written = words({
        sections: [section('a', 'Slab', shape), section('b', 'Roof', shape)],
        labels: [{ text: 'Desk', at: [11, 7] }, { text: 'Door', at: [30, 3] }, { text: 'Stairs', at: [30, 8] }],
        walls: [[[25, 8], [35, 8]]],
    });
    assert.ok(['Slab', 'Roof', 'Door'].every(t => texts(written).includes(t)), `${texts(written)}`);
    assert.ok(!texts(written).includes('Desk'), 'a label under a section\'s words is left out');
    assert.ok(!texts(written).includes('Stairs'), 'a label on a wall is left out');
    for (const [i, { text, box: a }] of written.entries()) {
        for (const { text: other, box: b } of written.slice(i + 1)) {
            assert.ok(a[0] >= b[2] || a[2] <= b[0] || a[1] >= b[3] || a[3] <= b[1], `${text} lies over ${other}`);
        }
    }
});

test('gym-map-draw: no text leaves its section', () => {
    const written = words({ sections: [section('a', 'Overhang Cave', rect(0, 0, 8, 8))] });
    assert.ok(texts(written).includes('Overhang'), `${texts(written)}`);
    for (const { text, box } of written) {
        assert.ok(box[0] >= 0 && box[1] >= 0 && box[2] <= 80 && box[3] <= 80, `${text} at ${box}`);
    }
});

test('gym-map-draw: a name that fits nowhere is left out', () => {
    assert.deepEqual(texts(words({ sections: [section('a', 'Slab', rect(0, 0, 1, 1))] })), []);
    assert.deepEqual(texts(words({ sections: [section('a', 'Slab', rect(0, 0, 3, 3))] })), ['a:9']);
});

test('gym-map-draw: the chosen section is written like the others', () => {
    const sections = [section('a', 'Slab', rect(0, 0, 20, 10)), section('b', 'Roof', rect(30, 0, 50, 10))];
    assert.deepEqual(texts(words({ sections }, 'a')), ['Slab', '9 in a', 'Roof', '9 in b']);
});

// The map builder and the spot page call drawFloor as they did: plain names at every zoom, no pills.
test('gym-map-draw: drawFloor without pills writes the plain names, also zoomed in far, and draws no pill', () => {
    for (const s of [10, 40]) {
        const written = [];
        const arcs = [];
        const g = new Proxy({ measureText: text => ({ width: text.length * 7 }), fillText: text => written.push(text), arcTo: () => arcs.push(1) }, {
            get: (on, name) => on[name] ?? (() => {}),
            set: () => true,
        });
        const floor = { sections: [{ id: 'a', name: 'Slab', points: rect(0, 0, 40, 30), lines: [] }], labels: [], walls: [], mats: [], climbing: [], stairs: [] };
        drawFloor(g, { s, toS: p => [p[0] * s, p[1] * s] }, floor, { head: '#000', text: '#222', floor: '#fff', line: '#999' }, null, {});
        assert.ok(written.includes('Slab'), `at ${s}: ${written}`);
        assert.equal(arcs.length, 0, 'no pill');
    }
});

test('gym-map-draw: a section as SectionCanvas sends it, without lines, still gets its name', () => {
    // SectionCanvas.Drawing() sends id, name and points only; the words of a 1.22.0 floor read lines.
    const written = words({ sections: [{ id: 'a', name: 'Cave', points: rect(1, 1, 21, 13) }] });
    assert.ok(texts(written).includes('Cave'), `${texts(written)}`);
});
