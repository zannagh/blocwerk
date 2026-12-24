// "Earlier photos" of a wall after two updates: the list in the settings, the question with its word about the undo, "Remove"
// in the gallery, and what the pages and a saved copy show afterwards. Pictures at phone and desktop size in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const sizes = [{ width: 390, height: 844 }, { width: 1280, height: 800 }];
const section = page => page.locator('section[aria-labelledby="earlier-photos-title"]');

async function openSettings(page, wallId) {
    await openWall(page, wallId, 'settings');
    await page.locator('details.settings-card', { has: page.getByRole('heading', { name: 'Wall Shape' }) }).evaluate(c => { c.open = true; });
    await expect(section(page)).toBeVisible();
}

const groups = page => section(page).locator('.earlier-version');

async function openWall(page, wallId, view) {
    await page.goto(`/walls/${wallId}?view=${view}`);
    // A shared, loaded host can take far longer than the default to build the wall page.
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
}

const loaded = img => expect.poll(() => img.evaluate(i => i.naturalWidth)).toBeGreaterThan(0);
const noSideScroll = page => page.evaluate(() => document.documentElement.scrollWidth <= innerWidth);

test('an admin removes earlier photos, and they are grey from then on', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'the removal changes the one seeded wall');
    test.setTimeout(400000);
    const { id: wallId, boulder } = world.walls.earlier;
    await signIn(page, world.users.enya, `/walls/${wallId}?view=settings`);
    const dialog = page.getByRole('dialog', { name: 'Remove this photo?' });

    for (const size of sizes) {
        for (const scheme of ['light', 'dark']) {
            await page.setViewportSize(size);
            await page.emulateMedia({ colorScheme: scheme });
            await openSettings(page, wallId);
            // The last update replaced both photos, the one before it only the centre.
            await expect(groups(page)).toHaveCount(2);
            await expect(groups(page).nth(0).getByRole('button')).toHaveCount(2);
            await expect(groups(page).nth(1).getByRole('button')).toHaveCount(1);
            const photo = groups(page).nth(0).getByRole('button', { name: 'Remove: Centre panel' });
            await photo.scrollIntoViewIfNeeded();
            await loaded(photo.locator('img'));
            expect(await noSideScroll(page)).toBe(true);
            await page.screenshot({ path: `.out/shots/earlier-${size.width}-${scheme}-list.png` });
            await photo.click();
            await expect(dialog).toContainText('can still be undone until');
            await expect(dialog.getByRole('button', { name: 'Remove photo' })).toBeInViewport();
            await loaded(dialog.locator('img'));
            await page.screenshot({ path: `.out/shots/earlier-${size.width}-${scheme}-ask.png` });
            await dialog.getByRole('button', { name: 'Cancel' }).click();
            await expect(dialog).toHaveCount(0);
        }
    }

    // The very first centre photo, from the gallery: the oldest of its pictures. No undo needs it.
    await page.setViewportSize(sizes[0]);
    const first = await groups(page).nth(1).locator('img').getAttribute('src');
    // Without a reload: the gallery is a few slides further on the same page as the settings.
    const gallery = page.locator('.wall-gallery-panel');
    await gallery.locator('.wall-gallery-thumb').last().click();
    const lightbox = page.locator('.wall-lightbox');
    await lightbox.getByRole('button', { name: 'Remove', exact: true }).click();
    await expect(dialog).toContainText('Centre panel');
    await expect(dialog).not.toContainText('can still be undone');
    await loaded(dialog.locator('img'));
    await page.screenshot({ path: '.out/shots/earlier-gallery-ask.png' });
    await dialog.getByRole('button', { name: 'Remove photo' }).click();
    await expect(lightbox).toHaveCount(0);
    await expect(gallery.getByRole('status')).toContainText('The photo is removed here.');
    await expect(gallery.getByRole('status')).toBeInViewport();
    await page.screenshot({ path: '.out/shots/earlier-gallery-done.png' });
    expect((await page.request.get(first)).status()).toBe(404);
    // The settings' list hears of it.
    await expect(groups(page).nth(1).getByRole('button')).toHaveCount(0);
    const shown = await gallery.locator('.wall-gallery-thumb').count();

    // The boulder that stayed on it keeps its holds, on grey.
    await page.goto(`/walls/${wallId}/boulders/${boulder}`);
    await expect(page.getByText('The photo from then was removed.')).toBeVisible({ timeout: 60000 });
    await page.screenshot({ path: '.out/shots/earlier-then.png' });

    // And one from the settings.
    await openSettings(page, wallId);
    await expect(groups(page).nth(1)).toContainText('by Enya');
    await expect(groups(page).nth(1).getByRole('button')).toHaveCount(0);
    await groups(page).nth(0).getByRole('button', { name: 'Remove: Centre panel' }).click();
    await dialog.getByRole('button', { name: 'Remove photo' }).click();
    await expect(section(page).getByRole('status')).toContainText('The photo is removed here.');
    await expect(groups(page).nth(0)).toContainText('by Enya');
    // And the gallery of this one.
    await expect(gallery.locator('.wall-gallery-thumb')).toHaveCount(shown - 1);
    // The undo went with it, so the photo beside it has none to lose any more.
    await groups(page).nth(0).getByRole('button').click();
    await expect(dialog).toBeVisible();
    await expect(dialog).not.toContainText('can still be undone');
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    await expect(dialog).toHaveCount(0);
    await page.screenshot({ path: '.out/shots/earlier-done.png' });
});
