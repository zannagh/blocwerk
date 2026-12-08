// A boulder marked for review shows the old and the new photo at once, split by a line the user drags. Moving it reloads
// no photo, and the cut stays under the line when the photo is zoomed. Pictures in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const slider = page => page.getByRole('slider', { name: 'Compare then and now' });
const layer = page => page.locator('.bw-compare-layer');

/** Where the second photo is cut, and where the line is, in screen pixels. */
const cutAndLine = page => page.evaluate(() => {
    const l = document.querySelector('.bw-compare-layer');
    const r = l.getBoundingClientRect();
    const view = l.closest('.photo-viewport').getBoundingClientRect();
    const d = document.querySelector('.bw-compare-divider').getBoundingClientRect();
    const right = parseFloat(l.style.clipPath.match(/inset\([^ ]+ ([\d.]+)%/)?.[1] ?? '0');
    return { cut: r.left + r.width * (1 - right / 100), line: d.left + d.width / 2, view: [view.left, view.width], zoomed: r.width / view.width };
});

async function open(page, world, width) {
    await page.setViewportSize({ width, height: width < 600 ? 812 : 900 });
    await signIn(page, world.users.noor, `/walls/${world.walls.compare.id}/boulders/${world.walls.compare.boulder}`);
    await expect(slider(page)).toBeVisible({ timeout: 60000 });
    for (const img of ['.bw-compare-photo', '.photo-editor img.wall-photo']) {
        await expect.poll(() => page.locator(img).first().evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
    }
    await expect.poll(() => layer(page).evaluate(l => l.style.clipPath)).toContain('inset');
    // The cookie note would lie over the pictures.
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
}

async function dragTo(page, fraction) {
    const view = await page.locator('.panel-viewer .photo-viewport').boundingBox();
    const grip = await page.locator('.bw-compare-grip').boundingBox();
    await page.mouse.move(grip.x + grip.width / 2, grip.y + grip.height / 2);
    await page.mouse.down();
    await page.mouse.move(view.x + view.width * fraction, grip.y + grip.height / 2, { steps: 8 });
    await page.mouse.up();
}

const noSideScroll = page => page.evaluate(() => document.documentElement.scrollWidth <= innerWidth);

for (const width of [375, 1440]) {
    test(`the line compares the old and the new photo without a reload (${width}px)`, async ({ page, world }) => {
        await open(page, world, width);
        await expect(page.locator('.view-toggle')).toHaveCount(0);
        // Each side draws the boulder's three holds on its own photo.
        await expect(layer(page).locator('svg.hold-overlay')).toHaveCount(1);
        await expect(layer(page).locator('svg.hold-overlay > *')).not.toHaveCount(0);
        expect(await noSideScroll(page)).toBe(true);
        await page.screenshot({ path: `.out/shots/compare-${width}.png` });

        // No reload: the two photo elements on screen before the drag are the ones there after it.
        const photos = '.bw-compare-photo, .photo-editor img.wall-photo';
        await page.locator(photos).evaluateAll(imgs => imgs.forEach(i => { i.bwKept = true; }));
        await dragTo(page, 0.8);
        await expect(slider(page)).toHaveAttribute('aria-valuenow', '80');
        const at = await cutAndLine(page);
        expect(Math.abs(at.cut - at.line)).toBeLessThan(2);
        expect(await page.locator(photos).evaluateAll(imgs => imgs.map(i => i.bwKept))).toEqual([true, true]);
        await page.screenshot({ path: `.out/shots/compare-${width}-dragged.png` });

        await slider(page).press('End');
        await expect(slider(page)).toHaveAttribute('aria-valuenow', '100');
        expect(await noSideScroll(page)).toBe(true);
        await slider(page).press('Home');
        await expect(slider(page)).toHaveAttribute('aria-valuenow', '0');
        expect(await noSideScroll(page)).toBe(true);
    });
}

test('the cut stays under the line when zoomed, and the next panel compares too', async ({ page, world }) => {
    await open(page, world, 1440);
    const view = await page.locator('.panel-viewer .photo-viewport').boundingBox();
    // The pointer is on the line itself: the wheel must still reach the photo.
    await page.mouse.move(view.x + view.width * 0.5, view.y + view.height * 0.45);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -60);
    await page.keyboard.up('Control');
    await expect.poll(async () => (await cutAndLine(page)).zoomed).toBeGreaterThan(1.2);
    await expect.poll(async () => {
        const at = await cutAndLine(page);
        return Math.abs(at.cut - at.line);
    }).toBeLessThan(2);
    // The old photo and its outlines are one box inside the zoomed layer.
    const boxes = await layer(page).evaluate(l => ['img', 'svg.hold-overlay'].map(s => l.querySelector(s).getBoundingClientRect().toJSON()));
    for (const side of ['x', 'y', 'width', 'height']) {
        expect(Math.abs(boxes[0][side] - boxes[1][side])).toBeLessThan(1);
    }
    await page.screenshot({ path: '.out/shots/compare-1440-zoomed.png' });

    const first = await layer(page).locator('img').getAttribute('src');
    // Both panels carry as many holds, so the page may open on either: take the one arrow there is.
    await page.locator('.panel-arrow').click();
    await expect.poll(() => layer(page).locator('img').getAttribute('src')).not.toBe(first);
    await dragTo(page, 0.3);
    await expect.poll(async () => {
        const at = await cutAndLine(page);
        return Math.abs(at.cut - at.line);
    }).toBeLessThan(2);
});
