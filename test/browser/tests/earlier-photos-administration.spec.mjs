// An administrator of the installation, no member of the wall, finds it, sees its earlier photos and removes one. The wall
// itself and its photo addresses stay closed to them. Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const sizes = [{ width: 390, height: 844 }, { width: 1280, height: 800 }];

test('an administrator removes an earlier photo of a wall that is not theirs', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'the removal changes the one seeded wall');
    test.setTimeout(300000);
    const { id: wallId, panels } = world.walls.foreign;
    await signIn(page, world.users.tara, '/administration/earlier-photos');
    const dialog = page.getByRole('dialog', { name: 'Remove this photo?' });
    const photos = page.getByRole('region', { name: 'Earlier photos of Far away' });
    const shot = name => page.screenshot({ path: `.out/shots/administration-${name}.png` });
    const loaded = img => expect.poll(() => img.evaluate(i => i.naturalWidth)).toBeGreaterThan(0);

    for (const size of sizes) {
        for (const scheme of ['light', 'dark']) {
            await page.setViewportSize(size);
            await page.emulateMedia({ colorScheme: scheme });
            await page.goto('/administration/earlier-photos');
            await expect(async () => {
                await page.getByLabel('Address or name of the wall').fill('far away');
                await page.getByRole('button', { name: 'Find the wall' }).click();
                await expect(page.getByRole('button', { name: 'Show the earlier photos of Far away' })).toBeVisible({ timeout: 3000 });
            }).toPass({ timeout: 60000 });
            await shot(`${size.width}-${scheme}-found`);
            await page.getByRole('button', { name: 'Show the earlier photos of Far away' }).click();
            await expect(photos.getByRole('button')).toHaveCount(3);
            await photos.scrollIntoViewIfNeeded();
            await loaded(photos.locator('img').first());
            expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
            await shot(`${size.width}-${scheme}-list`);
        }
    }

    const src = await photos.locator('img').first().getAttribute('src');
    expect((await page.request.get(src)).headers()['cache-control']).toContain('no-store');
    // Not a member: neither the wall's own address of the photo nor its page.
    expect((await page.request.get(`/api/walls/${wallId}/a/${panels[0]}`)).status()).toBe(404);

    await photos.getByRole('button', { name: 'Remove: Centre panel' }).first().click();
    await expect(dialog).toContainText('can still be undone until');
    await loaded(dialog.locator('img'));
    await shot('ask');
    await dialog.getByRole('button', { name: 'Remove photo' }).click();
    await expect(photos.getByRole('status')).toContainText('The photo is removed here.');
    await expect(photos.getByRole('button')).toHaveCount(2);
    await expect(photos).not.toContainText(' by ');
    await shot('done');
    expect((await page.request.get(src)).status()).toBe(404);
});
