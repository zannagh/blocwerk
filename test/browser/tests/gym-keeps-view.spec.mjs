// Going back to a gym's map keeps the zoom and pan it was left at (gym-map-keep.js); a fresh visit starts at the whole floor.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const stage = page => page.locator('.gym-map-stage');
const scale = async page => Number(await stage(page).getAttribute('data-scale'));
const kept = page => page.evaluate(() => history.state?.bwGymView ?? null);

async function open(page, world, gym) {
    await signIn(page, world.users.finn, `/gyms/${gym.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await page.waitForSelector('.gym-map-sheet[data-at]');
    // The map is fitted once the canvas has its size: the scale holds still.
    let last = 0;
    await expect.poll(async () => {
        const now = await scale(page);
        const still = now > 0 && Math.abs(now - last) < 0.01;
        last = now;
        return still;
    }).toBe(true);
    return last;
}

for (const width of [390, 1280]) {
    test(`back from another page shows the map at the zoom and pan it was left at, at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
        const gym = world.mapGyms.dense;
        const whole = await open(page, world, gym);

        const canvas = page.locator('.gym-map-stage canvas').first();
        const box = await canvas.boundingBox();
        await page.mouse.move(box.x + box.width * 0.4, box.y + box.height * 0.4);
        await page.keyboard.down('Control');
        await expect.poll(async () => {
            await page.mouse.wheel(0, -60);
            return (await scale(page)) >= whole * 2;
        }, { intervals: [100] }).toBe(true);
        await page.keyboard.up('Control');
        await page.mouse.down();
        await page.mouse.move(box.x + box.width * 0.4 + 50, box.y + box.height * 0.4 + 30, { steps: 5 });
        await page.mouse.up();

        // The view is written once it has rested.
        let before = null;
        await expect.poll(async () => {
            before = await kept(page);
            return before && Math.abs(before.s - (await scale(page))) < 0.01 ? before : null;
        }).not.toBeNull();
        expect(before.s).toBeGreaterThan(whole * 1.9);
        await expect(page.locator('.gym-map-whole')).toBeVisible();

        await page.goto('/');
        await page.goBack();
        await expect(stage(page)).toBeVisible();
        await expect.poll(() => scale(page)).toBeCloseTo(before.s, 1);
        await expect(page.locator('.gym-map-whole')).toBeVisible();
        const after = await kept(page);
        expect(after.at[0]).toBeCloseTo(before.at[0], 1);
        expect(after.at[1]).toBeCloseTo(before.at[1], 1);

        // A visit that leads here anew starts at the whole floor.
        await page.goto('/');
        await page.goto(`/gyms/${gym.id}`);
        await expect.poll(() => scale(page)).toBeCloseTo(whole, 1);
    });
}
