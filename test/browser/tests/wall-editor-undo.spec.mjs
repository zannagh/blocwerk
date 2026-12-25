// Undo and redo in the new wall editor, on Wes's Large wall: the buttons on a phone and in the wide toolbar, the line that
// says what was undone, and the photo that goes to a hold out of sight. What each edit is as a step: EditorHistoryWalkTests.cs.
// BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, card, pickHold, changeType, photo, wrongPlaces } from '../harness/wall-phone.mjs';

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

/** Puts the photo steps of WallEditorTop.razor into the row, as a wall with two photos has them: how far it is too wide, and what is too small. */
const fullRow = page => page.locator('.wall-top').evaluate(row => {
    const photo = document.createElement('div'), button = '<button type="button" class="wall-top-button"><svg viewBox="0 0 24 24"></svg></button>';
    photo.className = 'wall-top-photo';
    photo.innerHTML = `${button}<span>1<span class="wall-top-of"> of </span>2</span>${button}`;
    row.firstElementChild.after(photo);
    // A stand-in for Save: the page goes on writing into the text of its own button.
    const save = row.querySelector('.wall-top-save'), full = save.cloneNode();
    full.textContent = 'Save 12';
    save.replaceWith(full);
    const right = Math.max(...[...row.children].map(e => e.getBoundingClientRect().right));
    const small = [...row.querySelectorAll('button')].map(b => b.getBoundingClientRect()).filter(r => r.width < 43.5 || r.height < 43.5).map(r => r.width);
    full.replaceWith(save);
    return { over: Math.max(0, Math.round(right - innerWidth)), small };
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
        // This wall has one photo. The fullest row has the way to the other photos too, and two digits at Save.
        expect(await fullRow(page), 'the row with the photos').toEqual({ over: 0, small: [] });
        await picture(page, `phone-${width}-4-fullest-row`);
        await page.locator('.wall-top-photo').evaluate(e => e.remove());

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

test('in the wide toolbar: the photo goes to a hold that is out of sight', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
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
