// scan-zoom.js: which tiles lie over the photo at which zoom. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';

const SOURCE = fs.readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-zoom.js', import.meta.url), 'utf8');
const CONFIG = {
    base: '/api/walls/w/a/', width: 4000, height: 3000, tile: 1000, fade: [1.5, 3],
    levels: { 1: { '0_0': 'one', '1_0': 'two' }, 4: { '0_0': 'fine' } },
};

class FakeNode {
    constructor(tag) {
        this.tag = tag;
        this.children = [];
        this.style = {};
        this.dataset = {};
        this.classes = new Set();
        this.classList = { add: c => this.classes.add(c), contains: c => this.classes.has(c) };
    }

    appendChild(node) { node.parent = this; this.children.push(node); }
    insertBefore(node, before) {
        node.parent = this;
        this.children.splice(before ? this.children.indexOf(before) : this.children.length, 0, node);
    }

    remove() { this.parent.children.splice(this.parent.children.indexOf(this), 1); }
    replaceChildren() { this.children = []; }
}

/** A page with one layer over a photo drawn `photoWidth` px wide in a 400x300 viewport at its left top. */
function page(zoom, photoWidth, config = CONFIG, base = undefined) {
    const rect = (w, h) => ({ left: 0, top: 0, right: w, bottom: h, width: w, height: h });
    const viewport = { getBoundingClientRect: () => rect(400, 300), _bwModel: { getZoom: () => zoom }, _bwScanBase: base };
    const photo = { getBoundingClientRect: () => rect(photoWidth, photoWidth * 0.75) };
    const layer = new FakeNode('div');
    layer.dataset.bwScan = JSON.stringify(config);
    let closestAsked = '';
    layer.closest = selector => {
        if (!selector.includes('viewport')) {
            return null;        // not in a turned full screen
        }

        closestAsked = selector;
        return viewport;
    };
    layer.parentElement = { querySelector: () => photo };
    const queue = [], delays = [];
    const window = { innerWidth: 400, innerHeight: 300, devicePixelRatio: 1, addEventListener() {} };
    vm.runInNewContext(SOURCE, {
        window,
        document: {
            addEventListener() {}, documentElement: {}, createElement: tag => new FakeNode(tag),
            querySelectorAll: () => [layer],
        },
        MutationObserver: class { observe() {} },
        requestAnimationFrame: run => queue.push(run),
        setTimeout: (run, ms) => { delays.push(ms); queue.push(run); },
    });
    const settle = () => { while (queue.length) queue.shift()(); };
    const frame = () => (config.crop ? layer.children[0] : layer);
    const images = () => frame().children.flatMap(box => box.children);
    window.bwScanZoom.refresh();
    settle();
    return { closestAsked, layer, frame, images, settle, timers: () => delays, api: window.bwScanZoom };
}

test('scan-zoom: it works in the boulder editor\'s picker as in the viewer', () => {
    assert.match(page(2.25, 900).closestAsked, /\.picker-viewport/);
});

test('scan-zoom: nothing is loaded or shown before the fade starts', () => {
    const p = page(1.4, 400);
    assert.equal(p.images().length, 0);
    assert.equal(p.layer.style.opacity, 0);
});

test('scan-zoom: it fades in between the two zooms and loads by content address', () => {
    const p = page(2.25, 900);
    assert.equal(p.layer.style.opacity, 0.5);
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/one', '/api/walls/w/a/two']);
});

test('scan-zoom: a finer level replaces the coarser one, and only existing tiles are asked for', () => {
    const p = page(8, 16000);
    assert.equal(p.layer.style.opacity, 1);
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/fine']);
});

test('scan-zoom: a tile that fails to load leaves the photo and is not retried forever', () => {
    const p = page(8, 16000);
    const [image] = p.images();
    image.onerror();
    p.settle();
    assert.deepEqual(p.images(), [image]);
    assert.equal(image.classList.contains('loaded'), false);
});

test('scan-zoom: switched off, the photo stays alone', () => {
    const p = page(8, 16000);
    p.api.setEnabled(false);
    p.settle();
    assert.equal(p.layer.style.opacity, 0);
    assert.equal(p.images().length, 0);
});

test('scan-zoom: where the finer level has no tile, the coarser one shows', () => {
    const levels = { 1: { '0_0': 'one' }, 4: { '0_0': 'fine' } };
    const p = page(8, 5000, { ...CONFIG, levels });
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/one', '/api/walls/w/a/fine']);
    p.images().forEach(i => i.onload());
    p.settle();
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/one', '/api/walls/w/a/fine']);
});

test('scan-zoom: a gap of the finer level is filled only where it is', () => {
    const levels = { 1: { '0_0': 'one' }, 4: { '1_0': 'fine' } };
    const p = page(8, 16000, { ...CONFIG, levels });
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/one']);
});

test('scan-zoom: a cropped photo shows the tiles of its part, in a frame of the whole photo', () => {
    const levels = { 1: { '0_0': 'left', '2_0': 'right' } };
    const p = page(2.25, 400, { ...CONFIG, levels, crop: [0.5, 0, 0.5, 1] });
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/right']);
    assert.equal(p.frame().style.left, '-100%');
    assert.equal(p.frame().style.width, '200%');
    assert.equal(p.frame().style.top, '0%');
    assert.equal(p.frame().style.height, '100%');
    assert.equal(p.images()[0].style.left, '50%');
});

test('scan-zoom: a loaded tile re-evaluates at once, and the coarser tiles are pruned', () => {
    const levels = { 1: { '0_0': 'one' }, 4: { '0_0': 'fine' } };
    const p = page(8, 16000, { ...CONFIG, levels });
    assert.equal(p.images().length, 1);
    p.images()[0].onload();
    const timers = p.timers();
    assert.deepEqual(timers.filter(ms => ms > 0), []);
    p.settle();
    assert.deepEqual(p.images().map(i => i.src), ['/api/walls/w/a/fine']);
});

test('scan-zoom: where the photo opens zoomed in, the fade counts from there', () => {
    const at = zoom => Number(page(zoom, 900, CONFIG, 2.2).layer.style.opacity);
    assert.equal(at(2.2), 0);
    assert.equal(at(3.3), 0);
    assert.ok(at(5) > 0 && at(5) < 1);
    assert.equal(at(6.6), 1);
});

test('scan-zoom: however high the photo opens, the largest zoom shows the sharp picture', () => {
    assert.equal(Number(page(12, 900, CONFIG, 6).layer.style.opacity), 1);
    assert.equal(Number(page(6, 900, CONFIG, 6).layer.style.opacity), 0);
});
