import path from 'node:path';
import { expect } from './fixtures.mjs';

/**
 * A picture of the whole page, light and dark, and with `screen` also one of what is on the screen without scrolling. Each
 * time nothing may be wider than the screen. BW_PICTURES names the folder; without it only the width is checked.
 */
export function pictures(page, width) {
    return async (name, { screen = false } = {}) => {
        const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(wide, `${name} does not scroll sideways`).toBeLessThanOrEqual(0);
        const folder = process.env.BW_PICTURES;
        if (!folder) {
            return;
        }

        await page.waitForTimeout(1500);
        for (const colorScheme of ['dark', 'light']) {
            await page.emulateMedia({ colorScheme });

            // The buttons fade from one scheme to the other.
            await page.waitForTimeout(400);
            if (screen) {
                await page.screenshot({ path: path.join(folder, `${name}-screen-${width}-${colorScheme}.png`) });
            }

            const [height, scrolled] = await page.evaluate(() => [document.documentElement.scrollHeight, window.scrollY]);
            await page.setViewportSize({ width, height: Math.max(844, height) });
            await page.waitForTimeout(300);
            await page.screenshot({ path: path.join(folder, `${name}-${width}-${colorScheme}.png`) });
            await page.setViewportSize({ width, height: 844 });

            // The tall window lost the place, and the next scheme's picture of the screen would show the top.
            await page.evaluate(y => window.scrollTo(0, y), scrolled);
        }
    };
}
