// Undo and redo in the new wall editor, on Wes's Large wall: the buttons on a phone and in the wide toolbar, the line that
// says what was undone, and the photo that goes to a hold out of sight. What each edit is as a step: EditorHistoryWalkTests.cs.
// BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, card, closeMenu, layersButton, tool, pickFrom, pickHold, changeType, photo, wrongPlaces } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const undo = page => page.getByRole('button', { name: /^Undo/ }).and(page.locator(':visible'));
const redo = page => page.getByRole('button', { name: /^Redo/ }).and(page.locator(':visible'));
const said = page => page.locator('.wall-said');
const outline = (page, id) => page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]:not([pointer-events="none"])`).first();

const picture = async (page, name) => {
    for (const colorScheme of process.env.BW_PICTURES ? ['dark', 'light'] : []) {
        await page.emulateMedia({ colorScheme });
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-${colorScheme}-${test.info().project.name}.png`) });
    }
};

/** Whether the middle of the hold lies in the photo's box. */
const inSight = (page, id) => outline(page, id).evaluate(e => {
    const r = e.getBoundingClientRect(), b = e.closest('.photo-viewport').getBoundingClientRect();
    const x = r.x + (r.width / 2), y = r.y + (r.height / 2);
    return x > b.left && x < b.right && y > b.top && y < b.bottom;
});

/** Zooms in on the corner of the photo that is farthest from the hold. */
const lookAway = (page, id) => outline(page, id).evaluate(e => {
    const view = e.closest('.photo-viewport'), r = e.getBoundingClientRect(), p = view.querySelector('img.wall-photo').getBoundingClientRect();
    window.bwViewport.centerOn(view, r.x < p.x + (p.width / 2) ? 1 : 0, r.y < p.y + (p.height / 2) ? 1 : 0, 6);
});

for (const width of [375, 390]) {
    test(`on a phone ${width} wide: back, again and back, and leaving asks nothing`, async ({ page, world }) => {
        await openPhoneEditor(page, world, { width, height: 667 });
        const save = page.locator('.wall-top-save');
        await expect(undo(page)).toBeDisabled();
        await expect(redo(page)).toBeDisabled();
        await picture(page, `phone-${width}-1-nothing-to-undo`);
        await pickHold(page, 300);
        await changeType(page);
        await expect(save).toHaveText('Save 1');
        // Without the card, whose scrolled fields are not the subject here.
        await card(page).getByRole('button', { name: 'Let go of this hold' }).click();
        await expect(card(page)).toHaveCount(0);
        await page.waitForTimeout(500);
        await expect.poll(() => wrongPlaces(page), { timeout: 3000 }).toEqual([]);
        await picture(page, `phone-${width}-2-can-undo`);

        const before = await photo(page);
        await undo(page).click();
        await expect(save).toHaveText('Saved');
        await expect(said(page)).toHaveText(/^\s*Undone: changing the type/);
        await picture(page, `phone-${width}-3-undone-can-redo`);
        expect(await photo(page), 'the hold is in sight, so the photo stays').toEqual(before);
        await expect(undo(page)).toBeDisabled();

        await redo(page).click();
        await expect(save).toHaveText('Save 1');
        await expect(said(page)).toHaveText(/^\s*Redone: changing the type/);
        await expect(redo(page)).toBeDisabled();
        await undo(page).click();
        await expect(save).toHaveText('Saved');

        await page.getByRole('button', { name: 'Leave the editor' }).click();
        await expect(page.locator('.wall-top')).toHaveCount(0);
    });
}

