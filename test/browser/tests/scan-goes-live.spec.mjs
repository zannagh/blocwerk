// A new wall whose first scan went live by itself: the page says that nobody has checked its holds, leads to the hold editor,
// and stops saying so once somebody has. Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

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

// Before the next test, which checks the holds and takes the notice off the same wall.
test('what is unfolded about the model while the page still loads stays unfolded', async ({ page, world, browserName }) => {
    test.setTimeout(120000);
    await signIn(page, world.users.sina, `/walls/${world.walls[`scanLive-${browserName}`].id}`);
    const more = banner(page).locator('details');
    await more.locator('summary').click({ timeout: 60000 });
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(500);
    expect(await more.evaluate(e => e.open)).toBe(true);
    await more.locator('summary').click();
    await page.waitForTimeout(500);
    expect(await more.evaluate(e => e.open)).toBe(false);
});

test('a wall made by its first scan asks to check its holds until somebody did', async ({ page, world, browserName }) => {
    test.setTimeout(180000);
    const wall = `/walls/${world.walls[`scanLive-${browserName}`].id}`;
    await signIn(page, world.users.timo, wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(banner(page)).toContainText('4 holds found, nobody has checked them yet.');
    await expect(banner(page).getByRole('button')).toHaveCount(0);
    await expect(banner(page)).not.toContainText('3D model');
    await pictures(page, 'member');

    await page.context().clearCookies();
    await signIn(page, world.users.sina, wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(banner(page)).toContainText('Delete what is not a hold');
    await expect(banner(page).getByRole('button')).toHaveText(['Check the holds', 'All checked', 'Start this wall again']);
    await expect(banner(page)).toContainText('The 3D model is not checked either. Measured angle: 32°.');
    const more = banner(page).locator('details');
    await expect(more.locator('li').first()).toBeHidden();
    expect((await more.locator('summary').boundingBox()).height).toBeGreaterThanOrEqual(44);
    const [a, b] = await Promise.all(['Check the holds', 'All checked'].map(name => banner(page).getByRole('button', { name }).boundingBox()));
    expect(Math.abs(a.y - b.y)).toBeLessThan(1);
    expect(Math.abs(a.height - b.height)).toBeLessThan(1);
    await pictures(page, 'admin');
    await more.locator('summary').click();
    await expect(more.locator('li')).toHaveText([
        /^1 plain area beside the climbing wall was left out \(3\.2\sm²\)\.$/,
        'Surface 2 is a slab, 8° off vertical. Slab angles cannot be set, so it counts as vertical.',
        'Wrong angle? Change it in the settings.',
        'Wrong shape? Start this wall again before anybody sets a boulder.',
    ]);
    await pictures(page, 'admin-unfolded');

    await banner(page).getByRole('button', { name: 'Check the holds' }).click();
    await expect(page.locator('.wall-edit-fab.editing')).toBeVisible();
    await expect(banner(page).getByRole('button', { name: 'Check the holds' })).toHaveCount(0);
    await expect(banner(page)).not.toContainText('model');
    await pictures(page, 'editing');
    await page.locator('.wall-edit-fab').click();
    await expect(banner(page).getByRole('button', { name: 'Check the holds' })).toBeVisible();

    // The way back leads to the settings, which ask before anything happens.
    // Pressed again where the page came back: one that stands still for half a second on its way there turns round.
    const again = page.locator('section[aria-labelledby="start-again-title"]');
    await clickUntil(banner(page).getByRole('button', { name: 'Start this wall again' }),
        () => expect(again.getByRole('button', { name: 'Empty this wall and start again' })).toBeInViewport({ timeout: 3000 }));
    await page.goto(wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });

    await banner(page).getByRole('button', { name: 'All checked' }).click();
    await expect(banner(page)).toHaveCount(0);
    await page.goto(wall);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(banner(page)).toHaveCount(0);
});
