// A scan made a wall's first 3D model: an admin checks it on the web, answers for each piece the scan is not sure of, and
// confirms or drops it. BW_PICTURES names a folder for pictures, light and dark.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

test.setTimeout(180000);

const wallOf = (world, name) => world.walls[`modelCheck-${name}`];
const address = wall => `/walls/${wall.id}/scans/${wall.scan}/model`;
const piece = (page, number) => page.locator(`#piece-${number}`);
const looksRight = page => page.getByRole('button', { name: 'Looks right' });
const angle = page => page.locator('.angle-set output');
const width = async (page, px) => page.setViewportSize({ width: px, height: px < 900 ? 844 : 800 });

// The controls can be used once the answers from before a reload are back.
const ready = page => expect(looksRight(page)).toBeEnabled({ timeout: 60000 });

for (const px of [390, 1280]) {
    test(`the answers and the angle are still there after a reload, and only in this tab (${px})`, async ({ page, context, world }) => {
        await width(page, px);
        const url = address(wallOf(world, 'content'));
        await signIn(page, world.users.sina, url);
        await ready(page);
        await piece(page, 1).getByLabel('Leave it out').check();
        await piece(page, 2).getByLabel('Part of the wall').check();
        await page.getByRole('button', { name: 'One degree more' }).click();
        await expect(angle(page)).toHaveText('36°');
        await expect.poll(() => page.evaluate(() => history.state?.bwModelCheck ?? '')).toContain('"angle":36');

        await page.reload();
        await ready(page);
        await expect(angle(page)).toHaveText('36°');
        await expect(piece(page, 1).getByLabel('Leave it out')).toBeChecked();
        await expect(piece(page, 2).getByLabel('Part of the wall')).toBeChecked();
        await expect(piece(page, 3).getByRole('radio', { checked: true })).toHaveCount(0);
        await expect(page.locator('.check-finish')).toContainText('1 piece still needs your answer.');

        const other = await context.newPage();
        await other.goto(page.url());
        await ready(other);
        await expect(angle(other)).toHaveText('35°');
        await expect(other.getByRole('radio', { checked: true })).toHaveCount(0);
    });
}

test('from the wall to the confirmed model and back, on a phone', async ({ page, world, browserName }) => {
    await width(page, 390);
    const wall = wallOf(world, `confirm-${browserName}`);
    const picture = pictures(page, 390);
    await signIn(page, world.users.sina, `/walls/${wall.id}`);
    await page.getByRole('link', { name: 'Check the 3D model' }).click();
    await expect(page).toHaveURL(address(wall));
    await ready(page);
    await picture('check', { screen: true });

    // An unanswered piece stops it, and is brought into view below the picture, which stays.
    await piece(page, 1).getByLabel('Part of the wall').check();
    await looksRight(page).click();
    await expect(piece(page, 2)).toContainText('Choose one of the two.');
    await expect(piece(page, 1)).not.toContainText('Choose one of the two.');
    await expect(piece(page, 2).getByRole('radio').first()).toBeFocused();
    await besideThePicture(page, 2);
    await picture('missing', { screen: true });

    // A number in the picture leads to its question.
    await page.locator('.piece-mark').nth(2).click();
    await expect(piece(page, 3).getByRole('radio').first()).toBeFocused();
    await besideThePicture(page, 3);
    await piece(page, 3).getByLabel('Leave it out').check();
    await piece(page, 2).getByLabel('Leave it out').check();
    await page.getByRole('button', { name: 'One degree less' }).click();
    await expect(angle(page)).toHaveText('34°');
    await expect(page.locator('.check-missing:visible')).toHaveCount(0);
    await picture('answered', { screen: true });

    await looksRight(page).click();
    await expect(page).toHaveURL(new RegExp(`/walls/${wall.id}$`));
    await expect(page.getByRole('link', { name: 'Check the 3D model' })).toHaveCount(0);

    // Back does not lead to it again, and its address says what became of it (the seeded scan has no photos to import).
    await page.goto(address(wall));
    await expect(page.locator('.check-notice')).toContainText(/already confirmed|import of this 3D model failed/);
    await expect(looksRight(page)).toHaveCount(0);
    await picture('confirmed');
    await page.getByRole('link', { name: 'Open the wall' }).click();
    await expect(page).toHaveURL(new RegExp(`/walls/${wall.id}$`));
});

