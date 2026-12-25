// The photo of the new wall editor on a wide screen, on Wes's Large wall: it has all the space beside the panel, opens on the
// wall, is zoomed by buttons too, and a hold under the card that lies over it below 1000 px comes out beside the card. Zoomed
// in, its right edge comes out from under the round buttons, and it is not seen before its shape is known.
// BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { openWideEditor } from '../harness/wall-wide.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const picture = async (page, name) => {
    if (process.env.BW_PICTURES) {
        await page.waitForTimeout(400);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `photo-${name}-${test.info().project.name}.png`) });
    }
};

/** The boxes of the space, the photo's window in it and the photo, rounded. */
const boxes = page => page.evaluate(() => {
    const of = css => { const r = document.querySelector(css).getBoundingClientRect(); return { x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height) }; };
    return { stage: of('.editor-stage'), view: of('.editing .photo-viewport'), photo: of('.editing .photo-editor') };
});

const zoom = page => page.locator('.editing .photo-viewport').evaluate(v => v._bwModel.getZoom());
const letGo = page => page.locator('.wall-hold-card').getByRole('button', { name: 'Let go of this hold' }).click();

/** The hold whose middle is farthest to the right, or to the left. */
const outermost = (page, right) => page.locator('.editing svg.hold-overlay').evaluate((svg, toRight) => {
    const x = e => { const b = e.getBBox(); return b.x + (b.width / 2); };
    const all = [...svg.querySelectorAll(':scope > [data-hold]:not([pointer-events="none"], [data-aside])')].sort((a, b) => x(a) - x(b));
    return all.at(toRight ? -1 : 0).dataset.hold;
}, right);

const press = async (page, id) => {
    const at = await page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]`).first().boundingBox();
    await page.mouse.click(at.x + (at.width / 2), at.y + (at.height / 2));
    await expect(page.locator('.wall-hold-card')).toBeVisible();
};

/** Whether the hold's whole width is in the photo's window and a press on its middle meets it. */
const inSight = (page, id) => page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]`).first().evaluate(e => {
    const r = e.getBoundingClientRect(), v = e.closest('.photo-viewport').getBoundingClientRect();
    const met = document.elementFromPoint(r.x + (r.width / 2), r.y + (r.height / 2));
    return r.left >= v.left && r.right <= v.right + 0.5 && met?.closest('[data-hold]')?.dataset.hold === e.dataset.hold;
});

for (const size of [{ width: 1280, height: 900 }, { width: 1728, height: 700 }, { width: 900, height: 1100 }]) {
    test(`it has all the space, and the whole of it stands in the middle (${size.width}x${size.height})`, async ({ page, world }) => {
        await openWideEditor(page, world, size);
        const { stage, view, photo } = await boxes(page), panel = size.width >= 1000 ? 304 : 0;
        expect(view).toEqual({ ...stage, w: stage.w - panel });
        expect(Math.min(view.w - photo.w, view.h - photo.h), 'as large as it can be').toBeLessThanOrEqual(1);
        expect(Math.abs((view.x + (view.w / 2)) - (photo.x + (photo.w / 2)))).toBeLessThanOrEqual(1);
        expect(Math.abs((view.y + (view.h / 2)) - (photo.y + (photo.h / 2)))).toBeLessThanOrEqual(1);
        await picture(page, `${size.width}x${size.height}-open`);

        // The middle stays in the middle, and what was left empty is used.
        await page.getByRole('button', { name: 'Zoom in' }).click();
        await expect.poll(() => zoom(page)).toBeCloseTo(1.5, 2);
        const near = await boxes(page);
        expect(near.view).toEqual(view);
        expect(near.photo.w / photo.w).toBeCloseTo(1.5, 1);
        expect(Math.abs((near.photo.x + (near.photo.w / 2)) - (view.x + (view.w / 2)))).toBeLessThanOrEqual(2);
        expect(Math.abs((near.photo.y + (near.photo.h / 2)) - (view.y + (view.h / 2)))).toBeLessThanOrEqual(2);
        await picture(page, `${size.width}x${size.height}-zoomed`);
        await page.getByRole('button', { name: 'Zoom out' }).click();
        await expect.poll(() => zoom(page)).toBeCloseTo(1, 2);
        await expect.poll(async () => (await boxes(page)).photo).toEqual(photo);
    });
}

