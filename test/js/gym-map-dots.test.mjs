// gym-map-dots.js and the words around the dots. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { CHECK, DONE_SHARE, dimmed, drawDot, nearest, radiusAt, shownDots, textOn } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-dots.js';
import { drawWords } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draw.js';

const view = (s, moving = false) => ({ s, moving, toS: p => [p[0] * s, p[1] * s] });
const dot = (id, section, x = 1, y = 1, fill = ['#cc3333']) => ({ id, section, at: [x, y], fill, grade: '6A' });
const floor = (more = {}) => ({ dots: [dot('1', 'a'), dot('2', 'b')], ...more });
const colours = { head: '#000000', floor: '#fbfaf7' };
const ids = dots => dots.map(d => d.id);

/* A context that notes what it is asked for. */
function context() {
    const did = [];
    const note = name => (...args) => did.push([name, ...args]);
    const g = { did, measureText: text => (did.push(['measure']), { width: text.length * 7 }) };
    for (const name of ['beginPath', 'moveTo', 'lineTo', 'arc', 'fill', 'stroke', 'fillText', 'strokeText', 'save', 'restore', 'translate', 'rotate', 'arcTo', 'closePath']) {
        g[name] = note(name);
    }
    return g;
}
const count = (g, name) => g.did.filter(d => d[0] === name).length;

const tapped = dots => ids(dots.filter(d => d.tap));

test('gym-map-dots: every dot shows; those of the open section, of a filter or zoomed in can be tapped', () => {
    assert.deepEqual(ids(shownDots(view(10), floor(), null)), ['1', '2']);
    assert.deepEqual(tapped(shownDots(view(10), floor(), null)), []);
    assert.deepEqual(tapped(shownDots(view(10), floor(), 'b')), ['2']);
    assert.deepEqual(tapped(shownDots(view(21), floor(), null)), ['1', '2']);
    assert.deepEqual(tapped(shownDots(view(10), floor({ filtered: true }), null)), ['1', '2']);
    assert.equal(nearest(shownDots(view(10), floor(), null), [10, 10], 22), null);
    assert.equal(nearest(shownDots(view(10), floor(), 'b'), [20, 20], 22).id, '2');
});

test('gym-map-dots: the whole floor has no small marks, only the dots that can be tapped', () => {
    const whole = { ...view(10), floorS: 10 };
    assert.deepEqual(ids(shownDots(whole, floor(), null)), []);
    assert.deepEqual(ids(shownDots(whole, floor(), 'b')), ['2']);
    assert.deepEqual(ids(shownDots(whole, floor({ filtered: true }), null)), ['1', '2']);
    assert.deepEqual(ids(shownDots({ ...view(12), floorS: 10 }, floor(), null)), ['1', '2']);
});

test('gym-map-dots: small zoomed out, growing smoothly into the large one', () => {
    assert.equal(radiusAt(4), 2.75);
    assert.equal(radiusAt(10), 2.75);
    assert.equal(radiusAt(21), 13);
    assert.equal(radiusAt(90), 13);
    let last = radiusAt(10);
    for (let s = 10.5; s <= 21; s += 0.5) {
        assert.ok(radiusAt(s) >= last && radiusAt(s) - last < 1.6, `jump at ${s}`);
        last = radiusAt(s);
    }
    assert.ok(shownDots(view(10), floor(), 'a').find(d => d.id === '1').r >= 7);
    assert.equal(shownDots(view(10), floor(), 'a').find(d => d.id === '2').r, 2.75);
});

test('gym-map-dots: large with the grade only when zoomed in', () => {
    for (const [s, grades] of [[20, 0], [21, 1]]) {
        const g = context();
        const [shown] = shownDots(view(s), floor(), 'a');
        drawDot(g, shown, colours);
        assert.equal(count(g, 'fillText'), grades);
    }
    assert.equal(shownDots(view(21), floor(), 'a')[0].r, 13);
});

