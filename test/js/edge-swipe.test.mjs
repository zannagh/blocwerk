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
