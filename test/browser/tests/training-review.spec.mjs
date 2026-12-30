// The administrator's review of training photos, on a phone and on a wide window, light and dark. Every decision is
// undone again: the seeded photos are shared by the browsers of one run.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { checkLayout } from '../harness/wall-training.mjs';

const open = async (page, world) => {
    await signIn(page, world.users.tara, '/administration/wall-training');
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    await expect(page.getByText(/^\d+ waiting$/)).toBeVisible();
};
const toast = page => page.locator('.review-panel .said');
const waiting = async page => Number((await page.getByText(/^\d+ waiting$/).textContent()).split(' ')[0]);

test.describe('phone', () => {
    test.use({ phone: 'iPhone 13' });

    test('one photo at a time: approve and undo, a reason for a no from a sheet', async ({ page, world }, testInfo) => {
        await open(page, world);
        const approve = page.getByRole('button', { name: 'Approve', exact: true });
        await expect(approve).toBeVisible();
        await expect(page.locator('.review-photo path.line').first()).toBeAttached();
        await checkLayout(page, testInfo, 'phone-one');

        // The decision stays with the photo: further down the page nothing of it lies over what is there.
        const search = page.getByRole('button', { name: 'Search' });
        await search.evaluate(e => e.scrollIntoView({ block: 'center' }));
        await expect(approve).not.toBeInViewport();
        await search.click({ trial: true, timeout: 3000 });
        await approve.scrollIntoViewIfNeeded();
        const before = await waiting(page);

        await clickUntil(approve, () => expect(toast(page)).toContainText('Photo approved.', { timeout: 2000 }));
        await expect(page.getByText(`${before - 1} waiting`)).toBeVisible();
        await checkLayout(page, testInfo, 'phone-undo');
        await toast(page).getByRole('button', { name: 'Undo' }).click();
        await expect(page.getByText(`${before} waiting`)).toBeVisible();

        await page.getByRole('button', { name: 'Do not use' }).click();
        await expect(page.getByRole('dialog', { name: 'Why not?' })).toBeVisible();
        await checkLayout(page, testInfo, 'phone-sheet');
        await page.getByRole('button', { name: 'Blurred', exact: true }).click();
        await expect(toast(page)).toContainText('Not used: blurred.');
        await toast(page).getByRole('button', { name: 'Undo' }).click();
        await expect(page.getByText(`${before} waiting`)).toBeVisible();

        await page.getByRole('button', { name: 'Grid' }).click();
        await expect(page.locator('.review-panel li .review-photo').first()).toBeVisible();
        await checkLayout(page, testInfo, 'phone-grid');
        await page.getByRole('button', { name: 'Decided' }).click();
        await expect(page.locator('.review-panel li strong', { hasText: 'Not used' })).toBeVisible();
        await checkLayout(page, testInfo, 'phone-decided');
    });

    test('the owner reads why a photo is not used', async ({ page, world }, testInfo) => {
        await signIn(page, world.users.tess, '/wall-training');
        const photo = page.locator('.projects a', { hasText: 'Turned down photo' });
        await expect(photo).toContainText('Not used');
        await expect(photo).toContainText('The photo is blurred.');
        await photo.click();
        await expect(page.getByText('The photo is blurred. A sharper one of the same wall is welcome.')).toBeVisible();
        await checkLayout(page, testInfo, 'phone-owner');
    });
});

test.describe('desktop', () => {
    test.use({ viewport: { width: 1440, height: 900 } });

    test('the grid approves ticked photos together, and the keys work one by one', async ({ page, world }, testInfo) => {
        await open(page, world);
        const tiles = page.locator('.review-panel li button[aria-pressed]');
        await expect(tiles.first()).toBeVisible();
        const before = await waiting(page);
        await clickUntil(tiles.nth(0), () => expect(tiles.nth(0)).toHaveAttribute('aria-pressed', 'true', { timeout: 2000 }));
        await tiles.nth(1).click();
        // A tile shows the small picture, with the outlines over it, and never asks for the large one.
        const picture = tiles.nth(0).locator('img');
        await expect(picture).toHaveAttribute('src', /\/thumbnail$/);
        await expect.poll(() => picture.evaluate(img => img.naturalWidth)).toBeGreaterThan(0);
        await expect(tiles.nth(0).locator('svg path.line').first()).toBeAttached();
        await expect(tiles.nth(0).locator('svg image')).toHaveCount(0);
        await checkLayout(page, testInfo, 'desktop-grid');
        await page.getByRole('button', { name: 'Approve 2 ticked' }).click();
        await expect(toast(page)).toContainText('2 photos approved.');
        await expect(page.getByText(`${before - 2} waiting`)).toBeVisible();
        await toast(page).getByRole('button', { name: 'Undo' }).click();
        await expect(page.getByText(`${before} waiting`)).toBeVisible();

        await page.getByRole('button', { name: 'One by one' }).click();
        await expect(page.getByRole('heading', { name: `Photo 1 of ${before}` })).toBeVisible();
        await checkLayout(page, testInfo, 'desktop-one');
        await page.keyboard.press('l');
        await expect(page.getByRole('heading', { name: `Photo 2 of ${before}` })).toBeVisible();
        await page.keyboard.press('a');
        await expect(toast(page)).toContainText('Photo approved.');
        await page.keyboard.press('u');
        await expect(page.getByText(`${before} waiting`)).toBeVisible();
    });
});