test('gym-map-dots: a tiny dot has no checks and no dashes, and a thin rim', () => {
    const g = context();
    const lines = [];
    g.setLineDash = d => lines.push(d.length);
    Object.defineProperty(g, 'lineWidth', { set: w => lines.push(`w${w}`) });
    drawDot(g, { x: 0, y: 0, r: 2.75, large: false, grade: '6A', fill: ['#cc3333'], checks: 2, pale: true }, colours);
    assert.equal(count(g, 'lineTo'), 0);
    assert.equal(count(g, 'fillText'), 0);
    assert.ok(!lines.includes(2));
    assert.ok(lines.includes(`w${2.75 * 0.35}`));
});

test('gym-map-dots: several colours are four quarters, and the letters stand out', () => {
    const g = context();
    const fill = ['#cc3333', '#e6c800', '#33aa44', '#3366dd'];
    drawDot(g, { x: 0, y: 0, r: 13, large: true, grade: '6A', fill }, colours);
    assert.equal(count(g, 'fill'), 4);
    assert.equal(new Set(g.did.filter(d => d[0] === 'arc').map(d => d[4])).size, 4);
    assert.equal(count(g, 'strokeText'), 1);
    assert.equal(textOn('#cc3333'), '#ffffff');
    assert.equal(textOn('#e6c800'), '#14141f');
});

/* How far apart two #rrggbb are, as WCAG counts it. */
function contrast(a, b) {
    const light = c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16) / 255)
        .map(v => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4))
        .reduce((sum, v, i) => sum + v * [0.2126, 0.7152, 0.0722][i], 0);
    const [dark, bright] = [light(a), light(b)].sort((p, q) => p - q);
    return (bright + 0.05) / (dark + 0.05);
}

test('gym-map-dots: one check for a send, two for a flash, none for the rest, with and without the grade', () => {
    for (const large of [true, false]) {
        for (const [checks, marks] of [[undefined, 0], [0, 0], [1, 1], [2, 2]]) {
            const g = context();
            drawDot(g, { x: 0, y: 0, r: large ? 13 : 7, large, grade: '6C+', fill: ['#cc3333'], checks }, colours);
            // A mark is two strokes of the pen.
            assert.equal(count(g, 'lineTo'), marks * 2);
            assert.equal(count(g, 'fillText'), large ? 1 : 0);
        }
    }
});

test('gym-map-dots: a done one is dimmed towards the floor, and its words stay readable, light and dark', () => {
    assert.equal(dimmed('#ff0000', '#000000'), '#990000');
    for (const floorColour of ['#fbfaf7', '#1c1c2b']) {
        for (const fill of ['#cc3333', '#e6c800', '#33aa44', '#3366dd', '#f08a70', '#222222', '#f5f5f5', '#8844aa', '#808080']) {
            const pale = dimmed(fill, floorColour);
            assert.ok(contrast(textOn(pale), pale) >= 4.2, `${fill} on ${floorColour}`);
        }
    }
});

test('gym-map-dots: a pale one is fainter than a done one, has a dashed rim, and its words stay readable', () => {
    const dashes = dot => {
        const g = context();
        const set = [];
        g.setLineDash = d => set.push(d.length);
        drawDot(g, { x: 0, y: 0, r: 13, large: true, grade: '6C+', fill: ['#cc3333'], ...dot }, colours);
        return set;
    };
    assert.deepEqual(dashes({}), []);
    assert.deepEqual(dashes({ checks: 1 }), []);
    assert.deepEqual(dashes({ pale: true }), [2, 0]);
    assert.deepEqual(dashes({ pale: true, checks: 2 }), [2, 0]);
    for (const floorColour of ['#fbfaf7', '#1c1c2b']) {
        for (const fill of ['#cc3333', '#e6c800', '#33aa44', '#3366dd', '#f08a70', '#222222', '#f5f5f5', '#8844aa', '#808080']) {
            const pale = dimmed(fill, floorColour, 0.4);
            assert.ok(contrast(textOn(pale), pale) >= 4.2, `${fill} on ${floorColour}`);
        }
    }
});

test('gym-map-dots: the nearest within reach wins', () => {
    const dots = [{ id: 'far', x: 12, y: 0 }, { id: 'near', x: 4, y: 0 }];
    assert.equal(nearest(dots, [0, 0], 22).id, 'near');
    assert.equal(nearest(dots, [0, 0], 3), null);
});

