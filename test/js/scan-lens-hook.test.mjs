// scan-lens-hook.js: when the photo magnifier turns into 3D, and when it stays a photo. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';

const SOURCE = fs.readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-lens-hook.js', import.meta.url), 'utf8');
const VIEW = { panels: [{ panelId: 'p1', camera: {} }, { panelId: 'p2', camera: null }], mesh: {} };
const POINT = { fx: 0.5, fy: 0.25, photoWidth: 2000, x: 100, y: 100 };

function page({ layer = { bwLens: '/api/walls/w/scan-view', bwLensPanel: 'p1', bwScan: '{"width":4000,"height":3000}' }, overlay, found = true, status = 200 } = {}) {
    const timers = new Map();
    let next = 0;
    const calls = { fetches: [], shows: [], tilts: [], disposed: 0 };
    const canvas = { classList: { add() {}, remove() {} }, remove() { calls.removed = true; } };
    const window = {};
    vm.runInNewContext(SOURCE, {
        window, URL, console: { warn() {} }, document: { currentScript: { src: 'https://x/js/scan-lens-hook.js' } },
        setTimeout: (run, ms) => { timers.set(++next, { run, ms }); return next; },
        clearTimeout: id => timers.delete(id),
        requestAnimationFrame: run => run(),
        fetch: async url => { calls.fetches.push(url); return { ok: status === 200, json: async () => VIEW }; },
    });
    window.bwScanLens.useModule(async () => ({
        createScanLens: () => ({
            canvas,
            show: async request => { calls.shows.push(request); return found && request.current(); },
            tilt: (x, y) => calls.tilts.push([x, y]),
            dispose: () => { calls.disposed++; },
        }),
    }));
    const element = { children: [], appendChild(node) { this.children.push(node); } };
    const editor = { dataset: overlay ? { lensOverlay: 'true' } : {}, querySelector: () => (layer ? { dataset: layer } : null) };
    const photo = { closest: () => editor };
    const run = async ms => {
        const due = [...timers].filter(([, t]) => t.ms === ms);
        due.forEach(([id, t]) => { timers.delete(id); t.run(); });
        for (let i = 0; i < 20; i++) {
            await Promise.resolve();
        }
    };
    return { lens: window.bwScanLens, open: () => window.bwScanLens.open(element, photo, 140, POINT), element, calls, run };
}

test('a resting press shows the 3D picture of that photo point', async () => {
    const p = page();
    p.open();
    assert.equal(p.calls.fetches.length, 0);
    await p.run(200);
    assert.equal(p.element.children.length, 1);
    assert.equal(p.calls.shows[0].px, 2000);
    assert.equal(p.calls.shows[0].py, 750);
    assert.equal(p.calls.shows[0].span, 280);
});

test('moving before 3D shows follows the finger, moving after it tilts', async () => {
    const p = page();
    p.open();
    assert.equal(p.lens.move({ ...POINT, fx: 0.6 }), false);
    await p.run(200);
    assert.equal(p.calls.shows.length, 1);
    assert.equal(p.calls.shows[0].px, 2400);
    assert.equal(p.lens.move({ ...POINT, x: 150 }), true);
    assert.deepEqual(p.calls.tilts, [[0.6, 0]]);
});

test('letting go before 3D is ready shows nothing later', async () => {
    const p = page();
    p.open();
    const waiting = p.run(200);
    p.lens.close();
    await waiting;
    assert.equal(p.element.children.length, 0);
});

test('letting go removes the picture and later frees its memory', async () => {
    const p = page();
    p.open();
    await p.run(200);
    p.lens.close();
    assert.equal(p.calls.removed, true);
    await p.run(30000);
    assert.equal(p.calls.disposed, 1);
});

test('no scan on the wall: nothing is asked for and the magnifier is as before', async () => {
    const p = page({ layer: null });
    p.open();
    await p.run(200);
    assert.equal(p.calls.fetches.length, 0);
    assert.equal(p.lens.move(POINT), false);
});

test('a boulder page shows the 3D picture too, and hands it the marks with their stroke unit', async () => {
    const p = page({ overlay: true });
    p.open();
    await p.run(200);
    assert.equal(p.element.children.length, 1);
    assert.equal(p.calls.shows[0].marks.length, 0);
    assert.equal(p.calls.shows[0].unit, 140 / 280 * 4000 / 100);
});

test('a panel without a camera, a refusal and a point without mesh stay a photo', async () => {
    const panel = { bwLens: '/api/walls/w/scan-view', bwLensPanel: 'p2', bwScan: '{"width":4000,"height":3000}' };
    for (const p of [page({ layer: panel }), page({ status: 404 }), page({ found: false })]) {
        p.open();
        await p.run(200);
        assert.equal(p.element.children.length, 0);
        assert.equal(p.lens.move(POINT), false);
    }
});

test('on a cropped photo the press point is read in the photo the scan was made for', async () => {
    const p = page({ layer: { bwLens: '/api/walls/w/scan-view', bwLensPanel: 'p1', bwScan: '{"width":4000,"height":3000,"crop":[0.5,0.25,0.5,0.5]}' } });
    p.open();
    await p.run(200);
    assert.equal(p.calls.shows[0].px, 3000);
    assert.equal(p.calls.shows[0].py, 1125);
    assert.equal(p.calls.shows[0].span, 140);
});
