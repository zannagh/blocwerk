// Wall settings → "Linked holds": a wall admin picks the panel that wins for linked holds and it is still chosen after
// a reload; a member of the wall is not offered the card. BW_SHOTS=<dir> also writes a screenshot of the open card.
import { test, expect, signIn } from '../harness/fixtures.mjs';

async function openSettings(page, wall) {
    await page.goto(`/walls/${wall.id}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    const consent = page.locator('.bw-consent');
    if (await consent.isVisible()) {
        await consent.getByRole('button', { name: 'OK' }).click();
    }
    await page.getByRole('button', { name: 'Page 1', exact: true }).click();
    return page.locator('.wall-carousel > .wall-page').nth(0);
}

const cardIn = (page, settings) =>
    settings.locator('details.settings-card', { has: page.locator('summary h2', { hasText: 'Linked holds' }) });

async function openCard(page, wall) {
    const card = cardIn(page, await openSettings(page, wall));
    await card.locator('summary').click();
    return { card, select: card.getByLabel('Panel that wins for linked holds') };
}

for (const width of [375, 1440]) {
    test(`an admin's choice of winning panel is kept (${width}px)`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: width < 800 ? 812 : 900 });
        await signIn(page, world.users.alice);
        const { card, select } = await openCard(page, world.walls.alpha);
        await expect(select).toHaveValue('');

        await select.selectOption({ index: 2 });
        await expect(card.getByRole('status')).toHaveText('Saved.');
        const chosen = await select.inputValue();
        expect(chosen).not.toBe('');
        if (process.env.BW_SHOTS) {
            await card.scrollIntoViewIfNeeded();
            await page.screenshot({ path: `${process.env.BW_SHOTS}/linked-holds-${width}.png` });
        }

        const again = await openCard(page, world.walls.alpha);
        await expect(again.select).toHaveValue(chosen);
        await again.select.selectOption('');
        await expect(again.card.getByRole('status')).toHaveText('Saved.');
    });
}

test('a member who is not an admin is not offered the card', async ({ page, world }) => {
    await signIn(page, world.users.carol);
    const settings = await openSettings(page, world.walls.alpha);
    await expect(settings.locator('details:has(> summary h2:text-is("Activity"))')).toHaveCount(1);
    await expect(cardIn(page, settings)).toHaveCount(0);
});
