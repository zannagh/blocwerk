// A visitor who is not signed in walks from the gyms to a boulder over the server's drawing of the map.
import { test, expect } from '../harness/fixtures.mjs';

const fits = page => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);

for (const width of [320, 1280]) {
    test(`signed out from the gyms to a boulder at ${width}`, async ({ page, world }) => {
        const gym = world.mapGyms.floors;
        await page.setViewportSize({ width, height: 800 });
        await page.goto('/public/gyms');
        expect(await fits(page)).toBe(true);

        await page.locator('.gym-card', { hasText: 'Old Sawmill' }).click();
        await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}$`));
        await expect(page.locator('.gym-plan svg')).toBeVisible();
        expect(await fits(page)).toBe(true);

        await page.locator('.gym-plan a[aria-label="Mushroom"]').click();
        await expect(page).toHaveURL(new RegExp(`/sections/${gym.sections.Mushroom}$`));
        await expect(page.locator('h1')).toHaveText('Mushroom');
        expect(await fits(page)).toBe(true);

        await page.locator('.public-boulder-row').first().click();
        await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}/boulders/`));
        expect(await fits(page)).toBe(true);

        // The address changes before the page does, and the section's page has such a line too.
        await page.locator('.guest-intro', { hasText: 'to log this boulder' }).getByRole('link', { name: 'Sign in' }).click();
        await expect(page).toHaveURL(new RegExp(`returnUrl=%2Fgyms%2F${gym.id}%2Fboulders%2F`));
    });
}

test('what a visitor may not see is a page that says so, with a 404', async ({ page, world }) => {
    const gym = `/public/gyms/${world.mapGyms.floors.id}`;
    const nobody = '00000000-0000-4000-8000-000000000000';
    for (const path of [`/public/gyms/${nobody}`, `${gym}/sections/${nobody}`, `${gym}/boulders/${nobody}`]) {
        const answer = await page.goto(path);
        expect(answer.status()).toBe(404);
        await expect(page.locator('h1')).toBeVisible();
    }
});