// The fullest the top row can be: the way to the other photo, undo and redo, and two digits at Save.
test('on a phone 375 wide, on a wall with two photos: the arrows to the other photo are there, and everything fits', async ({ page, world }) => {
    await page.setViewportSize({ width: 375, height: 667 });
    await signIn(page, world.users.pia, `/walls/${world.walls.wide.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.wall-top')).toBeVisible({ timeout: 1500 }));
    const row = page.locator('.wall-top-photo'), save = page.locator('.wall-top-save');
    const arrow = name => row.getByRole('button', { name });
    const first = await row.textContent();
    await arrow(first.includes('1 of') ? 'Photo after' : 'Photo before').click();
    await expect(row).not.toHaveText(first);
    await expect(row).toHaveText(/^\s*[12] of 2\s*$/);

    await tool(page, 'Add').click();
    await expect(tool(page, 'Add')).toHaveAttribute('aria-pressed', 'true');
    // The photo is wider than the screen, so the places are in its box; free of holds, and left of the round buttons.
    const box = await page.locator('.editing .photo-viewport').boundingBox();
    for (let i = 0; i < 12; i++) {
        await page.mouse.click(box.x + (box.width * (0.08 + (0.14 * (i % 6)))), box.y + (box.height * (i < 6 ? 0.06 : 0.18)));
        await expect(save).toHaveText(`Save ${i + 1}`);
    }

    await undo(page).click();
    await expect(save).toHaveText('Save 11');
    await expect(redo(page)).toBeEnabled();
    for (const name of ['Photo before', 'Photo after']) {
        const sign = await arrow(name).locator('svg path').boundingBox();
        expect(Math.min(sign.width, sign.height), `the arrow of ${name}`).toBeGreaterThan(4);
    }

    expect(await wrongPlaces(page)).toEqual([]);
    await picture(page, 'phone-375-4-two-photos');
});

async function openLarge(page, world, width) {
    if (width < 700) {
        return openPhoneEditor(page, world, { width, height: 844 });
    }

    await page.setViewportSize({ width, height: 900 });
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
}

test('in the wide toolbar: the photo goes to a hold that is out of sight', async ({ page, world }) => {
    await openLarge(page, world, 1280);
    await expect(undo(page)).toBeDisabled();
    await expect(redo(page)).toBeDisabled();
    await picture(page, 'wide-1-nothing-to-undo');
    await page.getByTitle('Delete hold (D)').click();
    await expect(page.getByTitle('Delete hold (D)')).toHaveClass(/is-active/);
    const id = await page.locator('.editing svg.hold-overlay > [data-hold]').nth(5).getAttribute('data-hold');
    await lookAway(page, id);
    await outline(page, id).dispatchEvent('click');
    await page.getByRole('button', { name: 'Delete on save' }).click({ timeout: 2000 }).catch(() => {});        // asked where boulders use it
    await expect(outline(page, id)).toHaveCount(0);
    await expect(undo(page)).toBeEnabled();
    await picture(page, 'wide-2-can-undo');

    await undo(page).click();
    await expect(outline(page, id)).toBeAttached();
    await expect.poll(() => inSight(page, id)).toBe(true);
    await expect(said(page)).toHaveText(/^\s*Undone: deleting/);
    await picture(page, 'wide-3-undone-can-redo');
    await expect(page.locator('.batch-save')).toHaveCount(0);

    await redo(page).click();
    await expect(outline(page, id)).toHaveCount(0);
    await undo(page).click();
    await expect(outline(page, id)).toBeAttached();
});

/** The line lies on the photo, and over nothing that is named. */
async function lineIsFree(page, ...others) {
    const line = await said(page).locator('p').boundingBox(), view = await page.locator('.editing .photo-viewport').boundingBox();
    expect(line.y, 'the line is on the photo').toBeGreaterThan(view.y);
    expect(line.x, 'and not beside it').toBeGreaterThanOrEqual(view.x);
    expect(line.x + line.width, 'nor over its right edge').toBeLessThanOrEqual(view.x + view.width);
    for (const other of others) {
        const b = await page.locator(other).boundingBox();
        expect(line.y + line.height <= b.y || line.x >= b.x + b.width || b.x + b.width <= line.x, `the line is free of ${other}`).toBe(true);
    }
}

for (const width of [390, 1280]) {
    test(`${width} wide: the line lies above the heat map's scale, and above the walk`, async ({ page, world }) => {
        const phone = width === 390;
        await openLarge(page, world, width);
        await page.addStyleTag({ content: '.wall-said > p { animation: none !important; }' });      // it stays, however slow the machine is
        const layers = phone ? layersButton(page) : page.locator('.bw-toolbar button[title="Layers and highlights"]');
        const close = () => phone ? closeMenu(page) : layers.click();
        const deleteAndUndo = async () => {
            await page.locator('.editing svg.hold-overlay > [data-hold]').nth(5).dispatchEvent('click');
            await page.getByRole('button', { name: 'Delete on save' }).click({ timeout: 2000 }).catch(() => {});    // asked where boulders use it
            await expect(undo(page)).toBeEnabled();
            // The line said before stays in the page, faded out, until the next one takes its place.
            await said(page).locator('p').evaluateAll(all => all.forEach(p => p.setAttribute('data-before', '')));
            await undo(page).click();
            await expect(said(page).locator('p:not([data-before])')).toHaveText(/^\s*Undone: deleting/);
        };
        // By its button: the editor takes a key only a moment after it is drawn.
        if (phone) {
            await pickFrom(page, 'Add', 'Delete hold');
        } else {
            await page.getByTitle('Delete hold (D)').click();
            await expect(page.getByTitle('Delete hold (D)')).toHaveClass(/is-active/);
        }

        await layers.click();
        await page.getByRole('checkbox', { name: 'Heat map' }).check();
        await close();
        await expect(page.locator('.wall-heat-scale')).toContainText('Heavily used');
        await deleteAndUndo();
        await lineIsFree(page, '.wall-heat-scale .heat-legend');
        await picture(page, `${phone ? 'phone-390' : 'wide'}-5-heat-map`);

        await layers.click();
        await page.getByRole('radio', { name: 'Usage' }).check();
        await close();
        await expect(page.locator('.wall-walk')).toContainText('holds in use');
        await deleteAndUndo();
        await lineIsFree(page, '.wall-walk');
        await picture(page, `${phone ? 'phone-390' : 'wide'}-6-walk`);
    });
}
