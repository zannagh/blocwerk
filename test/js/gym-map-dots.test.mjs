// gym-map-dots.js and the words around the dots. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { dimmed, drawDot, nearest, shownDots, textOn } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-dots.js';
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
    for (const name of ['beginPath', 'moveTo', 'lineTo', 'arc', 'fill', 'stroke', 'fillText', 'strokeText', 'save', 'restore', 'translate', 'rotate']) {
        g[name] = note(name);
    }
    return g;
}
const count = (g, name) => g.did.filter(d => d[0] === name).length;

test('gym-map-dots: the open section\'s show, all of them once zoomed in, each match of a filter', () => {
    assert.deepEqual(ids(shownDots(view(10), floor(), null)), []);
    assert.deepEqual(ids(shownDots(view(10), floor(), 'b')), ['2']);
    assert.deepEqual(ids(shownDots(view(21), floor(), null)), ['1', '2']);
    assert.deepEqual(ids(shownDots(view(10), floor({ filtered: true }), null)), ['1', '2']);
});

test('gym-map-dots: large with the grade only when zoomed in', () => {
    for (const [s, r, grades] of [[20, 7, 0], [21, 13, 1]]) {
        const g = context();
        const [shown] = shownDots(view(s), floor(), 'a');
        drawDot(g, shown, colours);
        assert.equal(shown.r, r);
        assert.equal(count(g, 'fillText'), grades);
    }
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
