// The new wall editor's highlights "Missing details" and "Suggested colours" on Wes's Large wall: every fifth hold has no
// colour, some have one the detection only suggests.
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, layersButton, closeMenu, card, pickFrom, photo, tool, wrongPlaces, PHONES } from '../harness/wall-phone.mjs';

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

test('a suggested colour is kept with one press, which goes on to the next; the arrow leads back', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[0]);
    const count = await highlight(page, 'Suggested colours');
    expect(count).toBeGreaterThan(3);
    await expect(canvas(page)).toHaveAttribute('data-highlight', 'sc');
    const keep = card(page).getByRole('button', { name: 'Keep' });
    const colour = card(page).getByLabel('Colour of this hold');
    const picked = () => page.locator('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]').first().getAttribute('data-hold');
    await page.getByTitle('Next hold').click();
    await expect(walk(page)).toContainText(`1 of ${count}`);
    await expect(walk(page)).toContainText(/Suggested: \w+/);
    await expect(keep).toBeVisible();
    const first = await picked();
    // The walk is above the grown card one frame later.
    await expect.poll(() => wrongPlaces(page)).toEqual([]);

    const place = await keep.boundingBox();
    await keep.click();
    await expect(walk(page)).toContainText(`1 of ${count - 1}`);
    await expect.poll(picked).not.toBe(first);
    await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
    expect(await keep.boundingBox(), 'the next press is at the same place').toEqual(place);
    const second = await picked();

    // Another colour answers it as well.
    const other = await colour.evaluate(s => [...s.options].map(o => o.value).find(v => v !== 'none' && v !== s.value));
    await colour.selectOption(other);
    await expect(walk(page)).toContainText(`1 of ${count - 2}`);
    await expect.poll(picked).not.toBe(second);
    const third = await picked();

    await page.getByTitle('Previous hold').click();
    await expect.poll(picked).toBe(second);
    await expect(walk(page)).toContainText('Answered');
    await expect(colour).toHaveValue(other);
    await expect(keep).toHaveCount(0);
    await page.getByTitle('Previous hold').click();
    await expect.poll(picked).toBe(first);
    await page.getByTitle('Next hold').click();
    await expect.poll(picked).toBe(third);
    expect((await kinds(page)).sc.length).toBe(count - 2);

    // Given back, both are before this one again.
    await page.getByRole('button', { name: 'More', exact: true }).first().click();
    await page.getByRole('button', { name: 'Discard unsaved changes' }).click();
    await expect(walk(page)).toContainText(`3 of ${count}`);
});

test('with the Paint tool a painted hold is answered too, and the tool and the photo stay', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[1]);
    const count = await highlight(page, 'Suggested colours');
    await pickFrom(page, 'Colour', 'Paint colour');
    await page.waitForTimeout(500);
    const before = await photo(page);
    for (const id of (await kinds(page)).sc.slice(0, 2)) {
        await page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]:not([pointer-events="none"])`).first().dispatchEvent('click');
        await expect.poll(async () => (await kinds(page)).sc).not.toContain(id);
    }

    await page.waitForTimeout(500);
    expect((await kinds(page)).sc.length).toBe(count - 2);
    await expect(tool(page, 'Colour')).toHaveAttribute('aria-pressed', 'true');
    expect(await photo(page)).toEqual(before);

    // Picking Select later is no answer: the photo stays then as well.
    await tool(page, 'Select').click();
    await page.waitForTimeout(500);
    expect(await photo(page)).toEqual(before);
});

test('taps on the same spot are Keep, Keep, Keep and never the button below', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[0]);
    const count = await highlight(page, 'Suggested colours');
    await page.getByTitle('Next hold').click();
    const box = await card(page).getByRole('button', { name: 'Keep' }).boundingBox();
    const tap = () => page.mouse.click(box.x + (box.width / 2), box.y + (box.height / 2));
    for (const kept of [1, 2, 3]) {
        await tap();
        // As fast as the next hold is on the card.
        await expect(walk(page)).toContainText(`1 of ${count - kept}`);
        await expect(page.locator('.wall-top-save')).toHaveText(`Save ${kept}`);
        await page.waitForFunction(() => {
            const id = document.querySelector('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]')?.dataset.hold;
            return id && JSON.parse(document.querySelector('.editing .wall-dark').dataset.kinds).sc.includes(id);
        });
    }

    // Without waiting: the second one is the same hold's, or the next one's.
    await tap();
    await tap();
    await expect.poll(async () => (await kinds(page)).sc.length).toBeLessThan(count - 3);
    await page.waitForTimeout(500);
    expect((await kinds(page)).sc.length).toBeGreaterThanOrEqual(count - 5);
    await expect(card(page).getByRole('button', { name: 'More' }), 'the fields stay closed').toHaveAttribute('aria-expanded', 'false');
});

test('with large letters the round buttons are above the walk', async ({ page, world }) => {
    await page.addInitScript(() => document.addEventListener('DOMContentLoaded', () => { document.documentElement.style.fontSize = '150%'; }));
    await openPhoneEditor(page, world, PHONES[1]);
    await highlight(page, 'Suggested colours');
    await expect.poll(() => wrongPlaces(page)).toEqual([]);
    await page.getByTitle('Next hold').click();
    await expect(card(page).getByRole('button', { name: 'Keep' })).toBeVisible();
    await expect.poll(() => wrongPlaces(page)).toEqual([]);
    const [floats, walked] = [await page.locator('.wall-floats').boundingBox(), await walk(page).boundingBox()];
    expect(floats.y + floats.height).toBeLessThan(walked.y);
});
