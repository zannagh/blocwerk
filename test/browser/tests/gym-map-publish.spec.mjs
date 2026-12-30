// Publishing a gym's map: a walk from a gym without one to what a climber sees, a section deleted with its boulders moved,
// going back and the picture to trace. BW_PICTURES names a folder that gets a picture of each card, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { turnTo } from '../harness/gym-pages.mjs';

const state = page => page.locator('.gym-build-state');
const button = (page, name) => page.getByRole('button', { name, exact: typeof name === 'string' }).filter({ visible: true });
// Upright on a phone the last three tools are rows in the card behind the bar's sixth button.
async function tool(page, name) {
    if (page.viewportSize().width < 640 && ['outline', 'wall', 'label'].includes(name)) {
        await page.locator('.gb-tool[data-key="more"]:visible').click();
        await page.locator(`.gb-row[data-key="${name}"]:visible`).click();
        return;
    }
    await page.locator(`.gb-tool[data-key="${name}"]:visible`).click();
}
const row = (page, key) => page.locator(`.gb-row[data-key="${key}"]:visible`);
const listed = (page, text) => page.locator('.gb-card:visible .gb-row', { hasText: text });
const publishButton = page => page.locator('.gb-publish');
const toast = page => page.locator('.gym-build-toast');

async function shot(page, name) {
    if (!process.env.BW_PICTURES) {
        return;
    }
    const { width } = page.viewportSize();
    for (const colorScheme of ['light', 'dark']) {
        await page.emulateMedia({ colorScheme });
        await page.waitForTimeout(500);
        const file = `${test.info().project.name}-${name}-${width}-${colorScheme}.png`;
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, file) });
    }
    await page.emulateMedia({ colorScheme: 'light' });
}

async function accept(page) {
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
}

// Taps a spot of a floor of 20 x 20, fitted with 12 px around it.
async function tap(page, x, y) {
    const box = await page.locator('.gym-build-stage canvas').boundingBox();
    const s = Math.min(box.width - 24, box.height - 24, 1200) / 20;
    await page.mouse.click(box.x + box.width / 2 + (x - 10) * s, box.y + box.height / 2 + (y - 10) * s);
}

async function draw(page, name, ...corners) {
    await tool(page, name);
    for (const [x, y] of corners) {
        await tap(page, x, y);
    }
}

async function menu(page, key) {
    await button(page, 'More').click();
    await row(page, key).click();
}

async function publish(page, name, says) {
    await expect(state(page)).toHaveText('Saved');
    await publishButton(page).click();
    if (says) {
        await expect(page.locator('.gb-diff:visible')).toContainText(says);
    }
    await shot(page, name);
    await button(page, /^Publish \d+ changes?$/).click();
    await expect(toast(page)).toHaveText('Published. Climbers see it now.');
    await expect(publishButton(page)).toHaveText('Published');
}

// A floor plan to trace, as a PNG.
const plan = page => page.evaluate(() => {
    const canvas = Object.assign(document.createElement('canvas'), { width: 600, height: 600 });
    const g = canvas.getContext('2d');
    g.fillStyle = '#efe9da';
    g.fillRect(0, 0, 600, 600);
    g.lineWidth = 8;
    g.strokeRect(60, 60, 480, 480);
    return canvas.toDataURL('image/png').split(',')[1];
});

for (const width of [390, 1280]) {
    test(`a map is drawn, published, seen, changed and gone back on at ${width}`, async ({ page, world }) => {
        test.setTimeout(180000);
        const gym = world.walkGyms[`${test.info().project.name}-${width}-${test.info().retry}`];
        await page.setViewportSize({ width, height: 844 });
        await signIn(page, world.users.hugo, `/gyms/${gym.id}`);
        await accept(page);
        await turnTo(page, 'Info');
        await page.getByRole('link', { name: 'Draw a map of this gym' }).click();
        await expect(state(page)).toHaveText('Saved');

        await draw(page, 'outline', [2, 2], [18, 2], [18, 18], [2, 18], [2, 2]);
        await draw(page, 'section', [3, 3], [9, 3], [9, 9], [3, 9]);
        await button(page, 'Done').click();
        await button(page, 'Old wall').click();
        await draw(page, 'section', [11, 3], [17, 3], [17, 9], [11, 9]);
        await button(page, 'Done').click();
        await page.getByRole('textbox', { name: 'Which section is this?' }).fill('Slab');
        await button(page, 'Save').click();
        await publish(page, 'publish');

        await signIn(page, world.users.finn, `/gyms/${gym.id}`);
        await expect(page.locator('.gym-list')).toContainText('Slab');
        await expect(page.locator('.gym-list')).toContainText('Old wall');

        await signIn(page, world.users.hugo, `/gyms/${gym.id}/map`);
        await expect(state(page)).toHaveText('Saved');
        await draw(page, 'label', [10, 14]);
        await page.getByRole('textbox', { name: 'What does the label say?' }).fill('Desk');
        await button(page, 'Save').click();
        await tool(page, 'move');
        await menu(page, 'items');
        await listed(page, 'Old wall').click();
        await button(page, 'Delete').click();
        await shot(page, 'delete');
        await row(page, 'move').click();
        await shot(page, 'delete-move');
        await listed(page, 'Slab').click();
        await publish(page, 'publish-removal', '2 boulders go to “Slab”');

        await menu(page, 'history');
        await expect(page.locator('.gb-ver:visible')).toHaveCount(2);
        const gone = 'Old wall was removed since and does not come back.';
        await expect(page.locator('.gb-ver:visible').nth(1)).toContainText(gone);
        await expect(page.locator('.gb-ver:visible').nth(0).locator('.gb-gone')).toBeEmpty();
        await shot(page, 'history');
        await button(page, 'Go back to version 1').click();
        await expect(toast(page)).toHaveText(`Back to version 1. ${gone}`);
        await expect(publishButton(page)).toHaveText(/^Publish \d+$/);
        await expect(state(page)).toHaveText('Saved');
        await publishButton(page).click();
        await button(page, 'Discard all').click();
        await shot(page, 'discard');
        await button(page, 'Discard').click();
        await expect(publishButton(page)).toHaveText('Published');

        await menu(page, 'trace');
        await shot(page, 'trace');
        const buffer = Buffer.from(await plan(page), 'base64');
        await page.locator('.gb-file input:visible').setInputFiles({ name: 'plan.png', mimeType: 'image/png', buffer });
        await expect(toast(page)).toHaveText('The picture lies under the drawing');
        await shot(page, 'traced');
        await menu(page, 'trace');
        await expect(page.locator('.gb-strength:visible')).toBeVisible();
        await shot(page, 'strength');
        await button(page, 'Take the picture away').click();
        await expect(page.locator('.gb-file:visible')).toBeVisible();
    });
}

test('pictures of the builder on a phone on its side', async ({ page, world }) => {
    test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
    await page.setViewportSize({ width: 844, height: 390 });
    await signIn(page, world.users.hugo, `/gyms/${world.mapGyms.floors.id}/map`);
    await accept(page);
    await expect(state(page)).toHaveText('Saved');
    await shot(page, 'side-opened');
    await draw(page, 'section', [8, 8], [12, 8], [12, 12]);
    await shot(page, 'side-drawing');
});
