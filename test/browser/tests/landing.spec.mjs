// The landing page of the official instance (Blocwerk__OfficialInstance, a second app on the same data; see
// harness/environment.mjs): a signed-out visitor at "/" sees it, its tabs are pages of their own, "Open the app" leads a guest
// to what they can browse (public walls and gyms) and a signed-in person to the walls list, who is also sent on from "/".
import fs from 'node:fs';
import { test, expect } from '../harness/fixtures.mjs';
import { stateFile } from '../harness/environment.mjs';
import { pictures } from '../harness/pictures.mjs';

const official = () => JSON.parse(fs.readFileSync(stateFile, 'utf8')).officialURL;

test('a signed-out visitor sees the landing page, and Open the app leads to what a guest can browse', async ({ page }) => {
    await page.goto(official() + '/');
    await expect(page.locator('.lp h1')).toHaveText('Blocwerk.');
    await expect(page.locator('.lp-tag')).toHaveText('Your wall, hold by hold.');
    await expect(page.locator('.lp-badge')).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);

    await page.locator('.lp-hero').getByRole('link', { name: 'Open the app' }).click();
    await expect(page).toHaveURL(/\/public\/walls/);
});

for (const width of [320, 360, 390, 1280]) {
    test(`the top menu of the landing page is all on the screen at ${width}`, async ({ page }) => {
        await page.setViewportSize({ width, height: 844 });
        await page.goto(official() + '/');
        for (const name of ['Home', 'Features', 'Docs', 'For gym owners', 'Open the app']) {
            const link = await page.locator('.lp-tabs').getByRole('link', { name, exact: true }).boundingBox();
            expect(link.x, `${name} starts on the screen`).toBeGreaterThanOrEqual(0);
            expect(link.x + link.width, `${name} ends on the screen`).toBeLessThanOrEqual(width);
        }

        await pictures(page, width)('landing-menu', { screen: true });
    });
}

test('Open the app leads a signed-in person to the walls list', async ({ page, world }) => {
    await page.goto(official() + '/dev/login?userId=' + world.users.lena.id + '&returnUrl=' + encodeURIComponent('/about/docs'));
    await page.locator('.lp-tabs').getByRole('link', { name: 'Open the app' }).click();
    await expect(page).toHaveURL(/\/walls$/);
    await expect(page.locator('.lp')).toHaveCount(0);
});

test('Features, Docs and For gym owners are pages anyone can open', async ({ page }) => {
    for (const [path, heading] of [['/about/features', 'Features'], ['/about/docs', 'Documentation'], ['/gym-owners', 'For gym owners']]) {
        await page.goto(official() + path);
        await expect(page.locator('.lp h1')).toHaveText(heading);
        await expect(page.locator('.lp-tabs a[aria-current="page"]')).toHaveCount(1);
    }
    await expect(page.getByRole('link', { name: 'Find it in the list of gyms' })).toHaveAttribute('href', '/gyms');
});

test('a signed-in person at "/" is sent on, not shown the landing page', async ({ page, world }) => {
    await page.goto(official() + '/dev/login?userId=' + world.users.lena.id + '&returnUrl=' + encodeURIComponent('/walls'));
    await page.goto(official() + '/');
    await expect(page).toHaveURL(/\/walls/);
    await expect(page.locator('.lp')).toHaveCount(0);
});

test('an instance without the setting keeps its Get Started page and has no landing pages', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('link', { name: 'Get Started' })).toBeVisible();
    await expect(page.locator('.lp')).toHaveCount(0);
    await page.goto('/about/docs');
    await expect(page.locator('.lp')).toHaveCount(0);
});

// BW_PICTURES names a folder that gets a picture of each page, light and dark; either way nothing may scroll sideways.
for (const width of [430, 1440]) {
    test(`the four pages at ${width} fit the screen`, async ({ page }) => {
        await page.setViewportSize({ width, height: 900 });
        const shoot = pictures(page, width);
        for (const [path, name] of [['/', 'landing-home'], ['/about/features', 'landing-features'], ['/about/docs', 'landing-docs'], ['/gym-owners', 'landing-gyms']]) {
            await page.goto(official() + path);
            await expect(page.locator('.lp h1')).toBeVisible();
            await shoot(name);
        }
    });
}
