// Scan zoom: the hold overlay stays on the photo and its scan tiles through a zoom, frame by frame, not only after it.
// A static page built from the app's own CSS and scripts (no app, no seed): the photo, the scan-zoom layer and the hold
// overlay as MultiPanelViewer renders them, with synthetic images. Every animation frame during the zoom is sampled.
//
// The drift people saw was not a wrong rectangle: while a tile faded in (a CSS opacity transition), the tile and the
// hold overlay above it went onto compositing layers of their own, and the overlay layer lagged behind the photo while
// the zoom went on (WebKit). So besides the rectangles, no frame of the zoom may run an animation in the zooming content.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { test, expect } from '@playwright/test';

const SRC = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../../src');
const FILES = {
    '/css/components.css': 'Blocwerk.Web/wwwroot/css/components.css',
    '/css/scan-zoom.css': 'Blocwerk.Web/wwwroot/css/scan-zoom.css',
    '/css/hold-tap.css': 'Blocwerk.Shared.Ui/wwwroot/css/hold-tap.css',
    '/js/photo-lens.js': 'Blocwerk.Web/wwwroot/js/photo-lens.js',
    '/js/viewport-gestures.js': 'Blocwerk.Web/wwwroot/js/viewport-gestures.js',
    '/js/viewport.js': 'Blocwerk.Web/wwwroot/js/viewport.js',
    '/js/scan-zoom.js': 'Blocwerk.Web/wwwroot/js/scan-zoom.js',
};
const W = 2000, H = 1500, TILE = 500;
const HOLDS = [[0.3, 0.4, 0.03], [0.7, 0.6, 0.04], [0.5, 0.5, 0.02]];

function picture(viewBox, fill) {
    const dots = HOLDS.map(([x, y, r]) => `<circle cx="${x * W}" cy="${y * H}" r="${r * W}" fill="${fill}"/>`).join('');
    return `<svg xmlns="http://www.w3.org/2000/svg" width="${viewBox[2]}" height="${viewBox[3]}" viewBox="${viewBox.join(' ')}">` +
        `<rect width="${W}" height="${H}" fill="#ccc"/>${dots}</svg>`;
}

function scanConfig(crop) {
    const levels = {};
    for (const level of [1, 2]) {
        const span = TILE / level;
        levels[level] = {};
        for (let col = 0; col * span < W; col++) {
            for (let row = 0; row * span < H; row++) {
                levels[level][`${col}_${row}`] = `t${level}_${col}_${row}`;
            }
        }
    }

    return { base: '/tiles/', width: W, height: H, tile: TILE, fade: [1.2, 1.8], levels, ...(crop ? { crop } : {}) };
}

// The two views that draw a scan zoom layer: the panel viewer, and the boulder editor's hold picker.
const VIEWER = { outer: 'panel-viewer', viewport: 'photo-viewport photo-section', content: 'photo-editor' };
const PICKER = { outer: 'bw-stage-anchor', viewport: 'picker-viewport', content: 'photo-picker' };

function page(cfg, view) {
    const shine = HOLDS.map(([x, y, r]) => `<g class="hold-shine" style="--hold-c: #00f">` +
        ['glow', 'case', 'main', 'light'].map(k => `<g class="hold-shine-${k}"><circle cx="${x * 100}" cy="${y * 100}" r="${r * 100}"/></g>`).join('') +
        '</g>').join('');
    // The shine's flash when a hold is first drawn is off here: it animates the stroke only (never a layer of its own)
    // and would still be running when the zoom starts.
    return `<!doctype html><html><head><meta charset="utf-8">
<link rel="stylesheet" href="/css/components.css"><link rel="stylesheet" href="/css/scan-zoom.css"><link rel="stylesheet" href="/css/hold-tap.css">
<style>body { margin: 0 } .${view.outer} { width: 600px } .hold-shine-light > * { animation: none }</style></head><body>
<div class="${view.outer}"><div class="${view.viewport}" id="vp"><div class="${view.content}">
<img class="wall-photo" src="/photo.svg" alt="">
<div class="scan-zoom-layer" aria-hidden="true" data-bw-scan='${JSON.stringify(cfg)}'></div>
<svg class="hold-overlay" viewBox="0 0 100 100" preserveAspectRatio="none">${shine}</svg>
</div></div></div>
${Object.keys(FILES).filter(f => f.endsWith('.js')).map(f => `<script src="${f}"></script>`).join('')}
</body></html>`;
}

