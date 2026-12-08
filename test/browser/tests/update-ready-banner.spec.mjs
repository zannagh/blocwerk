// A prepared wall update is announced on the wall's overview, to wall admins only, with a link straight to its review.
// Pictures at phone and desktop size in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { actAs, registerKiosk } from '../harness/kiosk.mjs';

const banner = page => page.locator('.update-ready-banner');

for (const width of [375, 1440]) {
    test(`a wall admin is told an update is ready and opens its review (${width}px)`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 812 });
        const wall = world.walls.updateReady;
        await signIn(page, world.users.quinn, `/walls/${wall.id}`);
        await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached();

        await expect(banner(page)).toContainText('An update is ready for review');
        await expect(banner(page)).toBeInViewport({ ratio: 1 });
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        expect(await banner(page).evaluate(e => e.scrollWidth <= e.clientWidth)).toBe(true);
        await expect(page.locator('.wall-main img').first()).toBeVisible();
        await page.screenshot({ path: `.out/shots/update-ready-${width}.png` });

        await banner(page).getByRole('link', { name: 'Review the update' }).click();
        await expect(page).toHaveURL(new RegExp(`/walls/${wall.id}/update$`));
    });
}

test('a wall member is not told about an update waiting for review', async ({ page, world }) => {
    await signIn(page, world.users.remy, `/walls/${world.walls.updateReady.id}`);
    // Absence only means something on the member's own, fully rendered page.
    await expect(page.locator('body')).toHaveAttribute('data-bw-user', world.users.remy.id);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await expect(page.locator('.wall-carousel > .wall-page').nth(1).getByText('Remy').first()).toBeAttached();
    await expect(banner(page)).toHaveCount(0);
});

// The wall's own admin both times, so only the place keeps the banner away.
test('the wall tablet shows no update banner, even to the admin', async ({ page, world }) => {
    const wall = world.walls.updateReady;
    await registerKiosk(page, wall.kiosk);
    await actAs(page, world.users.quinn);
    await page.goto(`/walls/${wall.id}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await expect(page.locator('body')).toHaveAttribute('data-bw-user', world.users.quinn.id);
    await expect(banner(page)).toHaveCount(0);
});

test('a share link shows no update banner, even to the admin', async ({ page, world }) => {
    const wall = world.walls.updateReady;
    await signIn(page, world.users.quinn, `/walls/${wall.id}/shared/browser-harness-update-ready`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await expect(page.locator('body')).toHaveAttribute('data-bw-user', world.users.quinn.id);
    await expect(banner(page)).toHaveCount(0);
});
