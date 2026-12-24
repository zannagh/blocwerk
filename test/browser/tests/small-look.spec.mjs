// Two pages where something lay on top of something else: the way back to the walls covered its text on the page for
// deleting the account, and the pencil covered the numbers of a wall without a photo, whose name was nowhere.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const WIDTHS = [390, 1280];

for (const width of WIDTHS) {
    test(`the way back to the walls stands below its text at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 900 });
        await signIn(page, world.users.alice, '/settings/delete-account');
        const link = page.getByRole('link', { name: 'Go to my walls' });
        await expect(link).toBeVisible();
        // The page draws itself again once it is live, and a link that has just been replaced measures 0 everywhere: such a
        // reading is none, so read again.
        await expect(async () => {
            const gaps = await link.evaluate(a => {
                const above = e => e.getBoundingClientRect().top - e.previousElementSibling.getBoundingClientRect().bottom;
                return a.isConnected ? { link: above(a), walls: above(a.parentElement.querySelector('ul')) } : null;
            });
            expect(gaps).not.toBeNull();
            expect(gaps.link).toBeGreaterThanOrEqual(8);
            expect(gaps.walls, 'the walls to hand over, below the red box').toBeGreaterThanOrEqual(8);
        }).toPass({ timeout: 10000 });
    });
}

test('a wall without a photo says its name, and the pencil covers no number', async ({ page, world }) => {
    const name = `Bare wall ${Date.now()}`;
    // Tara has no wall of her own in the seed, so no other spec counts hers.
    await signIn(page, world.users.tara, '/walls/create');
    const create = page.getByRole('button', { name: 'Create Wall' });
    await expect(async () => {
        await page.getByPlaceholder('e.g. Garage Wall').fill(name);
        await page.getByPlaceholder('e.g. Garage Wall').blur();
        await expect(create).toBeEnabled({ timeout: 1000 });
    }).toPass();
    await create.click();
    await page.waitForURL(/\/walls\/[0-9a-f-]{36}/);

    for (const width of WIDTHS) {
        await page.setViewportSize({ width, height: 900 });
        await expect(page.getByRole('heading', { name })).toBeVisible();
        await expect(page.getByText('This wall has no photo yet. Tap the pencil to add one.')).toBeVisible();
        const pencil = await page.locator('.wall-edit-fab').boundingBox();
        const numbers = await page.locator('.stats-bar').boundingBox();
        const apart = pencil.y + pencil.height <= numbers.y || pencil.x + pencil.width <= numbers.x;
        expect(apart, `pencil and numbers apart at ${width}`).toBe(true);
    }
});
