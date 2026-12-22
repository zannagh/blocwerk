// Press and hold on the photo shows the magnifier: on the page and in full screen, with the phone upright (the full-screen
// photo is then drawn a quarter turn round) and held sideways, before and after zooming in. The magnifier shows the spot
// under the finger, lies wholly on the screen and never under the finger or the hand. Pictures in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone 13' });

const UPRIGHT = { width: 390, height: 664 };
const SIDEWAYS = { width: 844, height: 340 };
const SPOTS = [[0.31, 0.22], [0.52, 0.47], [0.72, 0.81]];

/** Where a spot of the photo (shares of its width and height) is on the screen: a mark laid out with the photo says it. */
const onScreen = (page, layer, [fx, fy]) => page.evaluate(({ layer, fx, fy }) => {
    const mark = document.createElement('div');
    mark.style.cssText = `position:absolute; left:${fx * 100}%; top:${fy * 100}%; width:0; height:0; pointer-events:none`;
    const host = document.querySelector(layer);
    host.appendChild(mark);
    const r = mark.getBoundingClientRect();
    mark.remove();
    const target = document.elementFromPoint(r.left, r.top);
    return { x: r.left, y: r.top, onPhoto: !!target && host.contains(target) };
}, { layer, fx, fy });

/** One finger on the photo, as a phone sends it. Built by hand: WebKit here has no Touch to construct. */
const finger = (page, type, x, y) => page.evaluate(({ type, x, y }) => {
    const target = window.__pressed || document.elementFromPoint(x, y);
    window.__pressed = type === 'touchend' ? null : target;
    const point = { identifier: 1, clientX: x, clientY: y, target };
    const event = new Event(type, { bubbles: true, cancelable: true });
    Object.defineProperty(event, 'touches', { value: type === 'touchend' ? [] : [point] });
    Object.defineProperty(event, 'changedTouches', { value: [point] });
    target.dispatchEvent(event);
}, { type, x, y });

const lens = page => page.evaluate(() => {
    const el = document.querySelector('.bw-zoom-lens');
    if (!el || el.style.display === 'none') {
        return null;
    }

    const r = el.getBoundingClientRect();
    const [left, top] = el.style.backgroundPosition.split(' ').map(parseFloat);
    const [width, height] = el.style.backgroundSize.split(' ').map(parseFloat);
    return {
        fx: (70 - left) / width, fy: (70 - top) / height, turned: el.style.transform === 'rotate(90deg)',
        marks: !!el.querySelector('svg.hold-overlay'),
        x: r.left + r.width / 2, y: r.top + r.height / 2, inside: r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight,
    };
});

async function pressShowsTheSpot(page, layer, { turned = false, marks }) {
    let pressed = 0;
    for (const spot of SPOTS) {
        const at = await onScreen(page, layer, spot);
        // A spot off the screen (zoomed in), under a control or on a hold is no press on the photo.
        const free = at.onPhoto && await page.evaluate(({ x, y }) => !window.bwGestures.isInteractiveTarget(document.elementFromPoint(x, y)), at);
        if (!free) {
            continue;
        }

        pressed++;
        await finger(page, 'touchstart', at.x, at.y);
        await expect.poll(() => lens(page), { message: `the magnifier at ${spot}`, timeout: 3000 }).not.toBeNull();
        const shown = await lens(page);
        expect(Math.abs(shown.fx - spot[0]), `${spot}: across the photo`).toBeLessThan(0.01);
        expect(Math.abs(shown.fy - spot[1]), `${spot}: down the photo`).toBeLessThan(0.01);
        expect(shown.turned, 'the way up the viewer holds the phone').toBe(turned);
        expect(shown.marks, "the boulder's holds in the magnifier").toBe(marks);
        expect(shown.inside, `${spot}: wholly on the screen`).toBe(true);
        expect(Math.hypot(shown.x - at.x, shown.y - at.y), 'clear of the finger').toBeGreaterThan(90);
        // The hand comes from the viewer's lower edge: the screen's left one while the photo is turned.
        const underTheHand = turned ? at.x - shown.x : shown.y - at.y;
        expect(underTheHand, 'not under the hand').toBeLessThan(75);

        // It follows the finger while it is held.
        const next = [spot[0] + 0.03, spot[1] + 0.02];
        const to = await onScreen(page, layer, next);
        await finger(page, 'touchmove', to.x, to.y);
        const moved = await lens(page);
        expect(Math.abs(moved.fx - next[0]) + Math.abs(moved.fy - next[1]), 'following the finger').toBeLessThan(0.02);
        if (pressed === 1) {
            await page.screenshot({ path: `.out/shots/lens-${test.info().title.replace(/[^a-z0-9]+/gi, '-')}-${test.info().project.name}.png` });
        }

        await finger(page, 'touchend', to.x, to.y);
        expect(await lens(page)).toBeNull();
    }

    expect(pressed, 'spots pressed').toBeGreaterThan(0);
}

/** Zooms in about the middle of the photo's box, as a pinch does. */
async function zoomIn(page, view) {
    await page.evaluate(view => {
        const el = document.querySelector(view);
        const r = el.getBoundingClientRect();
        el.dispatchEvent(new WheelEvent('wheel', { bubbles: true, cancelable: true, ctrlKey: true, deltaY: -60, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2 }));
    }, view);
    await page.waitForTimeout(500);
}

async function open(page, world, what, size) {
    await page.setViewportSize(size);
    const wall = `/walls/${world.walls.alpha.id}`;
    await signIn(page, world.users.alice, what === 'boulder' ? `${wall}/boulders/${world.walls.alpha.boulder}` : wall);
    await expect.poll(() => page.locator('.photo-editor img.wall-photo').first().evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
    // The cookie note would lie over the photo.
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    await page.waitForTimeout(600);
    await page.locator('.photo-editor img.wall-photo').first().evaluate(i => i.scrollIntoView({ block: 'center' }));
}

for (const [way, size] of [['upright', UPRIGHT], ['sideways', SIDEWAYS]]) {
    for (const what of ['boulder', 'wall']) {
        test(`${what} page, phone ${way}`, async ({ page, world }) => {
            await open(page, world, what, size);
            await pressShowsTheSpot(page, '.photo-editor', { marks: what === 'boulder' });
        });
    }

    test(`full screen, phone ${way}`, async ({ page, world }) => {
        await open(page, world, 'boulder', size);
        await page.locator('.bw-stage-open').click();
        await expect(page.locator('.bw-stage-rot')).toHaveAttribute('data-bw-rot', way === 'upright' ? '90' : '0');
        await expect.poll(() => page.locator('.bw-stage-world img.wall-photo').evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
        await page.waitForTimeout(400);
        const how = { turned: way === 'upright', marks: true };
        await pressShowsTheSpot(page, '.bw-stage-world', how);
        await zoomIn(page, '.bw-stage-viewport');
        await pressShowsTheSpot(page, '.bw-stage-world', how);
    });
}