async function serve(browserPage, cfg, view) {
    const crop = cfg.crop || [0, 0, 1, 1];
    await browserPage.route('http://bw.test/**', async route => {
        const p = new URL(route.request().url()).pathname;
        if (p === '/') {
            return route.fulfill({ body: page(cfg, view), contentType: 'text/html' });
        }

        if (p === '/photo.svg') {
            const box = [crop[0] * W, crop[1] * H, crop[2] * W, crop[3] * H];
            return route.fulfill({ body: picture(box, 'red'), contentType: 'image/svg+xml' });
        }

        const tile = p.match(/^\/tiles\/t(\d)_(\d+)_(\d+)$/);
        if (tile) {
            // A little late, so tiles land while the zoom is still going, as they do on a phone.
            await new Promise(resolve => setTimeout(resolve, 30));
            const span = TILE / Number(tile[1]), x = Number(tile[2]) * span, y = Number(tile[3]) * span;
            const box = [x, y, Math.min(span, W - x), Math.min(span, H - y)];
            return route.fulfill({ body: picture(box, 'green'), contentType: 'image/svg+xml' });
        }

        return FILES[p] ? route.fulfill({ path: path.join(SRC, FILES[p]) }) : route.fulfill({ status: 404 });
    });
}

/** Samples every frame: the photo's, the overlay's and each shown tile's rectangle, and what animates in the content. */
function startSampling(cfg) {
    const vp = document.getElementById('vp'), editor = vp.firstElementChild;
    const photo = editor.querySelector('img.wall-photo'), overlay = editor.querySelector('svg.hold-overlay');
    const layer = editor.querySelector('.scan-zoom-layer'), crop = cfg.crop || [0, 0, 1, 1];
    const samples = [];
    window.__samples = samples;
    window.__sampling = true;
    const tick = () => {
        const p = photo.getBoundingClientRect(), o = overlay.getBoundingClientRect();
        const whole = { width: p.width / crop[2], height: p.height / crop[3] };
        whole.left = p.left - crop[0] * whole.width;
        whole.top = p.top - crop[1] * whole.height;
        let tileOff = 0;
        layer.querySelectorAll('img.loaded').forEach(img => {
            const [, level, col, row] = img.src.match(/t(\d)_(\d+)_(\d+)$/).map(Number);
            const span = cfg.tile / level, x = col * span, y = row * span;
            const want = {
                left: whole.left + x / cfg.width * whole.width, top: whole.top + y / cfg.height * whole.height,
                width: Math.min(span, cfg.width - x) / cfg.width * whole.width,
                height: Math.min(span, cfg.height - y) / cfg.height * whole.height,
            };
            const r = img.getBoundingClientRect();
            tileOff = Math.max(tileOff, ...['left', 'top', 'width', 'height'].map(k => Math.abs(r[k] - want[k])));
        });
        samples.push({
            zoom: vp._bwModel.getZoom(),
            level: layer.dataset.bwScanLevel || null,
            overlayOff: Math.max(...['left', 'top', 'width', 'height'].map(k => Math.abs(o[k] - p[k]))),
            tileOff,
            animating: document.getAnimations()
                .filter(a => a.effect && a.effect.target && editor.contains(a.effect.target))
                .map(a => (a.effect.target.className.baseVal ?? a.effect.target.className) + ' ' + (a.transitionProperty || a.animationName)),
        });
        if (window.__sampling) {
            requestAnimationFrame(tick);
        }
    };
    requestAnimationFrame(tick);
}

