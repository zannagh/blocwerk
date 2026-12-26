// gym-map-spot.js: the tap that sets a boulder's place, on a fake canvas. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mount } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-spot.js';

let watching = 0;
let due = [];
Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: f => due.push(f),
    cancelAnimationFrame() {},
    matchMedia: () => Object.assign(new EventTarget(), { matches: true }),
    getComputedStyle: () => ({ getPropertyValue: () => '#000' }),
    document: { documentElement: {}, fonts: { ready: Promise.resolve() } },
    ResizeObserver: class {
        observe() { watching++; }
        disconnect() { watching--; }
    },
    MutationObserver: class {
        observe() { watching++; }
        disconnect() { watching--; }
    },
});

const square = [[1, 1], [5, 1], [5, 5], [1, 5]];
const floor = { sectionId: 'a', width: 20, height: 20, outline: null, walls: [], labels: [], sections: [{ id: 'a', name: '', points: square, lines: [] }] };

/** A 300x220 canvas that records the circles drawn on it and their fills. */
function spot(opens = false) {
    const drawn = [];
    let arc = null;
    const g = new Proxy({ measureText: () => ({ width: 0 }) }, {
        get: (target, name) => target[name] ?? (name === 'arc' ? (x, y, radius) => { arc = { x, y, radius }; }
            : name === 'fill' ? () => { if (arc) { drawn.push({ ...arc, fill: target.fillStyle }); arc = null; } }
                : name === 'beginPath' ? () => { arc = null; } : () => {}),
    });
    const button = new EventTarget();
    const attributes = new Set();
    const parentElement = {
        querySelector: () => button,
        toggleAttribute: (name, on) => (on ? attributes.add(name) : attributes.delete(name)),
    };
    const canvas = Object.assign(new EventTarget(), {
        parentElement,
        getContext: () => g,
        getBoundingClientRect: () => ({ left: 10, top: 20, width: 300, height: 220 }),
    });
    const sent = [];
    const made = mount(canvas, { invokeMethodAsync: (...call) => sent.push(call) }, { ...floor, opens });
    const click = ([px, py]) => canvas.dispatchEvent(Object.assign(new Event('click'), { clientX: 10 + px, clientY: 20 + py }));
    const paint = () => {
        drawn.length = 0;
        made.view.draw();
        return drawn;
    };
    return { made, sent, click, paint, canvas, button, attributes };
}

test('gym-map-spot: a tap inside the section says where, one outside says nothing', () => {
    const { made, sent, click } = spot();
    click(made.view.toS([2, 4]));
    click(made.view.toS([5.8, 3]));
    click([2, 2]);
    assert.equal(sent.length, 1);
    const [name, x, y] = sent[0];
    assert.equal(name, 'SpotTapped');
    assert.ok(Math.abs(x - 2) < 1e-9 && Math.abs(y - 4) < 1e-9, `${x},${y}`);
});

test('gym-map-spot: the section is fitted with its margin inside the canvas', () => {
    const { made } = spot();
    const [left, top] = made.view.toS([-0.6, -0.6]);
    const [right, bottom] = made.view.toS([6.6, 6.6]);
    assert.ok(left >= 0 && top >= 0 && right <= 300 && bottom <= 220, `${[left, top, right, bottom]}`);
    assert.ok(Math.abs((left + right) / 2 - 150) < 1e-9);
});

test('gym-map-spot: a neighbour is cut to what the canvas shows, so that its name is written inside it', () => {
    const { made } = spot();
    made.floor = { ...floor, sections: [...floor.sections, { id: 'b', name: 'Long', points: [[6, 0], [8, 0], [8, 20], [6, 20]], lines: [] }] };
    const [, long] = made.shown().sections;
    for (const [x, y] of long.points.map(p => made.view.toS(p))) {
        assert.ok(x >= -2.01 && x <= 302.01 && y >= -2.01 && y <= 222.01, `${x},${y}`);
    }
});

test('gym-map-spot: the dot stands at the place in the fills given, and none without a place', () => {
    const { made, paint } = spot();
    assert.deepEqual(paint(), []);
    made.show(['#111', '#222', '#333', '#444'], [2, 4]);
    const dot = paint();
    assert.deepEqual(dot.map(d => d.fill), ['#111', '#222', '#333', '#444']);
    assert.deepEqual([dot[0].x, dot[0].y], made.view.toS([2, 4]));
    made.show(['#111'], null);
    assert.deepEqual(paint(), []);
});

test('gym-map-spot: one finger scrolls the page and moves nothing; the page is not zoomed by a pinch there', () => {
    const { made, canvas } = spot();
    const before = [made.view.x, made.view.y, made.view.s];
    const send = (type, props) => {
        const event = Object.assign(new Event(type, { cancelable: true }), { clientX: 100, clientY: 100, ...props });
        canvas.dispatchEvent(event);
        return event.defaultPrevented;
    };
    send('pointerdown', { pointerId: 1, button: 0 });
    send('pointermove', { pointerId: 1, clientX: 160 });
    const one = { touches: [{}], targetTouches: [{ clientX: 100, clientY: 100 }] };
    const kept = [send('touchstart', one), send('touchmove', one), send('contextmenu'), send('dblclick')];
    assert.deepEqual(kept, [false, false, false, false]);
    send('touchstart', { touches: [{}, {}], targetTouches: [{ clientX: 100, clientY: 100 }] });
    assert.deepEqual([send('gesturestart', { scale: 1 }), send('gesturechange', { scale: 2 })], [true, true]);
    assert.deepEqual([made.view.x, made.view.y, made.view.s], before);
    assert.equal(made.view.fingers.size, 0);
});

