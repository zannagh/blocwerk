// On a wide window the top-level pages keep a readable centred column, the navigation stays the phone bar, and the
// public footer sits at the bottom of a short page.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const DESKTOP = { width: 1440, height: 900 };
const box = locator => locator.evaluate(el => el.getBoundingClientRect().toJSON());

test('a guest on the wall list: centred column, footer at the bottom', async ({ page }) => {
    await page.setViewportSize(DESKTOP);
    await page.goto('/public/walls');
    const list = page.locator('.wall-list').first();
    await expect(list).toBeVisible();
    const column = await box(list);
    expect(column.width).toBeLessThanOrEqual(1041);
    expect(Math.abs((column.left + column.right) / 2 - DESKTOP.width / 2)).toBeLessThan(2);

    const footer = await box(page.locator('.public-footer'));
    expect(footer.bottom).toBeGreaterThanOrEqual(DESKTOP.height - 1);
});

test('signed in: Activity keeps a readable column and the tab bar stays', async ({ page, world }) => {
    await page.setViewportSize(DESKTOP);
    await signIn(page, world.users.lena, '/activity');
    const activity = page.locator('.activity-page');
    await expect(activity).toBeVisible();
    expect((await box(activity)).width).toBeLessThanOrEqual(1041);
    await expect(page.locator('.bw-tabbar')).toBeVisible();
});
