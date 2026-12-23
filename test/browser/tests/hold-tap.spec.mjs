// A finger's tap on the wall view's photo outlines the hold under it and says what it is (hold-tap.js), in Chromium and in
// WebKit, on a phone. Noor's wall has two panels with the same three holds on each, all used by one boulder (SeedCompare).
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone 15' });

const HOLDS = [{ x: 0.25, y: 0.55 }, { x: 0.5, y: 0.55 }, { x: 0.75, y: 0.55 }];
const EMPTY = { x: 0.4, y: 0.15 };

const viewport = page => page.locator('.photo-viewport:has(svg.hold-tap-layer)');
const outline = page => viewport(page).locator('.hold-shine:not(.dark, .base)');
const label = page => viewport(page).locator('.hold-tap-label');

async function openWall(page, world) {
    await signIn(page, world.users.noor, `/walls/${world.walls.compare.id}`);
    const photo = viewport(page).locator('img.wall-photo');
    await expect(photo).toBeInViewport({ ratio: 0.9 });
    await expect.poll(() => photo.evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
}

/** Where a spot of the photo is on the screen. */
const spot = (page, { x, y }) => viewport(page).locator('img.wall-photo').evaluate((photo, [px, py]) => {
    const box = photo.getBoundingClientRect();
    return { x: box.left + (box.width * px), y: box.top + (box.height * py) };
}, [x, y]);

async function tap(page, at) {
    const { x, y } = await spot(page, at);
    await page.touchscreen.tap(x, y);
}

/**
 * The holds arrive a moment after the photo, and once more with the boulders that use them, which clears the outline: the
 * first tap is tried again until the label knows the boulder. After that every tap counts.
 */
const tapUntilOutlined = (page, hold) => expect(async () => {
    await tap(page, hold);
    await expect(outline(page)).toHaveCount(1, { timeout: 500 });
    await expect(label(page)).toHaveText('used by 1 boulder', { timeout: 500 });
}).toPass({ timeout: 15000 });

/** The outline is one, and lies around that hold: its middle is less than 2 px off. */
async function expectOutlined(page, hold) {
    await expect(outline(page)).toHaveCount(1);
    const { x, y } = await spot(page, hold);
    const drawn = await outline(page).locator('.hold-shine-main > *').evaluate(shape => {
        const box = shape.getBoundingClientRect();
        return { x: box.left + (box.width / 2), y: box.top + (box.height / 2) };
    });
    expect(Math.hypot(drawn.x - x, drawn.y - y)).toBeLessThan(2);
    await expect(label(page)).toHaveText('used by 1 boulder');
    await expect(label(page)).toBeVisible();
}

test('a finger on a hold of the wall view outlines it, on another one that one, and on the bare wall none', async ({ page, world }) => {
    await openWall(page, world);
    await expect(outline(page)).toHaveCount(0);

    await tapUntilOutlined(page, HOLDS[0]);
    await expectOutlined(page, HOLDS[0]);
    for (const hold of [HOLDS[1], HOLDS[2], HOLDS[0]]) {
        await tap(page, hold);
        await expectOutlined(page, hold);
    }

    await tap(page, EMPTY);
    await expect(outline(page)).toHaveCount(0);
    await expect(label(page)).toBeHidden();
});

test('on the next panel a finger outlines that panel\'s holds', async ({ page, world }) => {
    await openWall(page, world);
    const first = await viewport(page).locator('img.wall-photo').getAttribute('alt');
    await tapUntilOutlined(page, HOLDS[0]);

    await page.getByTitle('Panel to the right').tap();
    await expect(viewport(page).locator('img.wall-photo')).not.toHaveAttribute('alt', first);
    await expect(outline(page), 'the outline of the panel before is gone').toHaveCount(0);
    await tapUntilOutlined(page, HOLDS[2]);
    await expectOutlined(page, HOLDS[2]);
});
