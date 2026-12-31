// gym-map-wheel.js on a View: the wheel and Safari's gestures on a fake canvas. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { View } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-view.js';

Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: () => 1,
    cancelAnimationFrame() {},
    matchMedia: () => ({ matches: true }),
    ResizeObserver: class { observe() {} disconnect() {} },
    getComputedStyle: element => ({ overflowY: element.overflowY }),
});

const still = { scrollHeight: 300, clientHeight: 300 };

/** A view of a 100x100 floor on a 400x300 canvas, fitted as a whole at 2.8 px per unit. page: what scrolls around it. */
function view(hooks = {}, { parent = null, page = still } = {}) {
    globalThis.document = { scrollingElement: page };
    const canvas = Object.assign(new EventTarget(), {
        parentElement: parent,
        getContext: () => ({ setTransform() {}, clearRect() {} }),
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 400, height: 300 }),
        setPointerCapture() {},
    });
    const taps = [];
    const made = new View(canvas, { tap: p => taps.push(p), draw() {}, away() {}, resized() {}, ...hooks });
    // The floor reaches further than what is fitted, so it is not held in the middle.
    made.size = [200, 200];
    made.resize();
    made.fit([0, 0, 100, 100]);
    const send = (type, props) => {
        const event = Object.assign(new Event(type, { cancelable: true }), props);
        canvas.dispatchEvent(event);
        return event.defaultPrevented;
    };
    const wheel = (deltaX, deltaY, more = {}) => send('wheel', { deltaX, deltaY, deltaMode: 0, clientX: 100, clientY: 80, ...more });
    const gesture = (name, scale) => send(`gesture${name}`, { scale, clientX: 100, clientY: 80 });
    const touches = count => send(count ? 'touchstart' : 'touchend', { touches: Array(count).fill({}) });
    const finger = (type, x, y) => send(type, { pointerId: 1, pointerType: 'mouse', button: 0, clientX: x, clientY: y });
    return { view: made, taps, wheel, gesture, touches, finger };
}

const near = (actual, expected) => actual.forEach((v, i) => assert.ok(Math.abs(v - expected[i]) < 1e-9, `${actual} is not ${expected}`));
const where = v => [v.x, v.y, v.s];

test('gym-map-wheel: a plain wheel moves the map and keeps the scale', () => {
    const { view: v, wheel, finger, taps } = view();
    const [x, y, s] = where(v);
    assert.equal(wheel(30, -20), true);
    near(where(v), [x - 30, y + 20, s]);
    finger('pointerdown', 50, 60);
    finger('pointerup', 50, 60);
    assert.deepEqual(taps, [[50, 60]]);
});

test('gym-map-wheel: lines and pages are turned into pixels', () => {
    const { view: v, wheel } = view();
    const [x, y, s] = where(v);
    wheel(1, 2, { deltaMode: 1 });
    near(where(v), [x - 16, y - 32, s]);
    wheel(0, -0.25, { deltaMode: 2 });
    near(where(v), [x - 16, y - 32 + 75, s]);
});

test('gym-map-wheel: with ctrl or cmd it zooms, the floor\'s point staying under the pointer', () => {
    for (const key of ['ctrlKey', 'metaKey']) {
        const { view: v, wheel } = view();
        const [under, s] = [v.toW([100, 80]), v.s];
        assert.equal(wheel(0, -10, { [key]: true }), true);
        near([v.s], [s * Math.exp(0.12)]);
        near(v.toW([100, 80]), under);
    }
});

test('gym-map-wheel: one notch of a mouse wheel zooms no more than 40 pixels do', () => {
    const { view: v, wheel } = view();
    const s = v.s;
    wheel(0, -500, { ctrlKey: true });
    near([v.s], [s * Math.exp(0.48)]);
    wheel(0, 3, { ctrlKey: true, deltaMode: 1 });
    near([v.s], [s]);
});

