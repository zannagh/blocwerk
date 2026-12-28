// Somebody who is not signed in walks from the front page to a gym's boulder by clicks alone. BW_PICTURES names a folder
// that gets pictures of the way in, light and dark.
import path from 'node:path';
import { test, expect } from '../harness/fixtures.mjs';

test('from the front page to a boulder of a gym without typing an address', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/');
    const guest = page.getByRole('link', { name: 'Continue as a guest' });
    await guest.click();
    await expect(page.locator('h1')).toHaveText('Browse');

    await page.locator('.gym-card', { hasText: 'Old Sawmill' }).click();
    await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}$`));
    await page.locator('.gym-plan a[aria-label="Mushroom"]').click();
    await expect(page.locator('h1')).toHaveText('Mushroom');
    await page.locator('.public-boulder-row').first().click();
    await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}/boulders/`));

    const bar = page.locator('.bw-tabbar');
    await bar.getByRole('link', { name: 'Sign in' }).click();
    await expect(page).toHaveURL(/returnUrl=%2Factivity/);
    await guest.click();
    await expect(page.locator('h1')).toHaveText('Browse');

    // Three tabs on the narrowest phone: Browse, Tools and Sign in.
    await page.setViewportSize({ width: 320, height: 700 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
    const rights = await bar.locator('.nav-item').evaluateAll(items => items.map(i => i.getBoundingClientRect().right));
    expect(rights).toHaveLength(3);
    expect(Math.max(...rights)).toBeLessThanOrEqual(320);
});

test('a signed-out person with a gym link lands on the visitor page of it', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.goto(`/gyms/${gym.id}`);
    await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}$`));
    await page.goto('/gyms');
    await expect(page).toHaveURL(/\/public\/gyms$/);
});

for (const [width, colorScheme] of [[390, 'light'], [390, 'dark'], [1280, 'light']]) {
    test(`pictures of the way in at ${width}, ${colorScheme}`, async ({ page }) => {
        test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
        await page.setViewportSize({ width, height: width === 390 ? 844 : 800 });
        await page.emulateMedia({ colorScheme });
        const shoot = async (url, name, ready) => {
            await page.goto(url);
            await expect(page.locator(ready).first()).toBeVisible();
            await page.waitForTimeout(500);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${colorScheme}.png`) });
        };
        if (width === 390) {
            await shoot('/', 'front', '.guest-entry');
            await shoot('/oauth-select', 'sign-in', '.guest-entry');
        }

        await shoot('/public/walls', 'browse', '.gym-card');
    });
}
