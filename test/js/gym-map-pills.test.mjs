// Where a section's name and number stand on the signed-in map (gym-map-pills.js place(), docs/gym-map-density.md).
// Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { drawPills, enters, nameVersions, place } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-pills.js';

const colours = { head: '#000', text: '#111', soft: '#222', floor: '#fff', line: '#ccc' };
const g = { font: '', measureText: text => ({ width: text.length * 7 }) };
const view = { toS: ([x, y]) => [x * 10, y * 10], toW: ([x, y]) => [x / 10, y / 10] };
const square = (x, y, w, h) => [[x, y], [x + w, y], [x + w, y + h], [x, y + h]];
const ring = points => points.map(p => view.toS(p));
const texts = word => word.lines.map(l => l.text).join(' | ');

test('a small section keeps its number: the name with the number, sticking out where it enters no other section, beats the name alone inside', () => {
    // Too small for the name and its number inside; free ground around it.
    const small = square(10, 10, 4, 3);
    const word = place(g, view, small, nameVersions('Kleine Platte', '0/6', colours), [], [ring(square(40, 40, 5, 5))]);
    assert.ok(texts(word).includes('0/6'), texts(word));
});

test('where the number would enter another section, the name alone inside is kept, and the number goes first', () => {
    const small = square(10, 10, 4, 3);
    // Neighbours on all sides, close: any version sticking out enters one.
    const around = [square(0, 0, 10, 40), square(14, 0, 30, 40), square(10, 0, 4, 10), square(10, 13, 4, 30)].map(ring);
    const word = place(g, view, small, nameVersions('Kleine Platte', '0/6', colours), [], around);
    assert.ok(word, 'a place is found');
    assert.ok(!texts(word).includes('0/6'), texts(word));
});

test('a section that has room keeps its name with its number inside', () => {
    const word = place(g, view, square(0, 0, 30, 20), nameVersions('Pilz', '0/18', colours), [], []);
    assert.ok(texts(word).includes('0/18') && !word.loose);
});

test('a thin band takes the number beside the name, inside the band', () => {
    const band = square(0, 0, 40, 3.2);
    const word = place(g, view, band, nameVersions('Traversenwand', '0/25', colours), [], [ring(square(10, 3.2, 10, 10))]);
    assert.equal(texts(word), 'Traversenwand \u00b7 0/25');
    assert.equal(word.loose, false);
});

test('a box crossing a thin band off its middle enters it, though no corner, no middle and no vertex of the band lies in the box', () => {
    const band = ring(square(0, 22, 100, 1)); // a band below the box's middle, wider than the box
    const box = [400, 150, 600, 250];
    assert.equal(enters([band], box), true);
    assert.equal(enters([ring(square(0, 25.1, 100, 1))], box), false);
});

test('no word leaves the frame: a name at the edge of the floor moves in, and has no place where the frame has no room', () => {
    // A narrow section on the floor's left edge (20 pixels wide); its name is wider.
    const edge = square(0, 10, 2, 20);
    const versions = nameVersions('Pilz', null, colours);
    const left = word => word.spot[0] * 10 - word.w;
    assert.ok(left(place(g, view, edge, versions, [])) < -3, 'without a frame it sticks out');
    const word = place(g, view, edge, versions, [], [], [-3, -3, 400, 400]);
    assert.equal(texts(word), 'Pilz');
    assert.ok(Math.abs(left(word) + 3) < 0.02, `starts at ${left(word)}`);
    assert.equal(place(g, view, edge, versions, [], [], [-3, -3, 15, 400]), null);
});

test('a section off the frame pulls no name in', () => {
    assert.equal(place(g, view, square(0, 10, 2, 20), nameVersions('Pilz', null, colours), [], [], [100, -3, 400, 400]), null);
});

/* What drawPills writes on a floor of two sections, each text with the alpha it is written at. */
function written(s, { open = null, dots = [], memory = {}, h = 600 } = {}) {
    const said = [];
    const canvas = new Proxy({ globalAlpha: 1, font: '', measureText: text => ({ width: text.length * 7 }) }, {
        get: (own, key) => (key in own ? own[key] : key === 'fillText' ? text => said.push([text, own.globalAlpha]) : () => {}),
    });
    const at = { s, wholeS: 10, w: 900, h, toS: ([x, y]) => [x * s, y * s], toW: ([x, y]) => [x / s, y / s] };
    const floor = {
        width: 40, height: 30, walls: [], labels: [],
        sections: [{ id: 'a', name: 'Pilz', count: '0/9', points: square(1, 1, 12, 12) }, { id: 'b', name: 'Dach', count: '0/4', points: square(20, 1, 12, 12) }],
    };
    drawPills(canvas, at, floor, colours, { dots, memory, open: floor.sections.find(q => q.id === open) });
    return said;
}

test('an open section has its own name and number in full at any zoom, and no other name shows', () => {
    for (const s of [10, 16, 26]) {
        assert.deepEqual(written(s, { open: 'a' }), [['Pilz', 1], ['0/9', 1]], `at ${s}`);
    }
    assert.deepEqual(written(10, { open: 'a', h: 200 }), [['Pilz', 1], ['0/9', 1]], 'on a phone on its side too');
});

test('without an open section every name shows on the whole floor, half faded on the way in, and none close up', () => {
    assert.deepEqual(written(10).map(([text]) => text).sort(), ['0/4', '0/9', 'Dach', 'Pilz']);
    assert.ok(written(16).length === 4 && written(16).every(([, alpha]) => alpha > 0 && alpha < 1));
    assert.deepEqual(written(26), []);
});

test('a section closed while the map moves gives the others their names back', () => {
    const memory = {};
    written(10, { open: 'a', memory });
    assert.equal(written(10, { memory }).length, 4);
});

test('the open section\'s name covers none of its dots, and is left out where there is no room', () => {
    const row = (from, to) => Array.from({ length: 40 }, (_, i) => ({ x: 26 + (i % 8) * 40, y: from + Math.floor(i / 8) * ((to - from) / 4), r: 13 }));
    const dots = row(120, 330);
    assert.deepEqual(written(26, { open: 'a', dots }).map(([text]) => text), ['Pilz', '0/9'], 'above the dots');
    assert.deepEqual(written(26, { open: 'a', dots: [{ x: 450, y: 300, r: 900 }] }), []);
});
