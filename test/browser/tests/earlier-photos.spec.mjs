// "Earlier photos" in the wall settings: the list, the question with its word about the undo, and what the page and a saved
// copy hold afterwards. Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const sizes = [{ width: 390, height: 844 }, { width: 1280, height: 800 }];
const section = page => page.locator('section[aria-labelledby="earlier-photos-title"]');

async function openSettings(page, wallId) {
    await page.goto(`/walls/${wallId}?view=settings`);
    // A shared, loaded host can take far longer than the default to build the wall page.
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await page.locator('details.settings-card', { has: page.getByRole('heading', { name: 'Wall Shape' }) }).evaluate(c => { c.open = true; });
    await expect(section(page)).toBeVisible();
}

test('an admin removes an earlier photo, and it is grey from then on', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'the removal changes the one seeded wall');
    test.setTimeout(300000);
    const wallId = world.walls.earlier.id;
    await signIn(page, world.users.enya, `/walls/${wallId}?view=settings`);
    for (const size of sizes) {
        for (const scheme of ['light', 'dark']) {
            await page.setViewportSize(size);
            await page.emulateMedia({ colorScheme: scheme });
            await openSettings(page, wallId);
            const photo = section(page).getByRole('button', { name: 'Remove: Centre panel' });
            await photo.scrollIntoViewIfNeeded();
            await expect.poll(() => photo.locator('img').evaluate(i => i.naturalWidth)).toBeGreaterThan(0);
            expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
            await page.screenshot({ path: `.out/shots/earlier-${size.width}-${scheme}-list.png` });
            await photo.click();
            const dialog = page.getByRole('dialog', { name: 'Remove this photo?' });
            await expect(dialog).toContainText('can still be undone until');
            await expect(dialog.getByRole('button', { name: 'Remove photo' })).toBeInViewport();
            await expect.poll(() => dialog.locator('img').evaluate(i => i.naturalWidth)).toBeGreaterThan(0);
            await page.screenshot({ path: `.out/shots/earlier-${size.width}-${scheme}-ask.png` });
            await dialog.getByRole('button', { name: 'Cancel' }).click();
            await expect(dialog).toHaveCount(0);
        }
    }

    const src = await section(page).locator('img').first().getAttribute('src');
    await section(page).getByRole('button', { name: 'Remove: Centre panel' }).click();
    await page.getByRole('button', { name: 'Remove photo' }).click();
    await expect(section(page).getByRole('status')).toContainText('The photo is removed here.');
    await expect(section(page)).toContainText('by Enya');
    await expect(section(page).getByRole('button')).toHaveCount(0);
    await page.screenshot({ path: '.out/shots/earlier-done.png' });
    expect((await page.request.get(src)).status()).toBe(404);
});
