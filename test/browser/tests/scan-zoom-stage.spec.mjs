// Scan zoom in the full screen of a wall photo (StageOverlay): zoomed in, the scan's tiles lie over what is seen of the
// photo, on a phone held upright too, where the stage is turned by a quarter. A static page built from the app's own CSS
// and scripts, as in scan-zoom-overlay.spec.mjs.
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { test, expect } from '@playwright/test';

const SRC = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../../src/Blocwerk.Web/wwwroot');
const FILES = ['css/scan-zoom.css', 'css/fullscreen-stage.css', 'js/photo-lens.js', 'js/viewport-gestures.js', 'js/viewport.js',
    'js/fullscreen-stage-model.js', 'js/fullscreen-stage.js', 'js/fullscreen-stage-lock.js', 'js/scan-zoom.js'];
const W = 2000, H = 1500, TILE = 250, LEVELS = [1, 2, 4];

const names = level => Array.from({ length: Math.ceil(W * level / TILE) }, (_, col) =>
    Array.from({ length: Math.ceil(H * level / TILE) }, (_, row) => `${col}_${row}`)).flat();
const config = crop => ({
    base: '/tiles/', width: W, height: H, tile: TILE, fade: [1.2, 1.8], ...(crop ? { crop } : {}),
    levels: Object.fromEntries(LEVELS.map(level => [level, Object.fromEntries(names(level).map(name => [name, `t${level}_${name}`]))])),
});

const picture = (width, height, fill) => `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}">` +
    `<rect width="${width}" height="${height}" fill="${fill}"/></svg>`;

const html = crop => `<!doctype html><html><head><meta charset="utf-8">
${FILES.filter(f => f.endsWith('.css')).map(f => `<link rel="stylesheet" href="/${f}">`).join('')}</head><body>
<div class="bw-stage-host"><div class="bw-stage-overlay" tabindex="-1"><div class="bw-stage-viewport"><div class="bw-stage-rot">
<div class="bw-stage-world" data-lens="true"><img class="wall-photo" src="/photo.svg" alt="">
<div class="scan-zoom-layer" aria-hidden="true" data-bw-scan='${JSON.stringify(config(crop))}'></div>
<svg class="hold-overlay" viewBox="0 0 100 100" preserveAspectRatio="none"></svg></div>
</div></div></div></div>
${FILES.filter(f => f.endsWith('.js')).map(f => `<script src="/${f}"></script>`).join('')}</body></html>`;

async function open(page, crop) {
    await page.route('http://bw.test/**', route => {
        const name = new URL(route.request().url()).pathname.slice(1);
        if (name === '') {
            return route.fulfill({ body: html(crop), contentType: 'text/html' });
        }

        if (name === 'photo.svg') {
            return route.fulfill({ body: picture(W * (crop?.[2] ?? 1), H * (crop?.[3] ?? 1), 'red'), contentType: 'image/svg+xml' });
        }

        if (name.startsWith('tiles/')) {
            return route.fulfill({ body: picture(TILE, TILE, 'green'), contentType: 'image/svg+xml' });
        }

        return FILES.includes(name) ? route.fulfill({ path: path.join(SRC, name) }) : route.fulfill({ status: 404 });
    });
    await page.goto('http://bw.test/');
    await page.waitForFunction(() => document.querySelector('img.wall-photo').naturalWidth > 0);
    await page.evaluate(() => {
        const part = name => document.querySelector(`.bw-stage-${name}`);
        window.bwStage.attach(part('overlay'), part('viewport'), part('rot'), part('world'), false, null);
    });
}

/** Points over the screen that lie on the photo and under no loaded tile, how many lie on it, and what is loaded. */
const uncovered = page => page.evaluate(() => {
    const has = (r, x, y) => x >= r.left && x <= r.right && y >= r.top && y <= r.bottom;
    const layer = document.querySelector('.scan-zoom-layer');
    const photo = document.querySelector('img.wall-photo').getBoundingClientRect();
    const tiles = [...layer.querySelectorAll('img.loaded')].map(i => i.getBoundingClientRect());
    const points = [];
    for (let x = 5; x < innerWidth; x += 20) {
        for (let y = 5; y < innerHeight; y += 20) {
            if (has(photo, x, y)) {
                points.push([x, y]);
            }
        }
    }
    return {
        opacity: Number(getComputedStyle(layer).opacity), points: points.length, tiles: tiles.length,
        bare: points.filter(([x, y]) => !tiles.some(r => has(r, x, y))).length,
    };
});

async function zoom(page, at, steps, delta) {
    await page.mouse.move(at.x, at.y);
    await page.keyboard.down('Control');
    for (let i = 0; i < steps; i++) {
        await page.mouse.wheel(0, delta);
        await page.waitForTimeout(20);
    }
    await page.keyboard.up('Control');
}

const all = names(LEVELS.at(-1)).length;

for (const [name, size] of [['upright, turned by a quarter', { width: 390, height: 844 }], ['on its side', { width: 844, height: 390 }]]) {
    for (const [photo, crop] of [['the whole photo', null], ['a cropped photo', [0.1, 0.05, 0.8, 0.9]]]) {
        test(`full screen, ${name}: the scan covers what is seen of ${photo} when zoomed in`, async ({ page }) => {
            await page.setViewportSize(size);
            await open(page, crop);
            expect(await uncovered(page)).toMatchObject({ opacity: 0, tiles: 0 });

            // Off the middle, so that a mix-up of the two directions shows.
            await zoom(page, { x: size.width * 0.3, y: size.height * 0.25 }, 20, -12);
            await expect.poll(() => uncovered(page)).toMatchObject({ opacity: 1, bare: 0 });
            const seen = await uncovered(page);
            expect(seen.points).toBeGreaterThan(100);
            expect(seen.tiles, 'only the tiles around what is seen are loaded').toBeLessThan(all / 2);

            await zoom(page, { x: size.width * 0.3, y: size.height * 0.25 }, 40, 12);
            await expect.poll(() => uncovered(page)).toMatchObject({ opacity: 0, tiles: 0 });
        });
    }
}
