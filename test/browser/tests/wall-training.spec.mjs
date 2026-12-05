// Wall Training from switching a user on to their project, on desktop and phone, light and dark.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { checkLayout, switchOnTess, uploadPhoto } from '../harness/wall-training.mjs';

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
            // The detector runs in the background; the editor opens once it is done (or failed: no model in this app).
            await expect(page.locator('.training-editor .hint')).toBeVisible({ timeout: 60000 });
            await checkLayout(page, testInfo, `${size}-project`);

            const source = page.getByRole('combobox', { name: 'Source' });
            await expect(async () => {
                await source.selectOption({ label: 'I took this photo' });
                await page.getByRole('checkbox').first().check();
                await page.getByRole('button', { name: 'Save source' }).click();
                await expect(page.getByRole('status').filter({ hasText: 'Source saved.' })).toBeVisible({ timeout: 2000 });
            }).toPass();

            await page.goto('/wall-training');
            await expect(page.locator('.projects li')).toHaveCount(1);
            await checkLayout(page, testInfo, `${size}-list`);

            await page.locator('.projects a').click();
            await expect(async () => {
                await page.getByRole('button', { name: 'Delete project' }).click();
                await expect(page.getByRole('button', { name: 'Yes, delete it' })).toBeVisible({ timeout: 1000 });
            }).toPass();
            await page.getByRole('button', { name: 'Yes, delete it' }).click();
            await page.waitForURL(/\/wall-training$/);
            await expect(page.locator('.projects li')).toHaveCount(0);
        });
    });
}
