// swipe-delete.js: which drags are the row's, where it settles, and what a tap does afterwards.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

// The edge of the screen is edge-swipe.js's, loaded here as the page loads it.
const window = {};
vm.runInNewContext(readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/edge-swipe.js', import.meta.url), 'utf8'), { window });
globalThis.bwEdgeSwipe = window.bwEdgeSwipe;

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/swipe-delete.js', import.meta.url), 'utf8');
const { BIN_PX, axisOf, offsetFor, settlesOpen, attach } =
    await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

function element() {
    const attributes = new Set();
    const listeners = {};
    return {
        style: {},
        listeners,
        clicks: 0,
        focused: false,
        click() { this.clicks++; },
        focus() { this.focused = true; },
        hasAttribute: name => attributes.has(name),
        setAttribute: name => attributes.add(name),
        removeAttribute: name => attributes.delete(name),
        toggleAttribute: (name, on) => (on ? attributes.add(name) : attributes.delete(name)),
        passive: {},
        // A passive listener's preventDefault is ignored, as in a browser; the boolean form is capture and never passive.
        addEventListener(type, handler, options) {
            listeners[type] = handler;
            this.passive[type] = typeof options === 'object' && options.passive === true;
        },
        removeEventListener: type => { delete listeners[type]; }
    };
}

function row() {
    const content = element();
    const bin = element();
    const doc = { ...element(), defaultView: { innerWidth: 375 } };
    const root = Object.assign(element(), {
        ownerDocument: doc,
        querySelector: s => (s === '.swipe-delete-content' ? content : bin),
        contains: target => target === content || target === bin
    });
    const gesture = attach(root);
    const send = (type, props = {}) => {
        const event = { pointerId: 1, isPrimary: true, button: 0, pointerType: 'touch', clientY: 100, timeStamp: 0,
            prevented: false, preventDefault() { this.prevented = !content.passive[type]; }, stopPropagation() {}, ...props };
        content.listeners[type](event);
        return event;
    };
    // A finger of the touch events, which Safari on iOS keeps sending when it pans an ancestor scroller instead.
    const touch = (type, x, y = 100) => {
        const event = { touches: type === 'touchend' ? [] : [{ clientX: x, clientY: y }], cancelable: true,
            prevented: false, preventDefault() { this.prevented = !content.passive[type]; } };
        content.listeners[type](event);
        return event;
    };
    const drag = (from, to) => {
        send('pointerdown', { clientX: from });
        send('pointermove', { clientX: (from + to) / 2, timeStamp: 200 });
        send('pointermove', { clientX: to, timeStamp: 600 });
        send('pointerup', { clientX: to, timeStamp: 900 });
    };
    return { root, content, bin, doc, gesture, send, touch, drag, open: () => root.hasAttribute('data-open') };
}

test('a small movement says nothing yet, then the longer axis wins', () => {
    assert.equal(axisOf(3, 4), null);
    assert.equal(axisOf(-20, 5), 'x');
    assert.equal(axisOf(5, 20), 'y');
});

test('the row never goes right of home or past the bin', () => {
    assert.equal(offsetFor(false, 40), 0);
    assert.equal(offsetFor(false, -300), -BIN_PX);
    assert.equal(offsetFor(true, 20), -BIN_PX + 20);
    assert.equal(offsetFor(true, 300), 0);
});

test('it stays open when past half way or flicked left', () => {
    assert.equal(settlesOpen(-40, 0), true);
    assert.equal(settlesOpen(-30, 0), false);
    assert.equal(settlesOpen(-10, -1), true);
    assert.equal(settlesOpen(-70, 1), false);
});

test('a drag left opens the row and its tap does not follow the link, a drag back closes it', () => {
    const r = row();
    r.drag(300, 200);
    assert.equal(r.open(), true);
    assert.equal(r.send('click').prevented, true);
    r.drag(200, 300);
    assert.equal(r.open(), false);
});

test('a plain tap follows the link; a tap on an open row only closes it', () => {
    const r = row();
    r.send('pointerdown', { clientX: 200 });
    r.send('pointerup', { clientX: 200 });
    assert.equal(r.send('click').prevented, false);
    r.drag(300, 200);
    r.send('pointerdown', { clientX: 200 });
    r.send('pointerup', { clientX: 200 });
    assert.equal(r.send('click').prevented, true);
    assert.equal(r.open(), false);
});

test('scrolling, a drag right on a closed row and a touch at the screen edge are left alone', () => {
    const r = row();
    r.send('pointerdown', { clientX: 200 });
    r.send('pointermove', { clientX: 195, clientY: 160 });
    r.send('pointermove', { clientX: 100, clientY: 170 });
    assert.equal(r.content.style.transform, undefined);
    r.drag(100, 250);
    assert.equal(r.open(), false);
    r.drag(370, 250);
    assert.equal(r.open(), false);
});

test('a long press opens it, the Delete key presses the bin, a touch elsewhere closes it', () => {
    const r = row();
    r.send('pointerdown', { clientX: 200 });
    assert.equal(r.send('contextmenu', { pointerType: undefined }).prevented, true);
    assert.deepEqual([r.open(), r.bin.focused], [true, true]);
    r.doc.listeners.pointerdown({ target: r.bin });
    assert.equal(r.open(), true);
    r.doc.listeners.pointerdown({ target: {} });
    assert.equal(r.open(), false);
    r.send('keydown', { key: 'Delete' });
    assert.equal(r.bin.clicks, 1);
});

test('a right click and the menu key keep the browser\'s own menu', () => {
    const r = row();
    r.send('pointerdown', { clientX: 200, button: 2, pointerType: 'mouse' });
    assert.equal(r.send('contextmenu', { pointerType: 'mouse' }).prevented, false);
    assert.equal(r.send('contextmenu', { pointerType: undefined }).prevented, false);
    r.send('pointerdown', { clientX: 200 });
    r.send('keydown', { key: 'ContextMenu' });
    assert.equal(r.send('contextmenu', { pointerType: '' }).prevented, false);
    assert.equal(r.open(), false);
});

test('an open row closes when anything scrolls and when dragged up or down', () => {
    const r = row();
    r.drag(300, 200);
    r.doc.listeners.scroll({ target: r.doc });
    assert.equal(r.open(), false);
    r.drag(300, 200);
    r.send('pointerdown', { clientX: 200 });
    r.send('pointermove', { clientX: 202, clientY: 160 });
    assert.equal(r.open(), false);
});

test('dispose takes every listener off and closes the row', () => {
    const r = row();
    r.drag(300, 200);
    r.gesture.dispose();
    assert.deepEqual([Object.keys(r.content.listeners), Object.keys(r.doc.listeners), r.open()], [[], [], false]);
});

test('a sideways touch the row claims is cancelled, so an ancestor scroller does not pan with it', () => {
    const r = row();
    r.touch('touchstart', 300);
    assert.equal(r.touch('touchmove', 296).prevented, false);
    assert.equal(r.touch('touchmove', 290).prevented, true);
    assert.equal(r.touch('touchmove', 200).prevented, true);
    r.touch('touchend');
    // A drag back on an open row is the row's as well.
    r.drag(300, 200);
    r.touch('touchstart', 200);
    assert.equal(r.touch('touchmove', 260).prevented, true);
});

test('vertical scrolling, a drag right on a closed row and a touch at the screen edge are not cancelled', () => {
    const r = row();
    r.touch('touchstart', 300);
    assert.equal(r.touch('touchmove', 298, 130).prevented, false);
    assert.equal(r.touch('touchmove', 200, 140).prevented, false);
    r.touch('touchend');
    r.touch('touchstart', 200);
    assert.equal(r.touch('touchmove', 260).prevented, false);
    r.touch('touchstart', 370);
    assert.equal(r.touch('touchmove', 300).prevented, false);
    r.touch('touchstart', 300);
    r.touch('touchend');
    assert.equal(r.touch('touchmove', 200).prevented, false);
});

test('the listeners that cancel an event are not passive, and a touch that turns vertical is the page\'s', () => {
    const r = row();
    assert.deepEqual(['click', 'contextmenu', 'keydown', 'dragstart', 'touchmove'].map(t => r.content.passive[t]), Array(5).fill(false));
    r.touch('touchstart', 300);
    assert.equal(r.touch('touchmove', 296, 102).prevented, false);
    assert.equal(r.touch('touchmove', 290, 140).prevented, false);
    assert.equal(r.touch('touchmove', 200, 141).prevented, false);
});
