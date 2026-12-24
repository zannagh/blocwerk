// The new wall editor's highlights "Missing details" and "Suggested colours" on Wes's Large wall: every fifth hold has no
// colour, some have one the detection only suggests.
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, layersButton, closeMenu, card, wrongPlaces, PHONES } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const canvas = page => page.locator('.editing .wall-dark');
const chip = (page, key) => page.locator(`.wall-chip[data-only="${key}"]`);
const walk = page => page.locator('.wall-walk');
const kinds = page => canvas(page).evaluate(c => JSON.parse(c.dataset.kinds));

const highlight = async (page, name) => {
    await layersButton(page).click();
    const radio = page.getByRole('radio', { name });
    const count = Number(await page.locator('.wall-layers label').filter({ has: radio }).locator('b').innerText());
    await radio.check();
    await closeMenu(page);
    return count;
};

test('the holds without a colour are bright, those without a grip type when their chip is pressed', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[1]);
    expect((await kinds(page)).nc).toEqual([]);
    const count = await highlight(page, 'Missing details');
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'nc');
    await expect(canvas(page)).toHaveAttribute('data-quiet', 'nt');
    const { nc, nt } = await kinds(page);
    expect(nc.length).toBe(count);
    expect(nc.length).toBeGreaterThan(100);
    await expect(walk(page)).toContainText(`${count} holds without a colour`);
    const top = async part => (await part.boundingBox()).y;
    expect(await top(page.locator('.wall-chip-stop')), 'the cross is in the row of the two chips').toBe(await top(chip(page, 'nc')));
    await chip(page, 'nt').click();
    await expect(walk(page)).toContainText(`${nt.length} holds without a grip type`);
    expect(await wrongPlaces(page)).toEqual([]);
});

test('a suggested colour is kept with one press, and the walk goes on', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[0]);
    const count = await highlight(page, 'Suggested colours');
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'sc');
    await page.getByTitle('Next hold').click();
    await expect(walk(page)).toContainText(`1 of ${count}`);
    await expect(walk(page)).toContainText(/Suggested: \w+/);
    await expect(card(page).getByRole('button', { name: 'Keep' })).toBeVisible();
    // The walk is above the grown card one frame later.
    await expect.poll(() => wrongPlaces(page)).toEqual([]);
    await card(page).getByRole('button', { name: 'Keep' }).click();
    await expect.poll(async () => (await kinds(page)).sc.length).toBe(count - 1);
    await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
    await page.getByTitle('Next hold').click();
    await expect(walk(page)).toContainText(`1 of ${count - 1}`);
});