test('gym-map-spot: the wheel and a touchpad pinch move and zoom, a tap still says the right place, and dispose lets go', () => {
    const { made, sent, click, canvas } = spot();
    const held = watching;
    const wheel = (deltaX, deltaY, ctrlKey) => canvas.dispatchEvent(Object.assign(
        new Event('wheel', { cancelable: true }), { deltaX, deltaY, deltaMode: 0, ctrlKey, clientX: 160, clientY: 130 }));
    const s = made.view.s;
    wheel(0, -20, true);
    wheel(15, 10);
    assert.ok(made.view.s > s);
    click(made.view.toS([2, 4]));
    const [, x, y] = sent[0];
    assert.ok(Math.abs(x - 2) < 1e-9 && Math.abs(y - 4) < 1e-9, `${x},${y}`);

    made.dispose();
    const after = [made.view.x, made.view.y, made.view.s];
    wheel(15, 10);
    click(made.view.toS([2, 4]));
    assert.deepEqual([made.view.x, made.view.y, made.view.s], after);
    assert.equal(sent.length, 1);
    assert.equal(watching, held - 2);
});

test('gym-map-spot: two fingers zoom the map between them and move it, unless the page scrolls already', () => {
    const { made, canvas } = spot();
    const send = (type, cancelable, ...at) => {
        const targetTouches = at.map(([x, y]) => ({ clientX: 10 + x, clientY: 20 + y }));
        const event = Object.assign(new Event(type, { cancelable }), { touches: targetTouches, targetTouches });
        canvas.dispatchEvent(event);
        return event.defaultPrevented;
    };
    const { s } = made.view;
    send('touchstart', false, [100, 100], [200, 100]);
    send('touchmove', false, [50, 100], [250, 100]);
    assert.equal(made.view.s, s);

    const between = made.view.toW([150, 100]);
    assert.equal(send('touchstart', true, [100, 100], [200, 100]), true);
    assert.equal(send('touchmove', true, [80, 110], [230, 110]), true);
    assert.ok(Math.abs(made.view.s - s * 1.5) < 1e-9);
    const [x, y] = made.view.toS(between);
    assert.ok(Math.abs(x - 155) < 1e-9 && Math.abs(y - 110) < 1e-9, `${x},${y}`);

    send('touchend', true, [80, 110]);
    assert.equal(send('touchmove', true, [90, 150]), false);
    assert.ok(Math.abs(made.view.s - s * 1.5) < 1e-9);
});

const dot = { id: 'd1', at: [2, 2], fill: ['#3366dd'], grade: '6A' };

test('gym-map-spot: the dots are drawn large under the mark, and stay when none are sent', () => {
    const { made, paint } = spot();
    made.show(['#cc3333'], [4, 4], [dot]);
    made.show(['#cc3333'], [4, 4], null);
    const drawn = paint();
    assert.deepEqual(drawn.map(d => [d.fill, d.radius]), [['#3366dd', 13], ['#cc3333', 15]]);
    assert.deepEqual([drawn[0].x, drawn[0].y], made.view.toS([2, 2]));
});

test('gym-map-spot: where it opens, a tap near a dot opens it and places nothing; else a tap on a dot places', () => {
    const open = spot(true);
    open.made.show([], null, [dot]);
    const [x, y] = open.made.view.toS([2, 2]);
    open.click([x + 20, y]);
    open.click([x + 60, y + 60]);
    assert.deepEqual(open.sent, [['DotTapped', 'd1']]);

    const place = spot();
    place.made.show([], null, [dot]);
    place.click(place.made.view.toS([2, 2]));
    assert.equal(place.sent[0][0], 'SpotTapped');
});

test('gym-map-spot: "whole section" shows once the view was moved, and fits again', () => {
    const { made, paint, button, attributes } = spot(true);
    const home = [made.view.x, made.view.y, made.view.s];
    paint();
    assert.equal(attributes.has('data-away'), false);
    made.view.zoomAt([150, 110], 1.5);
    paint();
    assert.equal(attributes.has('data-away'), true);
    button.dispatchEvent(new Event('click'));
    paint();
    [made.view.x, made.view.y, made.view.s].forEach((v, i) => assert.ok(Math.abs(v - home[i]) < 1e-9, `${v} ${home[i]}`));
    assert.equal(attributes.has('data-away'), false);
});

test('gym-map-spot: climbing walls, mats and stairs are only drawn, a tap places anywhere in a slanted section', () => {
    const { sections, ...had } = floor;
    const points = [[1, 3], [6, 1], [11, 4], [9, 9], [5, 7], [2, 8]];
    Object.assign(floor, {
        sections: [{ ...sections[0], points }], climbing: [{ points: [[1, 3], [6, 1], [11, 4], [6, 3.5]] }],
        mats: [{ points: [[2, 5], [9, 5], [9, 12], [2, 12]] }], stairs: [{ x: 8, y: 6, width: 1, height: 2, turn: 30 }],
    });
    const { made, click, paint, sent } = spot();
    Object.keys(floor).forEach(key => delete floor[key]);
    Object.assign(floor, had, { sections });
    paint();
    [[6, 2], [3, 4.5], [4, 6], [8, 6], [5, 8]].forEach(p => click(made.view.toS(p)));
    assert.deepEqual(sent.map(([name, x, y]) => [name, +x.toFixed(3), +y.toFixed(3)]),
        [[6, 2], [3, 4.5], [4, 6], [8, 6]].map(p => ['SpotTapped', ...p]), 'the last is on the mats but not in the section');
});