const hall = () => ({ sections: [{ id: 'a', name: 'Slab', points: [[0, 0], [20, 0], [20, 10], [0, 10]], lines: [['9 boulders']] }], labels: [], walls: [] });

test('gym-map-dots: words keep clear of a dot', () => {
    const boxes = dots => {
        const memory = {};
        drawWords(context(), view(10), hall(), {}, { dots, memory });
        return memory.words.map(w => [w.spot[0] * 10, w.spot[1] * 10, w.w, w.h]);
    };
    const [[x, y]] = boxes([]);
    const [[u, v, w, h]] = boxes([{ x, y, r: 13 }]);
    assert.ok(Math.abs(u - x) >= w + 13 || Math.abs(v - y) >= h + 13, `${[u, v]} lies over the dot at ${[x, y]}`);
});

test('gym-map-dots: no search while the view moves, and a word that no longer fits is left out', () => {
    const [shown, memory, resting, moving] = [hall(), {}, context(), context()];
    drawWords(resting, view(10), shown, {}, { memory });
    drawWords(moving, view(8, true), shown, {}, { memory });
    assert.ok(count(resting, 'measure') > 0);
    assert.equal(count(moving, 'measure'), 0);
    assert.equal(count(moving, 'fillText'), 2);

    const small = context();
    drawWords(small, view(2, true), shown, {}, { memory });
    assert.equal(count(small, 'fillText'), 0);
});

test('gym-map-dots: a crowded floor zoomed in carries its grades and 13 px dots as a sparse floor does', () => {
    const crowded = { dots: Array.from({ length: 20 }, (_, i) => dot(String(i), 'a', i * 0.05, 0)) };
    const at = (s, whole) => shownDots({ ...view(s), floorS: whole }, crowded, null);
    assert.ok(at(26, 26).every(d => !d.large && d.r < 3));
    assert.ok(at(40, 26).every(d => !d.large && d.r < 13));
    assert.ok(at(52, 26).every(d => d.large && d.tap && d.r === 13));
    assert.ok(at(90, 26).every(d => d.large && d.r === 13));
    assert.ok(at(21, undefined).every(d => d.large && d.r === 13));
});

test('gym-map-dots: a done one keeps 70 % of its colour and gets a green check, any other dot is as before', () => {
    const fills = dot => {
        const g = context();
        const seen = [];
        let style = '';
        Object.defineProperty(g, 'fillStyle', { set: v => seen.push(v), get: () => style });
        const strokes = [];
        Object.defineProperty(g, 'strokeStyle', { set: v => strokes.push(v), get: () => '' });
        drawDot(g, { x: 0, y: 0, r: 13, large: false, grade: '6C+', fill: ['#cc3333'], ...dot }, colours);
        return { seen, strokes };
    };
    const plain = fills({});
    const done = fills({ checks: 1 });
    assert.equal(DONE_SHARE, 0.7);
    assert.deepEqual(plain.seen, ['#cc3333']);
    assert.deepEqual(plain.strokes, [colours.head]);
    assert.deepEqual(done.seen, [dimmed('#cc3333', colours.floor, 0.7)]);
    assert.equal(done.strokes.at(-1), CHECK);
});

test('gym-map-dots: no half dots of other sections beside the buttons over the map', () => {
    // Both dots are drawn at 21, 21; the button covers a corner of that spot.
    const over = more => ({ ...view(21), hooks: { over: () => [more] } });
    assert.deepEqual(ids(shownDots(over([0, 0, 15, 15]), floor(), 'a')), ['1'], 'the open section keeps its own');
    assert.deepEqual(ids(shownDots(over([0, 0, 15, 15]), floor(), null)), []);
    assert.deepEqual(ids(shownDots(over([40, 0, 60, 60]), floor(), null)), ['1', '2']);
    assert.deepEqual(ids(shownDots(over([0, 0, 15, 15]), floor({ filtered: true }), null)), ['1', '2'], 'what a filter found stays');
});