for (const width of [768, 980]) {
    test(`a hold at the right edge comes out from under its card, and the photo goes back (${width} px)`, async ({ page, world }) => {
        await openWideEditor(page, world, { width, height: 1000 });
        const before = (await boxes(page)).photo, right = await outermost(page, true), left = await outermost(page, false);
        await press(page, right);
        await expect.poll(() => inSight(page, right)).toBe(true);
        const now = (await boxes(page)).photo;
        expect({ w: now.w, h: now.h, y: now.y }, 'only moved to the side').toEqual({ w: before.w, h: before.h, y: before.y });
        await picture(page, `${width}-right-edge`);

        // The buttons zoom about it.
        await page.getByRole('button', { name: 'Zoom in' }).click();
        await expect.poll(() => zoom(page)).toBeCloseTo(1.5, 2);
        expect(await inSight(page, right), 'zoomed').toBe(true);
        await page.getByRole('button', { name: 'Zoom out' }).click();
        await expect.poll(() => zoom(page)).toBeCloseTo(1, 2);
        expect(await inSight(page, right), 'and back').toBe(true);
        await letGo(page);
        await expect(page.locator('.wall-hold-card')).toHaveCount(0);
        await expect.poll(async () => (await boxes(page)).photo).toEqual(before);

        // One that is in sight anyway does not move it, and with the card open it can be moved by hand.
        await press(page, left);
        await page.waitForTimeout(500);
        expect((await boxes(page)).photo).toEqual(before);
        const { view, photo } = await boxes(page);
        await page.mouse.move(view.x + 250, photo.y - 40);
        await page.mouse.down();
        await page.mouse.move(view.x + 100, photo.y - 40, { steps: 5 });
        await page.mouse.up();
        expect((await boxes(page)).photo.x).toBeLessThan(before.x - 100);
    });
}

test('zoomed in, the photo\'s right edge comes out from under the round buttons (980 px)', async ({ page, world }) => {
    await openWideEditor(page, world, { width: 980, height: 1000 });
    const zoomIn = page.getByRole('button', { name: 'Zoom in' });
    await zoomIn.click();
    await expect.poll(() => zoom(page)).toBeCloseTo(1.5, 2);
    await zoomIn.click();
    await expect.poll(() => zoom(page)).toBeCloseTo(2.25, 2);
    await expect.poll(() => page.locator('.editing .photo-viewport').evaluate(v => {
        v.scrollLeft = v.scrollWidth;
        const photo = v.querySelector('img.wall-photo').getBoundingClientRect();
        return photo.right - document.querySelector('.wall-floats').getBoundingClientRect().left;
    }), 'how far the photo reaches under the buttons').toBeLessThanOrEqual(0.5);
    await picture(page, '980-past-the-edge');

    const zoomOut = page.getByRole('button', { name: 'Zoom out' });
    await zoomOut.click();
    await zoomOut.click();
    await expect.poll(() => zoom(page)).toBeCloseTo(1, 2);
    await expect.poll(() => page.locator('.editing .photo-viewport').evaluate(v => v.scrollWidth - v.clientWidth), 'no room beside the whole photo')
        .toBeLessThanOrEqual(0);
});

// The service worker's own requests would pass page.route by.
test.describe('before the photo is there', () => {
    test.use({ serviceWorkers: 'block' });

    test('the editor\'s photo and holds are not seen until its shape is known', async ({ page, world }) => {
        const waiting = [];
        let holding = true;
        await page.route(/\/api\/walls\/[^/]+\/(a\/|photo|panels\/[^/]+\/photo)/, route => (holding ? waiting.push(route) : route.continue()));
        await page.setViewportSize({ width: 1280, height: 900 });
        // Not openWideEditor: it waits for the photo. Nor does the sign-in wait for the page's pictures.
        await page.goto(`/dev/login?userId=${world.users.wes.id}&returnUrl=${encodeURIComponent(`/walls/${world.walls.large.id}`)}`,
            { waitUntil: 'domcontentloaded' });
        await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.wall-top')).toBeVisible({ timeout: 1500 }));
        const layer = page.locator('.editing .photo-editor');
        const opacity = () => layer.evaluate(e => getComputedStyle(e).opacity);
        await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
        expect(waiting.length, 'the photo is held back').toBeGreaterThan(0);
        expect(await opacity()).toBe('0');

        holding = false;
        await Promise.all(waiting.splice(0).map(route => route.continue()));
        await expect.poll(opacity).toBe('1');
    });
});

test('it opens on the wall in it, and the round button changes between the whole photo and the wall', async ({ page, world }) => {
    await openWideEditor(page, world);
    const frame = [0.5, 0.3, 0.8, 0.7];
    await page.locator('.editing .photo-viewport').evaluate((v, f) => window.bwWallPhone.open(v, f), frame);
    const wall = async () => {
        const { view, photo } = await boxes(page);
        const w = { l: photo.x + (frame[0] * photo.w), r: photo.x + (frame[2] * photo.w), t: photo.y + (frame[1] * photo.h), b: photo.y + (frame[3] * photo.h) };
        return {
            inside: w.l >= view.x - 1 && w.r <= view.x + view.w + 1 && w.t >= view.y - 1 && w.b <= view.y + view.h + 1,
            share: Math.max((w.r - w.l) / view.w, (w.b - w.t) / view.h).toFixed(2),
        };
    };
    expect(await wall()).toEqual({ inside: true, share: '0.98' });
    const fit = page.getByRole('button', { name: 'Show the whole photo, or fill the screen' });
    await fit.click();
    await expect.poll(() => zoom(page)).toBe(1);
    await fit.click();
    await expect.poll(wall).toEqual({ inside: true, share: '0.98' });
});