test('gym-map-wheel: gestures zoom at the pointer by the change of their scale', () => {
    const { view: v, gesture } = view();
    const [under, s] = [v.toW([100, 80]), v.s];
    assert.equal(gesture('start', 1), true);
    gesture('change', 1.5);
    assert.equal(gesture('change', 2), true);
    assert.equal(gesture('end', 2), true);
    near([v.s], [s * 2]);
    near(v.toW([100, 80]), under);
    gesture('start', 1);
    gesture('change', 0.5);
    near([v.s], [s]);
});

test('gym-map-wheel: with fingers on the glass a gesture is the pointers\' pinch already', () => {
    const { view: v, gesture, touches } = view();
    const before = where(v);
    touches(2);
    assert.equal(gesture('start', 1), true);
    assert.equal(gesture('change', 2), true);
    near(where(v), before);
    touches(0);
    gesture('start', 1);
    gesture('change', 2);
    near([v.s], [before[2] * 2]);
});

test('gym-map-wheel: a wheel under a held pointer moves what it holds there, and the release is no tap', () => {
    const { view: v, wheel, gesture, finger, taps } = view();
    const told = [];
    v.hooks.grab = () => ({ live: false, move: p => told.push(p), end: () => told.push('end'), cancel: () => told.push('cancel') });
    finger('pointerdown', 50, 60);
    wheel(10, 0);
    gesture('start', 1);
    gesture('change', 1.2);
    finger('pointerup', 50, 60);
    assert.deepEqual([told, taps], [[[50, 60], [50, 60], 'end'], []]);
});

test('gym-map-wheel: a wheel while the mouse holds the floor itself is no tap either', () => {
    const { wheel, finger, taps } = view();
    finger('pointerdown', 50, 60);
    wheel(0, 10);
    finger('pointerup', 50, 60);
    assert.deepEqual(taps, []);
});

const long = { scrollHeight: 900, clientHeight: 300 };

test('gym-map-wheel: the whole floor on a page that scrolls leaves a plain wheel to the page', () => {
    for (const around of [{ page: long }, { parent: { ...long, overflowY: 'auto', parentElement: null } }]) {
        const { view: v, wheel } = view({ scrolls: true }, around);
        const before = where(v);
        assert.equal(wheel(0, 40), false);
        assert.equal(wheel(3, -40), false);
        assert.equal(wheel(40, 3), true, 'sideways is never the browser\'s back');
        near(where(v), before);
        assert.equal(wheel(0, -10, { ctrlKey: true }), true);
        assert.ok(v.s > before[2]);
        assert.equal(wheel(0, 40), true, 'zoomed, the wheel is the map\'s');
    }
});

test('gym-map-wheel: else the wheel moves the map: nothing to scroll, a part shown, or the builder', () => {
    // One after the other: each view sets what the document scrolls.
    const part = () => {
        const made = view({ scrolls: true }, { page: long });
        made.view.fit([0, 0, 10, 10], [0, 0, 0, 0], false, 60, true);
        return made;
    };
    const cases = [
        () => view({ scrolls: true }),
        () => view({ scrolls: true }, { parent: { ...long, overflowY: 'visible', parentElement: null } }),
        () => view({ scrolls: true }, { page: { ...long, overflowY: 'hidden' } }),
        () => view({ scrolls: true }, { page: { ...long, overflowY: 'clip' } }),
        () => view({}, { page: long }),
        part,
    ];
    for (const make of cases) {
        const { view: v, wheel } = make();
        const y = v.y;
        assert.equal(wheel(0, 10), true);
        near([v.y], [y - 10]);
    }
});

test('gym-map-wheel: as a page of a carousel the whole floor leaves a sideways wheel to it, and zoomed it does not', () => {
    const { view: v, wheel } = view({ scrolls: true, pages: () => true });
    const before = where(v);
    assert.equal(wheel(40, 3), false);
    near(where(v), before);
    wheel(0, -10, { ctrlKey: true });
    const x = v.x;
    assert.equal(wheel(40, 3), true);
    assert.ok(v.x < x);

    const beside = view({ scrolls: true, pages: () => false });
    assert.equal(beside.wheel(40, 3), true, 'side by side nothing is turned');
});