test('dropping asks first, and a second tab is told that the model is gone', async ({ page, context, world, browserName }) => {
    await width(page, 1280);
    const wall = wallOf(world, `drop-${browserName}`);
    const picture = pictures(page, 1280);
    await signIn(page, world.users.sina, `/walls/${wall.id}`);
    await page.getByRole('link', { name: 'Check the 3D model' }).click();
    await ready(page);
    await picture('check', { screen: true });
    const second = await context.newPage();
    await width(second, 1280);
    await second.goto(address(wall));
    await ready(second);
    for (const number of [1, 2, 3]) {
        await piece(second, number).getByLabel('Part of the wall').check();
    }

    await page.getByRole('button', { name: 'Drop this model' }).click();
    await expect(page.getByRole('button', { name: 'Cancel' })).toBeFocused();
    await picture('drop-asks');
    await page.getByRole('button', { name: 'Cancel' }).click();
    await expect(page.getByRole('button', { name: 'Drop this model' })).toBeFocused();
    await page.getByRole('button', { name: 'Drop this model' }).click();
    await page.getByRole('button', { name: 'Drop it' }).click();
    await expect(page).toHaveURL(new RegExp(`/walls/${wall.id}$`));
    await expect(page.locator('.photo-status')).toContainText("The scan's 3D model was dropped. Retry brings it back, or scan the wall again.");

    await looksRight(second).click();
    await expect(second.locator('.check-notice')).toHaveText('This 3D model was dropped.');
    await expect(looksRight(second)).toHaveCount(0);
    await pictures(second, 1280)('dropped-meanwhile');
});

for (const px of [390, 1280]) {
    test(`what else the page says (${px})`, async ({ page, world }) => {
        await width(page, px);
        const picture = pictures(page, px);
        await signIn(page, world.users.sina, address(wallOf(world, 'sure')));
        await ready(page);
        await expect(page.locator('.check-intro')).toContainText('is sure about all of them');
        await expect(page.locator('.piece')).toHaveCount(0);
        await picture('sure');

        await page.goto(address(wallOf(world, 'angle')));
        await ready(page);
        await expect(page.locator('.check-intro')).toContainText('may not show all of the wall');
        await expect(angle(page)).toHaveText('?');
        await looksRight(page).click();
        await expect(page.locator('#check-angle')).toContainText('Set the angle or keep it.');
        await expect(page.getByRole('slider')).toBeFocused();
        await expect(page.locator('#check-angle')).toBeInViewport({ ratio: 1 });
        await picture('angle', { screen: true });
        await page.getByRole('button', { name: 'Keep 40°' }).click();
        await expect(angle(page)).toHaveText('40°');

        await page.goto(address(wallOf(world, 'content')));
        await ready(page);
        await expect(page.locator('.check-finish')).toContainText('You check it before it changes anything.');
        await picture('content');

        await page.goto(address(wallOf(world, 'other')));
        await expect(page.locator('.check-notice')).toContainText('This wall has another 3D model by now');
        await expect(page.getByRole('button', { name: 'Drop this model' })).toBeEnabled({ timeout: 60000 });
        await expect(looksRight(page)).toHaveCount(0);
        await picture('other');

        await page.goto(address(wallOf(world, 'update')));
        await ready(page);
        for (const number of [1, 2, 3]) {
            await piece(page, number).getByLabel('Leave it out').check();
        }

        await looksRight(page).click();
        await expect(page.locator('.check-notice')).toHaveText('Another update of this wall is open. Finish or discard it first. Open the update');
        await expect(page.locator('.check-notice')).toBeInViewport();
        await expect(page.getByRole('link', { name: 'Open the update' })).toBeVisible();
        await expect(piece(page, 2).getByLabel('Leave it out')).toBeChecked();
        await picture('update', { screen: true });

        // A member of nothing here reads one sentence, without the wall's name.
        await signIn(page, world.users.bob, address(wallOf(world, 'sure')));
        await expect(page.locator('.check-notice')).toHaveText("Only the wall's owner and admins can check its 3D model.");
        await expect(page.locator('.model-check')).not.toContainText('Cellar');
        await picture('closed');
    });
}

/** The question is on the screen and the sticky picture does not cover it. */
async function besideThePicture(page, number) {
    await expect(async () => {
        const [stage, question] = await Promise.all([page.locator('.check-picture').boundingBox(), piece(page, number).boundingBox()]);
        expect(question.y).toBeGreaterThanOrEqual(stage.y + stage.height);
        expect(question.y + question.height).toBeLessThanOrEqual(844);
        expect(stage.y).toBeGreaterThanOrEqual(0);
    }).toPass({ timeout: 10000 });
}