/** Wheel pinch steps (a trackpad pinch is ctrl+wheel), a double tap there and back, and the zoom buttons' path. */
async function zoomEveryWay(browserPage) {
    const box = await browserPage.locator('#vp').boundingBox();
    const at = { x: box.x + box.width * 0.45, y: box.y + box.height * 0.5 };
    await browserPage.mouse.move(at.x, at.y);
    await browserPage.mouse.dblclick(at.x, at.y);
    await browserPage.waitForTimeout(300);
    await browserPage.mouse.dblclick(at.x, at.y);
    await browserPage.waitForTimeout(100);
    for (let i = 0; i < 24; i++) {
        await browserPage.keyboard.down('Control');
        await browserPage.mouse.wheel(0, -12);
        await browserPage.keyboard.up('Control');
        await browserPage.waitForTimeout(25);
    }

    for (const factor of [0.6, 1.6, 0.6, 1.6]) {
        await browserPage.evaluate(f => window.bwViewport.zoomBy(document.getElementById('vp'), f), factor);
        await browserPage.waitForTimeout(60);
    }

    await browserPage.waitForTimeout(400);
}

for (const [name, crop, view] of [
    ['the whole photo', null, VIEWER],
    ['a cropped panel photo', [0.1, 0.05, 0.8, 0.9], VIEWER],
    ['the boulder editor\'s photo', null, PICKER],
]) {
    test(`scan zoom: the hold overlay stays on ${name} and its tiles in every frame of a zoom`, async ({ page: browserPage }) => {
        const cfg = scanConfig(crop);
        await browserPage.setViewportSize({ width: 700, height: 600 });
        await serve(browserPage, cfg, view);
        await browserPage.goto('http://bw.test/');
        await browserPage.waitForFunction(() => document.querySelector('img.wall-photo').complete);
        await browserPage.evaluate(() => {
            const vp = document.getElementById('vp');
            window.bwViewport.setupScroll(vp, null);
            // The picker's box takes its height from the photo; the viewer's is pinned to it by fitBox.
            if (vp.classList.contains('photo-viewport')) {
                window.bwViewport.fitBox(vp);
            }
        });
        await browserPage.evaluate(startSampling, cfg);

        await zoomEveryWay(browserPage);

        const samples = await browserPage.evaluate(() => {
            window.__sampling = false;
            return window.__samples;
        });
        expect(samples.length).toBeGreaterThan(10);
        // The zoom went through the fade and a switch to the finer tiles, so tiles loaded during it.
        expect(new Set(samples.map(s => s.level).filter(Boolean))).toEqual(new Set(['1', '2']));
        expect(samples.filter(s => s.overlayOff > 0.5)).toEqual([]);
        expect(samples.filter(s => s.tileOff > 1)).toEqual([]);
        expect(samples.filter(s => s.animating.length).map(s => `zoom ${s.zoom.toFixed(2)}: ${s.animating.join(', ')}`)).toEqual([]);
        // Loaded tiles re-evaluate at once (no timer), and pruning still ran: once the finer level is complete, no coarser
        // tile that it covers is left.
        await browserPage.evaluate(() => window.bwViewport.zoomBy(document.getElementById('vp'), 6));
        await browserPage.waitForFunction(() => {
            const imgs = [...document.querySelectorAll('.scan-zoom-layer img')];
            return imgs.length > 0 && imgs.every(i => i.classList.contains('loaded') || i.classList.contains('failed'));
        });
        await browserPage.waitForTimeout(100);
        const levels = await browserPage.evaluate(() => [...document.querySelectorAll('.scan-zoom-layer [data-level]')]
            .filter(box => box.children.length).map(box => box.dataset.level));
        expect(levels).toEqual(['2']);
    });
}
