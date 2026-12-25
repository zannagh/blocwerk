// A public wall's 3D page as the app shows it to a visitor (/walls/{w}/3d?frame=app): the site's top bar and the cookie
// note are gone and the stage takes the room of the top bar and the tab bar. The mark that asks for it is the server's
// (Visitor3DInAppTests); here it is set on Theo's own page, as the seed has no public wall, and only the look is tested.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test('inside the app the 3D stage takes the room of the top bar and the tab bar', async ({ page, world }) => {
    await page.setViewportSize({ width: 402, height: 874 });
    await signIn(page, world.users.theo, `/walls/${world.walls.model.id}/3d`);
    const stage = page.locator('.wall3d-page');
    await expect(stage.locator('canvas')).toBeVisible({ timeout: 30000 });
    const bar = page.locator('.bw-topbar');
    await expect(bar).toBeVisible();
    const cookieNote = page.locator('.bw-consent');
    await expect(cookieNote).toBeVisible();

    await page.evaluate(() => {
        const mark = document.createElement('span');
        mark.className = 'wall3d-in-app';
        mark.hidden = true;
        document.querySelector('.wall3d-page').before(mark);
    });

    await expect(bar).toBeHidden();
    await expect(cookieNote).toBeHidden();
    await expect.poll(async () => (await stage.boundingBox()).y).toBe(0);
    // To the bottom, but for the room a banner keeps.
    await expect.poll(() => page.evaluate(() => {
        const banner = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--bw-banner-h')) || 0;
        return Math.abs(innerHeight - banner - document.querySelector('.wall3d-page').getBoundingClientRect().bottom);
    })).toBeLessThanOrEqual(1);
});
