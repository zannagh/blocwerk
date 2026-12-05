// Wall Training from switching a user on to their project, on desktop and phone, light and dark.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { addHoldAndSave, checkLayout, switchOnTess, uploadPhoto } from '../harness/wall-training.mjs';

for (const [size, phone, seed] of [['desktop', null, 1], ['phone', 'iPhone 13', 2]]) {
    test.describe(size, () => {
        test.use({ phone });

        test(`${size}: switch on, upload a photo, state its source, delete it`, async ({ page, world }, testInfo) => {
            await switchOnTess(page, world);
            await checkLayout(page, testInfo, `${size}-admin`);

            await signIn(page, world.users.tess, '/tools');
            await page.getByRole('link', { name: 'Label photos to train the hold detector' }).click();
            await expect(page.getByRole('heading', { name: 'Wall Training' })).toBeVisible();
            await uploadPhoto(page, seed);
            // This app has no detector model: detection runs in the background and fails, and the owner can label by hand.
            await expect(page.getByRole('button', { name: 'Detect again' })).toBeVisible({ timeout: 60000 });
            await expect(page.locator('.training-editor .hint')).toContainText('0 holds');
            await checkLayout(page, testInfo, `${size}-project`);

            const source = page.getByRole('combobox', { name: 'Source' });
            await expect(async () => {
                await source.selectOption({ label: 'I took this photo' });
                await page.getByRole('checkbox').first().check();
                await page.getByRole('button', { name: 'Save source' }).click();
                await expect(page.getByRole('status').filter({ hasText: 'Source saved.' })).toBeVisible({ timeout: 2000 });
            }).toPass();

            await page.goto('/wall-training');
            await expect(page.locator('.projects li')).toHaveCount(2);
            await checkLayout(page, testInfo, `${size}-list`);

            await page.locator('.projects a', { hasText: 'Photo of' }).click();
            await expect(async () => {
                await page.getByRole('button', { name: 'Delete project' }).click();
                await expect(page.getByRole('button', { name: 'Yes, delete it' })).toBeVisible({ timeout: 1000 });
            }).toPass();
            await page.getByRole('button', { name: 'Yes, delete it' }).click();
            await page.waitForURL(/\/wall-training$/);
            await expect(page.locator('.projects li')).toHaveCount(1);
        });
    });
}

test('a save from a page left behind is refused and its change stays unsaved', async ({ page, world }) => {
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: 'Seeded photo' }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);
    const behind = await page.context().newPage();
    await behind.goto(page.url());
    for (const p of [page, behind]) {
        await expect(p.locator('.training-editor .hint')).toContainText('2 holds');
    }

    await addHoldAndSave(page, 0.2);
    await expect(page.getByRole('button', { name: /Save Changes/ })).toHaveCount(0);

    await addHoldAndSave(behind, 0.8);
    await expect(behind.getByRole('status').filter({ hasText: 'saved meanwhile from another page' })).toBeVisible();
    await expect(behind.getByRole('button', { name: /Save Changes \(1\)/ })).toBeVisible();

    await behind.getByRole('button', { name: 'Load the newest labels' }).click();
    await expect(behind.locator('.training-editor .hint')).toContainText('3 holds');
});
