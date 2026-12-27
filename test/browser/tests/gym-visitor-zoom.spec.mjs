// A visitor who is not signed in zooms and pans the server's drawing of a gym's map, and taps still follow its links.
import { test, expect } from '../harness/fixtures.mjs';

const box = page => page.locator('.gym-plan-stage > svg').evaluate(svg => svg.getAttribute('viewBox').split(' ').map(Number));

for (const width of [390, 1280]) {
    test(`a visitor zooms, pans and goes back to the whole floor at ${width}`, async ({ page, world }) => {
        const gym = world.mapGyms.floors;
        await page.setViewportSize({ width, height: 800 });
        await page.goto(`/public/gyms/${gym.id}`);
        const svg = page.locator('.gym-plan-stage > svg');
        await expect(svg).toBeVisible();
        const home = await box(page);
        await expect(page.locator('.gym-plan-whole')).toBeHidden();

        // A pinch on a touchpad is ctrl and the wheel.
        const at = await svg.boundingBox();
        await page.mouse.move(at.x + at.width / 2, at.y + at.height / 2);
        await page.keyboard.down('Control');
        await page.mouse.wheel(0, -300);
        await page.keyboard.up('Control');
        await expect.poll(async () => (await box(page))[2]).toBeLessThan(home[2] * 0.8);
        await expect(page.locator('.gym-plan-whole')).toBeVisible();

        const zoomed = await box(page);
        await page.mouse.down();
        await page.mouse.move(at.x + at.width / 2 + 60, at.y + at.height / 2 + 30, { steps: 5 });
        await page.mouse.up();
        const moved = await box(page);
        expect(moved[0]).toBeLessThan(zoomed[0]);
        expect(moved[2]).toBeCloseTo(zoomed[2], 3);
        // The drag was no tap: nothing opened.
        await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}$`));

        await page.locator('.gym-plan-whole').click();
        await expect.poll(async () => (await box(page))[2]).toBeCloseTo(home[2], 1);
        await expect(page.locator('.gym-plan-whole')).toBeHidden();
    });
}

test('a tap on a section of the zoomed drawing still opens it', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 800 });
    await page.goto(`/public/gyms/${gym.id}`);
    const svg = page.locator('.gym-plan-stage > svg');
    const at = await svg.boundingBox();
    const link = page.locator('.gym-plan a[aria-label="Mushroom"]');
    const spot = await link.boundingBox();
    await page.mouse.move(spot.x + spot.width / 2, spot.y + spot.height / 2);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -50);
    await page.keyboard.up('Control');
    await expect(page.locator('.gym-plan-whole')).toBeVisible();
    expect(at).toBeTruthy();
    // Not on a dot: this floor is small, so the dots are large here already and a tap on one opens its boulder.
    const now = await link.boundingBox();
    await page.mouse.click(now.x + 6, now.y + now.height / 2);
    await expect(page).toHaveURL(new RegExp(`/sections/${gym.sections.Mushroom}$`));
});
