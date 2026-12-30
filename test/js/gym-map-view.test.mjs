// gym-map-view.js: pan, pinch, tap and fitting on a fake canvas. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { View } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-view.js';

let observing = 0;
Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: () => 1,
    cancelAnimationFrame() {},
    matchMedia: () => ({ matches: true }),
    ResizeObserver: class {
        observe() { observing++; }
        disconnect() { observing--; }
    },
});

/** A view of a 100x100 floor on a 400x300 canvas, at 10 px per unit from the left top. */
function view() {
    const box = { left: 0, top: 0, width: 400, height: 300 };
    const sizes = [];
    const canvas = Object.assign(new EventTarget(), {
        getContext: () => ({ setTransform() {}, clearRect() {} }),
        getBoundingClientRect: () => box,
        setPointerCapture() {},
    });
    const taps = [];
    const made = new View(canvas, { tap: p => taps.push(p), draw() {}, away() {}, resized: () => sizes.push(box.width) });
    made.size = [100, 100];
    made.resize();
    const finger = (type, id, x, y) =>
        canvas.dispatchEvent(Object.assign(new Event(type), { pointerId: id, pointerType: 'mouse', clientX: x, clientY: y }));
    return { view: made, taps, finger, box, sizes };
}

const near = (actual, expected) => actual.forEach((v, i) => assert.ok(Math.abs(v - expected[i]) < 1e-9, `${actual} is not ${expected}`));

test('gym-map-view: zoomAt keeps the floor\'s point under the finger, within its bounds', () => {
    const { view: v } = view();
    const under = v.toW([100, 80]);
    v.zoomAt([100, 80], 2);
    assert.equal(v.s, 20);
    near(v.toW([100, 80]), under);
    v.zoomAt([100, 80], 1000);
    assert.equal(v.s, 90);
    v.zoomAt([100, 80], 0.0001);
    assert.equal(v.s, 4);
});

test('gym-map-view: hold keeps the middle of the canvas on the floor', () => {
    const { view: v } = view();
    [v.x, v.y] = [-5000, 5000];
    v.hold();
    near(v.toW([200, 150]), [100, 0]);
});

test('gym-map-view: fit centres the box in what the insets leave', () => {
    const { view: v } = view();
    v.fit([0, 0, 10, 10], [40, 10, 100, 30]);
    assert.equal(v.s, 16);
    near(v.toS([0, 0]), [130, 40]);
    near(v.toS([10, 10]), [290, 200]);
});

test('gym-map-view: a tap calls the hook', () => {
    const { taps, finger } = view();
    finger('pointerdown', 1, 50, 60);
    finger('pointerup', 1, 50, 60);
    assert.deepEqual(taps, [[50, 60]]);
});

test('gym-map-view: a drag moves the floor and is no tap', () => {
    const { view: v, taps, finger } = view();
    finger('pointerdown', 1, 50, 60);
    finger('pointermove', 1, 80, 70);
    finger('pointerup', 1, 80, 70);
    near([v.x, v.y], [30, 10]);
    assert.deepEqual(taps, []);
});

test('gym-map-view: with a second finger neither lifting is a tap', () => {
    const { taps, finger } = view();
    finger('pointerdown', 1, 50, 60);
    finger('pointerdown', 2, 90, 60);
    finger('pointerup', 2, 90, 60);
    finger('pointerup', 1, 50, 60);
    assert.deepEqual(taps, []);
});

test('gym-map-view: a pinch zooms about its middle', () => {
    const { view: v, finger } = view();
    finger('pointerdown', 1, 100, 150);
    finger('pointerdown', 2, 300, 150);
    finger('pointermove', 1, 100, 150);
    const under = v.toW([200, 150]);
    finger('pointermove', 2, 500, 150);
    assert.equal(v.s, 20);
    near(v.toW([300, 150]), under);
});

test('gym-map-view: a canvas that was hidden is fitted again, though it comes back as large as before', () => {
    const { view: v, box, sizes } = view();
    Object.assign(box, { width: 0, height: 0 });
    v.resize();
    assert.deepEqual(sizes, [400]);
    Object.assign(box, { width: 400, height: 300 });
    v.resize();
    assert.deepEqual(sizes, [400, 400]);
});

