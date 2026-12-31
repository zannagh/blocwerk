// The magnifier over a photo, for its specs: where a spot of the photo is on the screen, a finger, and what the magnifier shows.
import { expect, signIn } from './fixtures.mjs';

export const UPRIGHT = { width: 390, height: 664 };
export const SIDEWAYS = { width: 844, height: 340 };

/** The magnifier's centre is this far above the finger: a gap of 24 and half of its 140. */
export const ABOVE = 94;

/** Where a spot of the photo (shares of its width and height) is on the screen: a mark laid out with the photo says it. */
export const onScreen = (page, layer, [fx, fy]) => page.evaluate(({ layer, fx, fy }) => {
    const mark = document.createElement('div');
    mark.style.cssText = `position:absolute; left:${fx * 100}%; top:${fy * 100}%; width:0; height:0; pointer-events:none`;
    const host = document.querySelector(layer);
    host.appendChild(mark);
    const r = mark.getBoundingClientRect();
    mark.remove();
    const target = document.elementFromPoint(r.left, r.top);
    const onPhoto = !!target && host.contains(target);
    // A spot off the screen (zoomed in), under a control or on a hold is no press on the photo.
    return { x: r.left, y: r.top, onPhoto, free: onPhoto && !window.bwGestures.isInteractiveTarget(target) };
}, { layer, fx, fy });

/** Fingers on the photo, as a phone sends them. Built by hand: WebKit here has no Touch to construct. */
export const touch = (page, type, ...points) => page.evaluate(({ type, points }) => {
    const target = window.__pressed || document.elementFromPoint(points[0].x, points[0].y);
    window.__pressed = type === 'touchend' ? null : target;
    const all = points.map((p, i) => ({ identifier: i + 1, clientX: p.x, clientY: p.y, target }));
    const event = new Event(type, { bubbles: true, cancelable: true });
    Object.defineProperty(event, 'touches', { value: type === 'touchend' ? [] : all });
    Object.defineProperty(event, 'changedTouches', { value: all });
    target.dispatchEvent(event);
}, { type, points });

/** A quick drag with one finger, too quick for the magnifier. */
export async function drag(page, from, to) {
    await touch(page, 'touchstart', from);
    for (let i = 1; i <= 4; i++) {
        await touch(page, 'touchmove', { x: from.x + ((to.x - from.x) * i / 4), y: from.y + ((to.y - from.y) * i / 4) });
    }

    await touch(page, 'touchend', to);
    // The scroll event of the last step comes a frame later, and a scroll ends a press.
    await page.waitForTimeout(150);
}

export const lens = page => page.evaluate(() => {
    const el = [...document.querySelectorAll('.bw-zoom-lens')].find(e => e.style.display !== 'none');
    if (!el) {
        return null;
    }

    const r = el.getBoundingClientRect();
    const [left, top] = el.style.backgroundPosition.split(' ').map(parseFloat);
    const [width, height] = el.style.backgroundSize.split(' ').map(parseFloat);
    return {
        fx: (70 - left) / width, fy: (70 - top) / height, turned: el.style.transform === 'rotate(90deg)',
        marks: !!el.querySelector('svg.hold-overlay'),
        x: r.left + r.width / 2, y: r.top + r.height / 2,
        inside: r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight,
    };
});

/** Presses and holds until the magnifier is there. */
export async function press(page, at, message) {
    let shown;
    await expect(async () => {
        await touch(page, 'touchstart', at);
        try {
            await expect.poll(async () => { shown = await lens(page); return shown; }, { message, timeout: 3000 }).not.toBeNull();
        } finally {
            if (!shown) {
                await touch(page, 'touchend', at);
            }
        }
    }).toPass({ timeout: 10000 });
    return shown;
}

/** Straight above the finger, the viewer's way up: on an upright phone in full screen that is to the screen's right. */
export function expectAbove(shown, at, turned = false) {
    expect(shown.x, 'straight above the finger, across').toBeCloseTo(at.x + (turned ? ABOVE : 0), 0);
    expect(shown.y, 'straight above the finger, up').toBeCloseTo(at.y - (turned ? 0 : ABOVE), 0);
}

/** The box the photo scrolls in, on a wall's and a boulder's page. */
export const VIEW = '.photo-viewport:has(.photo-editor)';

/** Zooms in about the middle of the photo's box, as a pinch does. */
export async function zoomIn(page, view) {
    const area = () => page.locator(`${view} img.wall-photo`).first().evaluate(i => i.getBoundingClientRect().width * i.getBoundingClientRect().height);
    const before = await area();
    await page.evaluate(view => {
        const el = document.querySelector(view);
        const r = el.getBoundingClientRect();
        el.dispatchEvent(new WheelEvent('wheel', { bubbles: true, cancelable: true, ctrlKey: true, deltaY: -60, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2 }));
    }, view);
    await expect.poll(area, { message: 'the photo is zoomed in' }).toBeGreaterThan(before * 1.2);
    await page.waitForTimeout(500);
}

export async function open(page, world, what, size) {
    await page.setViewportSize(size);
    const wall = `/walls/${world.walls.alpha.id}`;
    await signIn(page, world.users.alice, what === 'boulder' ? `${wall}/boulders/${world.walls.alpha.boulder}` : wall);
    await expect.poll(() => page.locator('.photo-editor img.wall-photo').first().evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
    // The cookie note would lie over the photo.
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    // The photo takes gestures once the page is live, not before.
    await expect.poll(() => page.evaluate(v => !!document.querySelector(v)?._bwModel, VIEW), { message: 'the page is live' }).toBe(true);
    await page.waitForTimeout(600);
}

export async function openStage(page, turned) {
    await page.locator('.bw-stage-open').click();
    await expect(page.locator('.bw-stage-rot')).toHaveAttribute('data-bw-rot', turned ? '90' : '0');
    await expect.poll(() => page.locator('.bw-stage-world img.wall-photo').evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
    await page.waitForTimeout(400);
}
