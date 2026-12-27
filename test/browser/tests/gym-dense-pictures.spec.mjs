// A floor of 121 boulders as a visitor and a member see it zoomed out: dots that do not chain, pills that do not lie over each other.
// BW_PICTURES names a folder that gets pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

for (const width of [390, 1280]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of the dense floor, visitor and member, at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
            await page.emulateMedia({ colorScheme });
            const gym = world.mapGyms.dense;
            page.on('console', m => console.log('CONSOLE', m.type(), m.text()));
            page.on('pageerror', e => console.log('PAGEERROR', String(e)));
            await page.goto(`/public/gyms/${gym.id}`);
            await expect(page.locator('.gym-plan-stage > svg')).toHaveAttribute('data-live', 'true');
            await page.waitForTimeout(500);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `visitor-${width}-${colorScheme}.png`) });

            await signIn(page, world.users.finn, `/gyms/${gym.id}`);
            const cookies = page.getByRole('button', { name: 'OK', exact: true });
            await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
            await page.waitForSelector('.gym-map-sheet[data-at]');
            await page.waitForTimeout(800);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `member-${width}-${colorScheme}.png`) });
        });
    }
}
