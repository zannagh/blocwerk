// "Undo the last update" in the wall settings: what stays behind is listed by name, the confirm asks once, and the undo
// works. Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { fits, liveWall } from '../harness/box.mjs';

const sizes = [{ width: 402, height: 874 }, { width: 1440, height: 900 }];
const section = page => page.locator('section[aria-labelledby="undo-update-title"]');

async function openSettings(page) {
    const card = page.locator('details[data-reveal~="wall-panels"]');
    // A shared, loaded host can take far longer than the default to build the wall page.
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(card).toBeAttached();
    await card.evaluate(c => { c.open = true; });
    await expect(section(page)).toBeVisible();
}

test('the undo lists what stays behind, asks once, and brings the old wall back', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'the undo changes the one seeded wall');
    test.setTimeout(300000);
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await signIn(page, world.users.uma, `/walls/${world.walls.undo.id}?view=settings`);
    for (const size of sizes) {
        for (const scheme of ['light', 'dark']) {
            await page.setViewportSize(size);
            await page.emulateMedia({ colorScheme: scheme });
            await page.goto(`/walls/${world.walls.undo.id}?view=settings`);
            await liveWall(page);
            await openSettings(page);
            const s = section(page);
            await expect(s).toContainText('Boulders that cannot come along and become historic: 1');
            await expect(s).toContainText('Set since, stays behind');
            await expect(s).toContainText('Holds edited or added since: this work does not come along: 4');
            await expect(s).toContainText('Set since, comes along');
            await expect(s).toContainText('no earlier one is stored');
            await s.scrollIntoViewIfNeeded();
            await fits(s);
            expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
            await s.evaluate(e => e.scrollIntoView({ block: 'start' }));
            await page.screenshot({ path: `.out/shots/undo-${size.width}-${scheme}.png` });
            await s.getByRole('button', { name: 'Undo this update' }).click();
            const confirm = s.getByRole('button', { name: 'Undo the update' });
            await expect(confirm).toBeVisible();
            await confirm.scrollIntoViewIfNeeded();
            await page.screenshot({ path: `.out/shots/undo-${size.width}-${scheme}-confirm.png` });
            await s.getByRole('button', { name: 'Cancel' }).click();
            await expect(confirm).toHaveCount(0);
        }
    }

    const s = section(page);
    await s.getByRole('button', { name: 'Undo this update' }).click();
    await s.getByRole('button', { name: 'Undo the update' }).click();
    await expect(s.getByRole('status')).toContainText('The update was undone.');
    await expect(s.getByRole('button', { name: 'Undo this update' })).toHaveCount(0);
    await page.screenshot({ path: '.out/shots/undo-done.png' });
    expect(errors).toEqual([]);

    // The model belonged to the undone version: no 3D switch on the wall any more.
    await page.goto(`/walls/${world.walls.undo.id}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached();
    await expect(page.locator('a[href$="/3d"]')).toHaveCount(0);
});
