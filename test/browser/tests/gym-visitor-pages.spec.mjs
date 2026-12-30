// A gym's pages for a visitor without an account: info, map and sections, turned without a circuit.
import path from 'node:path';
import { test, expect } from '../harness/fixtures.mjs';
import { pageAtRest, turnTo } from '../harness/gym-pages.mjs';

const live = page => page.waitForFunction(() => !!document.querySelector('.guest-gym .wall-carousel')?._bwCarousel);

test('names, dots and arrow keys turn a visitor\'s pages, and Back finds the list', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/public/gyms/${gym.id}`);
    await live(page);
    await expect.poll(() => pageAtRest(page)).toBe('map');
    await page.keyboard.press('ArrowLeft');
    await expect.poll(() => pageAtRest(page)).toBe('info');
    await expect(page.locator('.carousel-names [aria-current]')).toHaveText('Info');
    await expect(page.locator('.gym-where')).toContainText('Saegeweg 3');
    const words = await page.locator('.gym-info a.btn-primary').evaluate(el => getComputedStyle(el).color);
    expect(words, 'a button is no link in the accent').toBe('rgb(255, 255, 255)');
    await page.locator('.carousel-dots').getByRole('link', { name: 'Sections' }).click();
    await expect.poll(() => pageAtRest(page)).toBe('list');
    await expect(page).toHaveURL(/view=list/);
    await page.locator('.gym-map-card', { hasText: 'Mushroom' }).click();
    await expect(page.locator('h1')).toHaveText('Mushroom');
    await page.goBack();
    await expect.poll(() => pageAtRest(page)).toBe('list');
});

test('at 1024 a visitor\'s column changes between sections and info', async ({ page, world }) => {
    await page.setViewportSize({ width: 1024, height: 768 });
    await page.goto(`/public/gyms/${world.mapGyms.floors.id}`);
    await live(page);
    const names = page.locator('.carousel-beside');
    await expect(names.getByRole('link')).toHaveText(['Sections', 'Info']);
    await expect(names.locator('[aria-current]')).toHaveText('Sections');
    await names.getByRole('link', { name: 'Info' }).click();
    await expect(page.locator('.gym-where')).toBeVisible();
    await expect(names.locator('[aria-current]')).toHaveText('Info');
});

test('at 1280 a visitor has all three side by side', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto(`/public/gyms/${world.mapGyms.floors.id}`);
    await live(page);
    const [info, map, list] = await Promise.all(['.gym-info-page', '.gym-plan-stage > svg', '.gym-list-page'].map(part => page.locator(part).boundingBox()));
    expect(info.x + info.width).toBeLessThanOrEqual(map.x + 1);
    expect(map.x + map.width).toBeLessThanOrEqual(list.x + 1);
    expect(map.height).toBeGreaterThan(300);
    expect(info.x).toBeLessThanOrEqual(1);
    expect(list.x + list.width).toBeGreaterThanOrEqual(1264);
});

test.describe('without scripts', () => {
    test.use({ javaScriptEnabled: false });
    test('the pages show, and a name leads to its page', async ({ page, world }) => {
        await page.setViewportSize({ width: 390, height: 844 });
        await page.goto(`/public/gyms/${world.mapGyms.floors.id}`);
        await page.locator('.carousel-names a', { hasText: 'Sections' }).click();
        await expect(page.locator('.gym-map-card').first()).toBeInViewport();
    });
});

for (const [width, height] of [[390, 844], [1024, 768], [1280, 800]]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of a visitor's pages at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height });
            await page.emulateMedia({ colorScheme });
            const shoot = async name => {
                await page.waitForTimeout(800);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-guest-${name}-${width}-${colorScheme}.png`) });
            };
            await page.goto(`/public/gyms/${world.mapGyms.floors.id}`);
            await live(page);
            await shoot('map');
            await turnTo(page, 'Info');
            await shoot('info');
            await turnTo(page, 'Sections');
            await shoot('list');
            await page.goto(`/public/gyms/${world.gym.id}`);
            await live(page);
            await shoot('nomap');
        });
    }
}
