// The Activity card on the wall's settings page (carousel page 1) starts closed on every visit; one click opens it.
// Nothing is stored, so a reload closes it again.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test('the wall activity starts closed, opens with one click and is closed again after a reload', async ({ page, world }) => {
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);

    const settings = page.locator('.wall-carousel > .wall-page').nth(0);
    const card = settings.locator('details:has(> summary h2:text-is("Activity"))');
    const body = card.locator('.settings-card-body');
    const openFromClosed = async () => {
        await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
        await expect(card).not.toHaveAttribute('open');
        await expect(body).toBeHidden();
        await page.getByRole('button', { name: 'Page 1', exact: true }).click();
        await card.locator('summary').click();
        await expect(card).toHaveAttribute('open');
        await expect(body).toBeVisible();
    };

    await openFromClosed();
    await page.reload();
    await openFromClosed();
});
