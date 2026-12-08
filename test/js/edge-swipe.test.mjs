// edge-swipe.js: which touches belong to history, and where the browser's own swipe is left alone.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/edge-swipe.js', import.meta.url), 'utf8');
const window = {};
vm.runInNewContext(source, { window });
const { browserSwipes, edgeOf, commits } = window.bwEdgeSwipe;

const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Safari/604.1';
const IPAD = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 Safari/605.1.15';
const ANDROID = 'Mozilla/5.0 (Linux; Android 15; Pixel 7) AppleWebKit/537.36 Chrome/140.0 Mobile Safari/537.36';

const device = (userAgent, { installed = false, standalone, maxTouchPoints = 5 } = {}) => ({
    navigator: { userAgent, standalone, maxTouchPoints },
    matchMedia: () => ({ matches: installed })
});

test('Safari on iOS in a tab keeps its own edge swipe', () => {
    assert.equal(browserSwipes(device(IPHONE)), true);
    assert.equal(browserSwipes(device(IPAD)), true);
});

test('an installed app and Android get the gesture', () => {
    assert.equal(browserSwipes(device(IPHONE, { standalone: true })), false);
    assert.equal(browserSwipes(device(IPHONE, { installed: true })), false);
    assert.equal(browserSwipes(device(ANDROID)), false);
    assert.equal(browserSwipes(device(ANDROID, { installed: true })), false);
});

test('only a touch at a screen edge belongs to history', () => {
    assert.equal(edgeOf(5, 375), -1);
    assert.equal(edgeOf(370, 375), 1);
    assert.equal(edgeOf(40, 375), 0);
    assert.equal(edgeOf(187, 375), 0);
});

test('a swipe counts when it goes far or fast enough', () => {
    assert.equal(commits(200, 800, 375), true);
    assert.equal(commits(60, 80, 375), true);
    assert.equal(commits(60, 800, 375), false);
    assert.equal(commits(20, 10, 375), false);
});

// The installed handlers on a pretend Android phone, with the timers run by hand.
function phone({ api = { canGoBack: true, canGoForward: true }, editing = false } = {}) {
    const listeners = {};
    const listen = (type, handler) => { listeners[type] = handler; };
    const classes = new Set();
    const main = {
        style: {},
        classList: { add: c => classes.add(c), remove: c => classes.delete(c) }
    };
    const timers = [];
    const went = [];
    vm.runInNewContext(source, {
        window: {
            navigator: { userAgent: ANDROID, maxTouchPoints: 5 },
            matchMedia: query => ({ matches: query === '(pointer: coarse)' }),
            navigation: api,
            innerWidth: 375,
            bwEditGuard: { isEditing: () => editing },
            addEventListener: listen
        },
        document: {
            readyState: 'complete',
            body: { dataset: {}, classList: { toggle: () => {} } },
            documentElement: { classList: { contains: () => false } },
            querySelector: selector => (selector.startsWith('main.content') ? main : null),
            addEventListener: listen
        },
        history: { length: 2, go: step => went.push(step) },
        setTimeout: run => timers.push(run),
        clearTimeout: () => {}
    });
    // A target that answers closest() for its own tag only.
    const target = tag => ({ closest: selector => (selector.split(',').map(s => s.trim()).includes(tag) ? {} : null) });
    const touch = (type, x, tag = 'div') => {
        const event = {
            touches: x === null ? [] : [{ clientX: x, clientY: 400 }],
            target: target(tag),
            timeStamp: type === 'touchstart' ? 0 : 100,
            cancelable: true,
            prevented: false,
            preventDefault() { this.prevented = true; },
            stopPropagation: () => {}
        };
        listeners[type](event);
        return event;
    };
    const swipe = (from, to, tag) => {
        touch('touchstart', from, tag);
        const move = touch('touchmove', to, tag);
        touch('touchend', null, tag);
        return move;
    };
    const run = () => timers.splice(0).forEach(timer => timer());
    return { listeners, main, classes, went, touch, swipe, run };
}

test('an edge swipe slides the page and goes back once', () => {
    const p = phone();
    assert.equal(p.swipe(5, 260).prevented, true);
    p.run();
    assert.deepEqual(p.went, [-1]);
});

test('a swipe starting in a form field or during editing is left alone', () => {
    for (const tag of ['input', 'textarea', 'select', '[contenteditable]:not([contenteditable="false"])']) {
        const p = phone();
        assert.equal(p.swipe(5, 260, tag).prevented, false, tag);
        p.run();
        assert.deepEqual(p.went, [], tag);
    }
    const editor = phone({ editing: true });
    assert.equal(editor.swipe(5, 260).prevented, false);
    editor.run();
    assert.deepEqual(editor.went, []);
});

test('a move is only taken over once it has travelled inward far enough', () => {
    const p = phone();
    p.touch('touchstart', 5);
    assert.equal(p.touch('touchmove', 9).prevented, false);
    assert.equal(p.classes.size, 0);
    assert.equal(p.touch('touchmove', 40).prevented, true);
});

test('history that already moved is not moved a second time', () => {
    const p = phone();
    p.swipe(5, 260);
    p.listeners.popstate();
    p.run();
    assert.deepEqual(p.went, []);
});

test('no forward swipe without a known entry ahead', () => {
    for (const api of [undefined, { canGoBack: true, canGoForward: false }]) {
        // `null`, not `undefined`, so the default does not apply.
        const p = phone({ api: api ?? null });
        assert.equal(p.swipe(370, 100).prevented, false);
        assert.equal(p.classes.size, 0);
        p.run();
        assert.deepEqual(p.went, []);
    }
});
