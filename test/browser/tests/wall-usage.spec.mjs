// The new wall editor's highlight "Usage" on Wes's Large wall, where every third hold is used by 0 to 8 boulders: colours in
// five steps, chips that narrow it, the walk, and the boulders of the picked hold. The tool in the hand stays.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, tool, layersButton, closeMenu, pickHold, card, cardButton, photo, wrongPlaces, PHONES } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const canvas = page => page.locator('.editing .wall-dark');
const chip = (page, key) => page.locator(`.wall-chip[data-only="${key}"]`);
const walk = page => page.locator('.wall-walk');
const read = (page, name) => canvas(page).evaluate((c, n) => JSON.parse(c.getAttribute(n) || '{}'), name);
const STEPS = { u1: [1, 1], u2: [2, 3], u4: [4, 5], u6: [6, 99] };

const usageOnPhone = async page => {
    await layersButton(page).click();
    await page.getByRole('radio', { name: 'Usage' }).check();
    await closeMenu(page);
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'u1 u2 u4 u6');
};

const openWide = async (page, world) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
};

test('on a phone the holds have the colour of their step, and the chips narrow them', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[1]);
    expect((await read(page, 'data-kinds')).u0, 'nothing is sent before it is chosen').toEqual([]);
    await usageOnPhone(page);
    await expect(canvas(page)).toHaveAttribute('data-quiet', 'u0');
    await expect(page.locator('.wall-chips-legend')).toBeVisible();
    await expect(page.locator('.wall-chip[data-dim]:visible'), 'unused holds have their outline').toHaveCount(0);
    const kinds = await read(page, 'data-kinds'), numbers = await read(page, 'data-numbers');
    for (const [key, [from, to]] of Object.entries(STEPS)) {
        expect(numbers[key].length).toBe(kinds[key].length);
        expect(numbers[key].length).toBeGreaterThan(10);
        expect(numbers[key].every(n => n >= from && n <= to), `${key}: ${numbers[key]}`).toBe(true);
        await expect(chip(page, key).locator('b')).toHaveText(String(kinds[key].length));
    }

    await expect(chip(page, 'moved')).toBeHidden();
    const used = Object.keys(STEPS).reduce((n, key) => n + kinds[key].length, 0);
    await expect(walk(page)).toContainText(`${used} holds in use`);
    expect(await wrongPlaces(page)).toEqual([]);

    await chip(page, 'u0').click();
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'u0');
    await expect(canvas(page)).not.toHaveAttribute('data-quiet');
    await expect(walk(page)).toContainText(`${kinds.u0.length} holds never used`);
    // Of the other chips nothing is drawn now: they are fainter, and say so.
    await expect(page.locator('.wall-chip[data-dim]:visible')).toHaveCount(4);
    await expect(chip(page, 'u1')).toHaveAccessibleName(/^1 \d+ not shown now$/);
    await expect(chip(page, 'u0')).toHaveAccessibleName(/^Never \d+$/);
    await chip(page, 'u6').click();
    await page.getByTitle('Next hold').click();
    await expect(walk(page)).toContainText(/Used by [6-8] boulders/);

    await page.getByRole('button', { name: 'Stop highlighting' }).click();
    await expect(canvas(page)).not.toHaveAttribute('data-highlight');
    await expect.poll(async () => (await read(page, 'data-kinds')).u0).toEqual([]);
});

test('the tool stays in the hand, and the card names the boulders', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[1]);
    await tool(page, 'Shape').click();
    await usageOnPhone(page);
    await expect(tool(page, 'Shape')).toHaveAttribute('aria-pressed', 'true');
    await tool(page, 'Select').click();
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'u1 u2 u4 u6');

    const hold = (await read(page, 'data-kinds')).u2[0], count = (await read(page, 'data-numbers')).u2[0];
    await pickHold(page, hold);
    await expect(card(page)).toContainText(`Used by ${count} boulders`);
    await expect(page.locator('.wall-chips-legend')).toBeHidden();
    await expect(card(page).locator('.usage-chip').first()).toBeHidden();
    await cardButton(page, 'More').click();
    await expect(card(page).locator('.usage-chip')).toHaveCount(count);
    await expect(card(page).locator('.usage-chip').first()).toBeVisible();
});

test('on a wide screen U turns it on and off, and the card of the hold names the boulders without moving the photo', async ({ page, world }) => {
    await openWide(page, world);
    await page.keyboard.press('m');
    await page.keyboard.press('u');
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'u1 u2 u4 u6');
    const hold = (await read(page, 'data-kinds')).u2[0], count = (await read(page, 'data-numbers')).u2[0];
    const place = await photo(page);
    await page.locator(`.editing svg.hold-overlay > [data-hold="${hold}"]:not([pointer-events="none"])`).first().dispatchEvent('click');
    await expect(card(page).locator('.usage-chip')).toHaveCount(count);
    expect(await photo(page)).toEqual(place);
    await page.keyboard.press('u');
    await expect(canvas(page)).not.toHaveAttribute('data-highlight');
    await expect(card(page).locator('.usage-chip'), 'the card says it at any time').toHaveCount(count);
});

test('from one highlight to the other, one at a time', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[0]);
    await usageOnPhone(page);
    await layersButton(page).click();
    await expect(page.getByRole('radio', { name: 'Usage' })).toBeChecked();
    await page.getByRole('radio', { name: 'Changes' }).check();
    await closeMenu(page);
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'new moved changed lost');
    await expect(chip(page, 'u1')).toBeHidden();
    expect(await wrongPlaces(page)).toEqual([]);
});
