// A wall in use whose scan left pieces out: an admin adds one of them from the wall's settings and looks at it in 3D.
// BW_PICTURES names a folder for pictures, light and dark.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

test.setTimeout(180000);

const address = wall => `/walls/${wall.id}/pieces`;
const piece = (page, number) => page.locator(`#piece-${number}`);
const choose = (page, number) => piece(page, number).getByRole('button', { name: 'This belongs to the wall' });
const settings = page => page.locator('details:has(> summary h2:text-is("Wall Settings"))');

async function openSettings(page, wall) {
    await page.goto(`/walls/${wall.id}`);
    await expect(settings(page)).toBeVisible({ timeout: 60000 });
    await settings(page).locator('> summary').click();
}

for (const px of [390, 1280]) {
    test(`from the settings to the added piece in 3D (${px})`, async ({ page, world, browserName }) => {
        // One wall per browser, and a piece can be added once: the narrow run, which comes first, only chooses and cancels.
        await page.setViewportSize({ width: px, height: 844 });
        const wall = world.walls[`leftOut-${browserName}`];
        const picture = pictures(page, px);
        await signIn(page, world.users.sina, `/walls/${wall.id}`);
        await openSettings(page, wall);
        await expect(settings(page).getByText('Is a part of the wall missing?')).toBeVisible();
        await settings(page).getByText('Is a part of the wall missing?').scrollIntoViewIfNeeded();
        const [hint, link] = await Promise.all([
            settings(page).getByText(/left (it|them) out/).boundingBox(),
            settings(page).getByRole('link', { name: /Look at the/ }).boundingBox(),
        ]);
        expect(link.y, 'the button is below the sentence, not on it').toBeGreaterThanOrEqual(hint.y + hint.height + 7);
        await picture('settings', { screen: true });
        await settings(page).getByRole('link', { name: /Look at the/ }).click();
        await expect(page).toHaveURL(address(wall));
        await expect(choose(page, 1)).toBeEnabled({ timeout: 60000 });
        await picture('pieces');

        await choose(page, 1).click();
        await expect(page.getByRole('button', { name: 'Cancel' })).toBeFocused();
        await expect(page.locator('.check-question')).toContainText('do not show on it in 3D yet');
        await picture('chosen');
        await page.getByRole('button', { name: 'Cancel' }).click();
        await expect(page.locator('.check-question')).toHaveCount(0);
        if (px === 390) {
            return;
        }

        await expect(page.locator('.piece')).toHaveCount(3);
        await choose(page, 1).click();
        await page.getByRole('button', { name: 'Add it to the wall' }).click();
        await expect(page.locator('.check-notice.is-done')).toContainText('is now part of the wall');
        await expect(page.locator('.piece')).toHaveCount(2);
        await picture('added');
        await page.setViewportSize({ width: 390, height: 844 });
        await pictures(page, 390)('added');
        await page.setViewportSize({ width: px, height: 844 });

        await page.getByRole('link', { name: 'Look at it in 3D' }).click();
        await expect(page.locator('.wall3d-stage-el canvas')).toBeVisible({ timeout: 60000 });
        await picture('in-3d', { screen: true });
        await page.setViewportSize({ width: 390, height: 844 });
        await pictures(page, 390)('in-3d', { screen: true });
    });
}

for (const px of [390, 1280]) {
    test(`no piece to add, and who may not (${px})`, async ({ page, world }) => {
        await page.setViewportSize({ width: px, height: 844 });
        const wall = world.walls['leftOut-none'];
        const picture = pictures(page, px);
        await signIn(page, world.users.sina, `/walls/${wall.id}`);
        await openSettings(page, wall);
        await expect(settings(page).getByText('Is a part of the wall missing?')).toHaveCount(0);

        await page.goto(address(wall));
        await expect(page.locator('.check-notice')).toContainText('There is no piece left to add.');
        await expect(page.getByRole('link', { name: 'Open the wall' })).toBeVisible();
        await picture('none');

        await signIn(page, world.users.bob, address(wall));
        await expect(page.locator('.check-notice')).toHaveText("Only the wall's owner and admins can add a surface to it.");
        await expect(page.locator('.model-check')).not.toContainText('Attic');
        await expect(page.locator('.model-check a')).toHaveCount(0);
        await picture('admins-only');
    });
}
