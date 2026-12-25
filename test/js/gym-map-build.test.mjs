// gym-map-build.js with gym-map-drag.js and -build-draw.js on a fake canvas of 200x100 at 10 px per unit of the floor.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Build } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-build.js';
import { Draft, toServer } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draft.js';

const frames = [];
Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: step => frames.push(step),
    cancelAnimationFrame() {},
    matchMedia: () => Object.assign(new EventTarget(), { matches: true }),
    ResizeObserver: class { observe() {} disconnect() {} },
    MutationObserver: class { observe() {} disconnect() {} },
    getComputedStyle: () => ({ getPropertyValue: () => '' }),
    document: { documentElement: {}, fonts: { ready: Promise.resolve() } },
});

const context = new Proxy({ measureText: text => ({ width: text.length * 7 }) }, { get: (on, name) => on[name] ?? (() => {}) });
const rect = (x, y, u, v) => [[x, y], [u, y], [u, v], [x, v]].map(([a, b]) => ({ x: a, y: b }));

function built(hooks) {
    const canvas = Object.assign(new EventTarget(), {
        getContext: () => context,
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 200, height: 100 }),
        setPointerCapture() {},
    });
    const changes = [];
    const draft = new Draft({
        floors: [{
            id: 'g', name: 'Ground', width: 20, height: 10, walls: [], labels: [{ id: 'l', text: 'Bar', x: 17, y: 8 }],
            sections: [{ id: 'a', points: rect(2, 2, 6, 6) }, { id: 'b', points: rect(6, 2, 10, 6) }],
        }],
    }, { sections: [{ id: 'a', name: 'A', boulders: 0 }, { id: 'b', name: 'B', boulders: 0 }], changed: () => changes.push(1) });
    const keys = new EventTarget();
    const lens = { classList: { toggle() {} }, style: {}, getContext: () => context };
    const build = new Build({ root: {}, canvas, lens }, draft, hooks, keys);
    Object.assign(build.view, { w: 200, h: 100, dpr: 1, s: 10, x: 0, y: 0 });
    const finger = (type, id, x, y) =>
        canvas.dispatchEvent(Object.assign(new Event(type), { pointerId: id, pointerType: 'mouse', clientX: x, clientY: y }));
    const tap = (x, y) => {
        finger('pointerdown', 1, x, y);
        finger('pointerup', 1, x, y);
    };
    const drag = (from, to) => {
        finger('pointerdown', 1, ...from);
        finger('pointermove', 1, ...to);
        finger('pointerup', 1, ...to);
    };
    const key = (name, { target, ...more } = {}) => {
        const event = Object.assign(new Event('keydown'), { key: name, ...more });
        if (target) {
            Object.defineProperty(event, 'target', { value: target });
        }
        keys.dispatchEvent(event);
    };
    return { build, draft, changes, finger, tap, drag, key };
}

const corner = (draft, section, i) => draft.floor.sections[section].points[i];

test('gym-map-build: a tap chooses a section or a label, an empty spot nothing', () => {
    const { draft, tap } = built();
    tap(40, 40);
    assert.deepEqual(draft.chosen, { kind: 'section', id: 'a' });
    tap(170, 80);
    assert.deepEqual(draft.chosen, { kind: 'label', id: 'l' });
    tap(130, 90);
    assert.equal(draft.chosen, null);
});

test('gym-map-build: a corner two sections share moves in both, as one step', () => {
    const { draft, tap, drag, changes } = built();
    tap(40, 40);
    drag([60, 60], [60, 80]);
    assert.deepEqual([corner(draft, 0, 2), corner(draft, 1, 3), changes.length], [[6, 8], [6, 8], 1]);
    draft.undo();
    assert.deepEqual([corner(draft, 0, 2), corner(draft, 1, 3)], [[6, 6], [6, 6]]);
});

test('gym-map-build: a point whose lines would cross goes back', () => {
    const told = [];
    const { draft, tap, drag, changes } = built({ answered: a => told.push(a) });
    tap(40, 40);
    drag([20, 20], [40, 90]);
    assert.deepEqual([corner(draft, 0, 0), changes.length], [[2, 2], 0]);
    assert.ok(told.at(-1).refused);
});

test('gym-map-build: a second finger cancels a drag, with no change and no step', () => {
    const { draft, tap, finger, changes } = built();
    tap(40, 40);
    const before = JSON.stringify(toServer(draft));
    for (const from of [[20, 20], [40, 40]]) {
        finger('pointerdown', 1, ...from);
        finger('pointermove', 1, from[0] + 50, from[1] + 20);
        assert.notEqual(JSON.stringify(draft.document.floors[0].sections[0].points), '[[2,2],[6,2],[6,6],[2,6]]');
        finger('pointerdown', 2, 150, 50);
        finger('pointerup', 2, 150, 50);
        finger('pointerup', 1, 0, 0);
        assert.deepEqual([JSON.stringify(toServer(draft)), changes.length, draft.canUndo], [before, 0, false]);
    }
});

test('gym-map-build: a shape and a label go with the finger and stay on the floor', () => {
    const { draft, tap, drag } = built();
    tap(40, 40);
    drag([40, 40], [40, 500]);
    assert.deepEqual(draft.floor.sections[0].points, [[2, 6], [6, 6], [6, 10], [2, 10]]);
    tap(170, 80);
    drag([170, 80], [150, 50]);
    assert.deepEqual(draft.floor.labels[0].at, [15, 5]);
});

test('gym-map-build: tapped points draw a section and its first point closes it', () => {
    const told = [];
    const { draft, tap, key } = built({ answered: a => told.push(a) });
    key('4');
    tap(120, 20);
    tap(180, 20);
    tap(180, 50);
    tap(125, 25);
    assert.equal(draft.drawing.points.length, 3);
    assert.equal(told.at(-1).asks, 'name');
});

test('gym-map-build: a tap on a chosen shape\'s line adds a point; a card over the map only shuts', () => {
    let covered = false;
    let shut = 0;
    const { draft, tap } = built({ covered: () => covered, shut: () => shut++ });
    tap(40, 40);
    tap(40, 20);
    assert.equal(draft.shape.points.length, 5);
    covered = true;
    tap(130, 90);
    assert.deepEqual([draft.chosen.id, shut], ['a', 1]);
});

test('gym-map-build: keys pick tools, undo, redo, remove and let go, but not while typing', () => {
    const { draft, tap, key } = built();
    tap(40, 40);
    tap(20, 20);
    key('Delete');
    assert.equal(draft.shape.points.length, 3);
    key('z', { ctrlKey: true });
    assert.equal(corner(draft, 0, 0)[1], 2);
    assert.equal(draft.floor.sections[0].points.length, 4);
    key('z', { metaKey: true, shiftKey: true });
    assert.equal(draft.floor.sections[0].points.length, 3);
    key('Escape');
    assert.equal(draft.chosen, null);
    key('3', { target: { closest: () => true } });
    assert.equal(draft.tool, 'move');
    key('3');
    tap(130, 80);
    tap(190, 90);
    key('Enter');
    assert.equal(draft.floor.walls.length, 1);
});

test('gym-map-build: the magnifier\'s clock ends with the finger', () => {
    const { build, finger } = built();
    build.draft.setTool('wall');
    finger('pointerdown', 1, 50, 50);
    frames.splice(0).forEach(step => step(0));
    assert.ok(build.finger && frames.length);
    finger('pointerup', 1, 50, 50);
    frames.splice(0).forEach(step => step(0));
    assert.equal(frames.length, 0);
});
