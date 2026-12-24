// scan-lens-hook.js: when the photo magnifier turns into 3D, and when it stays a photo. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';

const SOURCE = fs.readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/scan-lens-hook.js', import.meta.url), 'utf8');
const VIEW = { panels: [{ panelId: 'p1', camera: {} }, { panelId: 'p2', camera: null }], mesh: {} };
const POINT = { fx: 0.5, fy: 0.25, photoWidth: 2000, x: 100, y: 100 };

/** An affine matrix as SVGMatrix has it: x' = a x + c y + e, y' = b x + d y + f. */
function matrix(a, b, c, d, e, f) {
    return {
        a, b, c, d, e, f,
        multiply: m => matrix(a * m.a + c * m.b, b * m.a + d * m.b, a * m.c + c * m.d, b * m.c + d * m.d, a * m.e + c * m.f + e, b * m.e + d * m.f + f),
        inverse: () => {
            const det = a * d - b * c;
            return matrix(d / det, -b / det, -c / det, a / det, (c * f - d * e) / det, (b * e - a * f) / det);
        },
    };
}

/** A drawn shape: closed rings walked like getPointAtLength walks a path; a new ring is a move, of no length. */
function shape(rings, style, inBadge = false) {
    const segments = rings.flatMap(r => r.map((p, i) => [p, r[(i + 1) % r.length]]));
    const lengths = segments.map(([p, q]) => Math.hypot(q[0] - p[0], q[1] - p[1]));
    return {
        style,
        closest: () => (inBadge ? {} : null),
        getScreenCTM: () => SCREEN,
        getTotalLength: () => lengths.reduce((x, y) => x + y, 0),
        getPointAtLength: at => {
            for (let i = 0; i < segments.length; i++) {
                if (at <= lengths[i] || i === segments.length - 1) {
                    const [p, q] = segments[i], k = Math.min(1, at / lengths[i]);
                    return { x: p[0] + (q[0] - p[0]) * k, y: p[1] + (q[1] - p[1]) * k };
                }

                at -= lengths[i];
            }
        },
    };
}

// The overlay drawn 4 screen px per overlay unit, from (10, 20) on the screen.
const SCREEN = matrix(4, 0, 0, 4, 10, 20);
const SHINE = {
    stroke: 'rgb(30, 120, 255)', fill: 'none', strokeWidth: '11px', strokeOpacity: '0.38', fillOpacity: '1', opacity: '1',
    vectorEffect: 'non-scaling-stroke', strokeDasharray: 'none', filter: 'blur(2px)', display: 'inline', visibility: 'visible',
};

function overlayPage(shapes) {
    const p = page({ overlay: true });
    const svg = { getScreenCTM: () => SCREEN, querySelectorAll: () => shapes };
    shapes.forEach(s => { s.parentNode = svg; });
    const editor = { dataset: { lensOverlay: 'true' }, querySelector: selector => (selector === 'svg.hold-overlay' ? svg : null) };
    return { p, editor };
}

