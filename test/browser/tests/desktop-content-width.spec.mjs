// On a wide window the top-level pages keep a readable centred column, the navigation stays the phone bar, and the
// public footer sits at the bottom of a short page, clear of the guest tab bar. Wall pages keep the whole width.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { box, liveWall } from '../harness/box.mjs';

const DESKTOP = { width: 1440, height: 900 };

test('a guest on the wall list: centred column, footer at the bottom and above the tab bar', async ({ page }) => {
    await page.setViewportSize(DESKTOP);
    await page.goto('/public/walls');
    const list = page.locator('.wall-list').first();
    await expect(list).toBeVisible();
    const column = await box(list);
    expect(column.width).toBeLessThanOrEqual(1041);
    expect(Math.abs((column.left + column.right) / 2 - DESKTOP.width / 2)).toBeLessThan(2);

    // Scrolled and measured together, again if the live page took over in between.
    await expect(async () => {
        await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight));
        const bar = await box(page.locator('.bw-tabbar'));
        const links = await page.locator('.public-footer a').evaluateAll(items => items.map(i => i.getBoundingClientRect().bottom));
        expect(links).toHaveLength(3);
        for (const bottom of links) {
            expect(bottom).toBeGreaterThan(0);
            expect(bottom).toBeLessThanOrEqual(bar.top + 1);
        }

        const footer = await box(page.locator('.public-footer'));
        expect(footer.bottom).toBeGreaterThanOrEqual(DESKTOP.height - 1);
    }).toPass({ timeout: 15000 });
});

test('Tools is a readable column too, wider than the phone column', async ({ page }) => {
    await page.setViewportSize(DESKTOP);
    await page.goto('/tools');
    const tools = page.locator('.guides-page');
    await expect(tools).toBeVisible();
    const column = await box(tools);
    expect(column.width).toBeGreaterThan(900);
    expect(column.width).toBeLessThanOrEqual(1041);
});

test('signed in: Activity keeps a readable column and the tab bar stays', async ({ page, world }) => {
    await page.setViewportSize(DESKTOP);
    await signIn(page, world.users.lena, '/activity');
    const activity = page.locator('.activity-page');
    await expect(activity).toBeVisible();
    expect((await box(activity)).width).toBeLessThanOrEqual(1041);
    await expect(page.locator('.bw-tabbar')).toBeVisible();
});

test('a wall page keeps the whole width, uncapped by the readable column', async ({ page, world }) => {
    await page.setViewportSize(DESKTOP);
    const wall = world.walls.landing;
    await signIn(page, world.users.lena, `/walls/${wall.id}`);
    await page.goto(`/walls/${wall.id}`);
    const carousel = page.locator('.wall-carousel:not(.carousel-pending)');
    await liveWall(page);
    await expect(carousel).toBeVisible();
    expect((await box(carousel)).width).toBeGreaterThan(1100);
    await expect(page.locator('.wall-list')).toHaveCount(0);
});
