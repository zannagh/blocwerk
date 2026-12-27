// gym-map-view.js: a resize seen by the observer is handled in the next frame, never inside the observer's own callback
// (WebKit reports "ResizeObserver loop completed with undelivered notifications" otherwise). Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { View } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-view.js';

const frames = [];
let notify = null;
Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: run => frames.push(run),
    cancelAnimationFrame() {},
    matchMedia: () => ({ matches: true }),
    ResizeObserver: class {
        constructor(callback) { notify = callback; }
        observe() {}
        disconnect() {}
    },
});

function made() {
    const box = { left: 0, top: 0, width: 400, height: 300 };
    const canvas = Object.assign(new EventTarget(), {
        getContext: () => ({ setTransform() {}, clearRect() {} }),
        getBoundingClientRect: () => box,
        setPointerCapture() {},
    });
    const sizes = [];
    const view = new View(canvas, { tap() {}, draw() {}, away() {}, resized: () => sizes.push(box.width) });
    view.size = [100, 100];
    return { view, box, sizes };
}

test('gym-map-view: the observer resizes in the next frame, once for several notices', () => {
    const { view, box, sizes } = made();
    view.resize();
    assert.deepEqual(sizes, [400]);
    frames.length = 0;

    box.width = 500;
    notify();
    notify();
    assert.deepEqual(sizes, [400], 'nothing is resized inside the observer\'s callback');
    assert.equal(frames.length, 1, 'one frame is asked for, however many notices');

    frames.shift()();
    assert.deepEqual(sizes, [400, 500]);

    box.width = 600;
    notify();
    assert.equal(frames.length, 1, 'a later notice asks again');
});