function page({ layer = { bwLens: '/api/walls/w/scan-view', bwLensPanel: 'p1', bwScan: '{"width":4000,"height":3000}' }, overlay, webgl = true, found = true, status = 200, frames = null, frame = '.photo-editor' } = {}) {
    const timers = new Map();
    let next = 0;
    const calls = { fetches: [], shows: [], tilts: [], disposed: 0 };
    const classes = new Set();
    const canvas = { classList: { add: c => classes.add(c), remove: c => classes.delete(c) }, remove() { calls.removed = true; } };
    const window = {};
    vm.runInNewContext(SOURCE, {
        window, URL, getComputedStyle: node => node.style || { opacity: '1' }, console: { warn() {} }, document: { createElement: () => ({ getContext: () => webgl ? {} : null }), currentScript: { src: 'https://x/js/scan-lens-hook.js' } },
        setTimeout: (run, ms) => { timers.set(++next, { run, ms }); return next; },
        clearTimeout: id => timers.delete(id),
        requestAnimationFrame: run => (frames ? frames.push(run) : run()),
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
    const photo = { closest: selector => (selector.split(', ').includes(frame) ? editor : null) };
    const run = async ms => {
        const due = [...timers].filter(([, t]) => t.ms === ms);
        due.forEach(([id, t]) => { timers.delete(id); t.run(); });
        for (let i = 0; i < 20; i++) {
            await Promise.resolve();
        }
    };
    return { classes, lens: window.bwScanLens, open: () => window.bwScanLens.open(element, photo, 140, POINT), element, calls, run };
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

test('the photo in full screen shows its 3D picture too', async () => {
    const p = page({ frame: '.bw-stage-world' });
    p.open();
    await p.run(200);
    assert.equal(p.element.children.length, 1);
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

test('letting go before the next frame does not leave the picture marked as shown', async () => {
    const frames = [], p = page({ frames });
    p.open();
    await p.run(200);
    assert.equal(frames.length, 1);
    p.lens.close();
    frames.forEach(run => run());
    assert.equal(p.classes.has('shown'), false);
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
    const photoMarks = { style: { visibility: '' } };
    p.element.querySelector = selector => (selector === 'svg.hold-overlay' ? photoMarks : null);
    p.open();
    await p.run(200);
    // The canvas is fading in: the photo's marks stay until the fade is over.
    assert.equal(photoMarks.style.visibility, '');
    await p.run(260);
    assert.equal(photoMarks.style.visibility, 'hidden');
    p.lens.close();
    assert.equal(photoMarks.style.visibility, '');
    p.open();
    await p.run(200);
    assert.equal(p.calls.shows.length, 2);
    assert.equal(p.calls.shows[1].marks.length, 0);
    assert.equal(p.calls.shows[1].unit, 140 / 280 * 4000 / 100);
});

test('the photo marks stay when the 3D picture does not show, and when the press ends during the fade', async () => {
    const failed = page({ overlay: true, found: false }), marks = { style: { visibility: '' } };
    failed.element.querySelector = () => marks;
    failed.open();
    await failed.run(200);
    await failed.run(260);
    assert.equal(marks.style.visibility, '');

    const early = page({ overlay: true }), shown = { style: { visibility: '' } };
    early.element.querySelector = () => shown;
    early.open();
    await early.run(200);
    early.lens.close();
    await early.run(260);
    assert.equal(shown.style.visibility, '');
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

test('the marks are read from the overlay into photo pixels of a cropped panel, with their stroke', () => {
    const outer = [[10, 10], [20, 10], [20, 20], [10, 20]], hole = [[14, 14], [16, 14], [16, 16], [14, 16]];
    const { p, editor } = overlayPage([
        shape([outer, hole], SHINE),
        shape([outer], { ...SHINE, filter: 'none' }, true),          // a heat badge: not a mark
        shape([outer], { ...SHINE, stroke: 'none', filter: 'none' }), // draws nothing
    ]);
    const marks = p.lens.marksOf(editor, { width: 4000, height: 3000, crop: [0.5, 0.25, 0.5, 0.5] });

    assert.equal(marks.length, 1);
    const [mark] = marks;
    assert.equal(mark.stroke, 'rgb(30, 120, 255)');
    assert.equal(mark.width, 11);
    assert.equal(mark.strokeOpacity, 0.38);
    assert.equal(mark.scales, false);
    assert.equal(mark.blur, 2);
    // The hole is its own ring, not joined to the outline.
    assert.equal(mark.rings.length, 2);
    // Overlay (10, 10) on the panel's half of the photo: (0.5 + 0.1 * 0.5) * 4000, (0.25 + 0.1 * 0.5) * 3000.
    assert.deepEqual(Array.from(mark.rings[0][0], v => Math.round(v)), [2200, 900]);
    const xs = mark.rings[1].map(q => q[0]);
    assert.ok(Math.min(...xs) >= 2279 && Math.max(...xs) <= 2321);
});

test('off a boulder page there are no marks', () => {
    const p = page();
    assert.equal(p.lens.marksOf({ dataset: {}, querySelector: () => null }, { width: 4000, height: 3000 }).length, 0);
});

test('without WebGL2 the lens stays on the photo without starting the 3D renderer', async () => {
    const p = page({ webgl: false });
    p.open();
    await p.run(200);
    assert.equal(p.calls.shows.length, 0);
    assert.equal(p.element.children.length, 0);
    assert.equal(p.lens.move(POINT), false);
});