/* A view whose grab hook gives a drag, and what that drag is told. */
function grabbing(live = false) {
    const made = view();
    const told = [];
    made.view.hooks.grab = () => ({ live, move: p => told.push(p), end: () => told.push('end'), cancel: () => told.push('cancel') });
    return { ...made, told };
}

test('gym-map-view: what is grabbed moves with the finger, not the floor', () => {
    const { view: v, finger, told, taps } = grabbing();
    finger('pointerdown', 1, 50, 60);
    finger('pointermove', 1, 52, 60);
    finger('pointermove', 1, 80, 70);
    finger('pointerup', 1, 80, 70);
    assert.deepEqual([told, v.x, taps], [[[80, 70], 'end'], 0, []]);
});

test('gym-map-view: what was grabbed and not moved is a tap, unless the drag is live', () => {
    const still = grabbing();
    still.finger('pointerdown', 1, 50, 60);
    still.finger('pointerup', 1, 50, 60);
    assert.deepEqual([still.told, still.taps], [['cancel'], [[50, 60]]]);
    const live = grabbing(true);
    live.finger('pointerdown', 1, 50, 60);
    live.finger('pointermove', 1, 51, 60);
    live.finger('pointerup', 1, 51, 60);
    assert.deepEqual([live.told, live.taps], [[[51, 60], 'end'], []]);
});

test('gym-map-view: a second finger or a lost one cancels the drag once', () => {
    for (const end of [['pointerdown', 2], ['pointercancel', 1]]) {
        const { finger, told, taps } = grabbing(true);
        finger('pointerdown', 1, 50, 60);
        finger(...end, 90, 60);
        finger('pointerup', 2, 90, 60);
        finger('pointerup', 1, 50, 60);
        assert.deepEqual([told, taps], [['cancel'], []]);
    }
});

test('gym-map-view: dispose ends the listeners and the observer', () => {
    const { view: v, taps, finger } = view();
    const before = observing;
    v.dispose();
    finger('pointerdown', 1, 50, 60);
    finger('pointerup', 1, 50, 60);
    assert.deepEqual(taps, []);
    assert.equal(observing, before - 1);
});

test('gym-map-view: a floor smaller than the free part of the canvas stays in the middle of it, however it is pushed', () => {
    const { view: map } = view();
    map.hooks.free = () => [40, 0, 100, 0];
    // 100 units at 1 px: 100 x 100 in a free part of 400 x 160.
    map.least = 0.1;
    map.s = 1;
    map.x = 390;
    map.y = 250;
    map.hold();
    near([map.x, map.y], [150, 70]);
    map.zoomAt([200, 100], 1);
    near([map.x, map.y], [150, 70]);
});

test('gym-map-view: the floor is whole as fitted, and not when a part is fitted or it was moved', () => {
    const { view: v } = view();
    assert.equal(v.whole(), false);
    v.fit([0, 0, 100, 100]);
    assert.equal(v.whole(), true);
    v.zoomAt([200, 150], 2);
    assert.equal(v.whole(), false);
    v.fit([0, 0, 10, 10], [0, 0, 0, 0], false, 60, true);
    assert.equal(v.whole(), false);
});

test('gym-map-view: as a page of a carousel one finger leaves the whole floor where it is, a mouse moves it', () => {
    const { view: v } = view();
    v.hooks.pages = () => true;
    v.size = [400, 400];
    const drag = pointerType => {
        v.fit([0, 0, 100, 100]);
        const x = v.x;
        const send = (type, at) => v.canvas.dispatchEvent(Object.assign(new Event(type), { pointerId: 5, pointerType, clientX: at, clientY: 100 }));
        send('pointerdown', 200);
        send('pointermove', 150);
        send('pointerup', 150);
        return v.x - x;
    };
    assert.equal(drag('touch'), 0);
    assert.equal(drag('mouse'), -50);
    v.hooks.pages = () => false; // side by side: no page to turn
    assert.equal(drag('touch'), -50);
});
