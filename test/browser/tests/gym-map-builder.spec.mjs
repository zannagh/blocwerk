// The builder of a gym's map: drawing, what is stored of it, two people, and a connection that drops.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const WIDTHS = [390, 1280];

async function open(page, world, gym, width, height = 844) {
    await page.setViewportSize({ width, height });
    await signIn(page, world.users.hugo, `/gyms/${gym}/map`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await expect(state(page)).toHaveText('Saved');
}

const state = page => page.locator('.gym-build-state');
const button = (page, name) => page.getByRole('button', { name, exact: true }).filter({ visible: true });
// Upright on a phone the last three tools are rows in the card behind the bar's sixth button.
async function tool(page, name) {
    if (page.viewportSize().width < 640 && ['outline', 'wall', 'label'].includes(name)) {
        await page.locator('.gb-tool[data-key="more"]:visible').click();
        await page.locator(`.gb-row[data-key="${name}"]:visible`).click();
        return;
    }
    await page.locator(`.gb-tool[data-key="${name}"]:visible`).click();
}

// Taps a spot of the new gym's floor (20 x 20), fitted with 12 px around it.
async function tap(page, x, y) {
    const box = await page.locator('.gym-build-stage canvas').boundingBox();
    const s = Math.min(box.width - 24, box.height - 24, 1200) / 20;
    await page.mouse.click(box.x + box.width / 2 + (x - 10) * s, box.y + box.height / 2 + (y - 10) * s);
}

async function label(page, text, x, y) {
    await tool(page, 'label');
    await tap(page, x, y);
    await page.getByRole('textbox', { name: 'What does the label say?' }).fill(text);
    await button(page, 'Save').click();
}

async function listed(page) {
    await button(page, 'More').click();
    await page.locator('.gb-row[data-key="items"]:visible').click();
    return page.locator('.gb-card:visible .gb-row b');
}

// A gym nobody has drawn yet, one for each browser, width and try.
const own = (world, width) => world.emptyGyms[`${test.info().project.name}-${width}-${test.info().retry}`];

for (const width of WIDTHS) {
    test(`an outline and a named section are drawn, undone and still there after a reload at ${width}`, async ({ page, world }) => {
        await open(page, world, own(world, width), width);
        await tool(page, 'outline');
        for (const [x, y] of [[2, 2], [18, 2], [18, 18], [2, 18], [2, 2]]) {
            await tap(page, x, y);
        }
        await tool(page, 'section');
        for (const [x, y] of [[4, 4], [12, 4], [12, 9], [4, 9]]) {
            await tap(page, x, y);
        }
        await button(page, 'Done').click();
        await page.getByRole('textbox', { name: 'Which section is this?' }).fill('Drawn slab');
        await button(page, 'Save').click();
        await label(page, 'Bar', 10, 14);
        await button(page, 'Undo').click();
        await expect(state(page)).toHaveText('Saved');
        await page.reload();
        await expect(state(page)).toHaveText('Saved');
        const names = await listed(page);
        await expect(names.filter({ hasText: 'Drawn slab' })).toHaveCount(1);
        await expect(names.filter({ hasText: 'Bar' })).toHaveCount(0);
        const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(wide, 'nothing scrolls sideways').toBeLessThanOrEqual(0);
    });
}

test('who saves second hears who was first, and picks a map', async ({ page, context, world }) => {
    const gym = world.mapGyms.one.id;
    await open(page, world, gym, 1280);
    const second = await context.newPage();
    await second.setViewportSize({ width: 390, height: 844 });
    await second.goto(`/gyms/${gym}/map`);
    await expect(state(second)).toHaveText('Saved');
    await label(second, 'Theirs', 10, 14);
    await expect(state(second)).toHaveText('Saved');

    await label(page, 'Mine', 12, 14);
    await expect(page.getByRole('heading', { name: /^Hugo changed the map at / })).toBeVisible();
    await button(page, 'Show their map').click();
    await expect(state(page)).toHaveText('Saved');
    await button(page, 'Undo').click();
    await expect(state(page)).toHaveText('Saved');

    // Now the other one is behind, and keeps theirs over mine.
    await label(second, 'Again', 8, 14);
    await button(second, 'Keep mine').click();
    await expect(state(second)).toHaveText('Saved');
    await second.reload();
    const names = await listed(second);
    await expect(names.filter({ hasText: 'Again' })).toHaveCount(1);
    await expect(names.filter({ hasText: 'Mine' })).toHaveCount(0);
});

test('a dropped connection keeps the draft, and leaving waits for the save', async ({ page, world, server }) => {
    const gym = world.mapGyms.empty.id;
    await open(page, world, gym, 390);
    await label(page, 'Kept', 10, 14);
    await server.unreachable();
    await expect(state(page)).toHaveText('Not saved, trying again');
    await server.faults([]);
    await expect(state(page)).toHaveText('Saved', { timeout: 30000 });

    await label(page, 'Last', 10, 16);
    await page.getByRole('link', { name: 'Back to the gym' }).click();
    await expect(page).toHaveURL(new RegExp(`/gyms/${gym}$`));
    await page.goto(`/gyms/${gym}/map`);
    await expect(state(page)).toHaveText('Saved');
    const names = await listed(page);
    for (const text of ['Kept', 'Last']) {
        await expect(names.filter({ hasText: text })).toHaveCount(1);
    }
});
