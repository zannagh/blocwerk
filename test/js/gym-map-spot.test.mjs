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
function spot() {
    const drawn = [];
    let arc = null;
    const g = new Proxy({ measureText: () => ({ width: 0 }) }, {
        get: (target, name) => target[name] ?? (name === 'arc' ? (x, y, radius) => { arc = { x, y, radius }; }
            : name === 'fill' ? () => { if (arc) { drawn.push({ ...arc, fill: target.fillStyle }); arc = null; } }
                : name === 'beginPath' ? () => { arc = null; } : () => {}),
    });
    const canvas = Object.assign(new EventTarget(), {
        getContext: () => g,
        getBoundingClientRect: () => ({ left: 10, top: 20, width: 300, height: 220 }),
    });
    const sent = [];
    const made = mount(canvas, { invokeMethodAsync: (...call) => sent.push(call) }, floor);
    const click = ([px, py]) => canvas.dispatchEvent(Object.assign(new Event('click'), { clientX: 10 + px, clientY: 20 + py }));
    const paint = () => {
        drawn.length = 0;
        made.view.draw();
        return drawn;
    };
    return { made, sent, click, paint, canvas };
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

test('gym-map-spot: one finger scrolls the page: no pointer moves the map, a pinch there is left to the page', () => {
    const { made, canvas } = spot();
    const before = [made.view.x, made.view.y, made.view.s];
    const send = (type, props) => {
        const event = Object.assign(new Event(type, { cancelable: true }), { clientX: 100, clientY: 100, ...props });
        canvas.dispatchEvent(event);
        return event.defaultPrevented;
    };
    send('pointerdown', { pointerId: 1, button: 0 });
    send('pointermove', { pointerId: 1, clientX: 160 });
    send('touchstart', { touches: [{}, {}] });
    const kept = [send('gesturestart', { scale: 1 }), send('gesturechange', { scale: 2 }), send('contextmenu'), send('dblclick')];
    assert.deepEqual(kept, [false, false, false, false]);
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
