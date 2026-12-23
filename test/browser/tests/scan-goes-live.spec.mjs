// A new wall whose first scan went live by itself: the page says that nobody has checked its holds, leads to the hold editor,
// and stops saying so once somebody has. Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const banner = page => page.locator('.lookover-banner');

async function pictures(page, name) {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    for (const [width, height] of [[390, 844], [1280, 800]]) {
        await page.setViewportSize({ width, height });
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.evaluate(() => Promise.all(document.getAnimations().filter(a => a instanceof CSSTransition).map(a => a.finished.catch(() => {}))));
            expect(await banner(page).evaluate(e => e.scrollWidth <= e.clientWidth)).toBe(true);
            await page.screenshot({ path: `.out/shots/goes-live-${name}-${width}-${colorScheme}.png` });
        }
    }
}

test('a wall made by its first scan asks to check its holds until somebody did', async ({ page, world, browserName }) => {
    test.setTimeout(180000);
    const wall = `/walls/${world.walls[`scanLive-${browserName}`].id}`;
    await signIn(page, world.users.timo, wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(banner(page)).toContainText('4 holds found, nobody has checked them yet.');
    await expect(banner(page).getByRole('button')).toHaveCount(0);
    await pictures(page, 'member');

    await page.context().clearCookies();
    await signIn(page, world.users.sina, wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(banner(page)).toContainText('Delete what is not a hold');
    await expect(banner(page).getByRole('button')).toHaveText(['Check the holds', 'All checked']);
    const [a, b] = await Promise.all(['Check the holds', 'All checked'].map(name => banner(page).getByRole('button', { name }).boundingBox()));
    expect(Math.abs(a.y - b.y)).toBeLessThan(1);
    expect(Math.abs(a.height - b.height)).toBeLessThan(1);
    await pictures(page, 'admin');

    await banner(page).getByRole('button', { name: 'Check the holds' }).click();
    await expect(page.locator('.wall-edit-fab.editing')).toBeVisible();
    await expect(banner(page).getByRole('button', { name: 'Check the holds' })).toHaveCount(0);
    await pictures(page, 'editing');
    await page.locator('.wall-edit-fab').click();
    await expect(banner(page).getByRole('button', { name: 'Check the holds' })).toBeVisible();

    await banner(page).getByRole('button', { name: 'All checked' }).click();
    await expect(banner(page)).toHaveCount(0);
    await page.goto(wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(banner(page)).toHaveCount(0);
});
