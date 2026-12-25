// The new wall editor on a phone, on Wes's Large wall: nothing that opens, closes or is picked changes the size or the
// place of the photo, nor what of it is shown.
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
import { GROUPS, openPhoneEditor, photo, tool, layersButton, openGroup, pickFrom, closeMenu, pickHold, changeType } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

/** By script, so that nothing is scrolled into view for it. */
const press = locator => locator.evaluate(e => e.click());

/** Compares the photo with how it was at the beginning; `moved` has what was different. */
const watch = async page => {
    await page.waitForTimeout(1000);
    const before = await photo(page), moved = [];
    return {
        moved,
        still: async (what, box) => {
            await page.waitForTimeout(250);
            const now = await photo(page);
            if (String(now.box) !== String(before.box) || (!box && String(now.shown) !== String(before.shown))) {
                moved.push(`${what}: ${now.box} / ${now.shown} instead of ${before.box} / ${before.shown}`);
            }
        },
    };
};

test('the photo stays where it is while menus, chips and the card open and close', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 393, height: 852 });
    const { moved, still } = await watch(page);

    await press(layersButton(page));
    await expect(page.locator('.wall-layers')).toBeVisible();
    await still('Layers opened');
    await press(page.getByRole('radio', { name: 'Changes' }));
    await expect(page.locator('.wall-chips')).toBeVisible();
    await still('chips opened');
    await press(page.locator('.wall-layers [aria-label="Close"]'));
    await expect(page.locator('.wall-layers.is-open')).toHaveCount(0);
    await still('Layers closed');
    await press(page.locator('.wall-chip[data-only="moved"]'));
    await still('one kind chosen');
    await press(page.locator('.wall-chip-stop'));
    await expect(page.locator('.wall-chips')).toBeHidden();
    await still('chips closed');
    await press(page.getByRole('button', { name: 'More', exact: true }));
    await expect(page.locator('.wall-sheet')).toBeVisible();
    await still('More opened');
    await closeMenu(page);
    await still('More closed');
    expect(moved).toEqual([]);
});

test('the photo stays where it is while tools are picked, a hold is changed and the change is discarded', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 393, height: 852 });
    const { moved, still } = await watch(page);
    for (const [group, tools] of Object.entries(GROUPS)) {
        await openGroup(page, group);
        await still(`${group} opened`);
        await closeMenu(page);
        for (const [label, word] of tools) {
            await pickFrom(page, group, label);
            await expect(tool(page, group)).toContainText(word);
            await still(label);
        }
    }

    await tool(page, 'Select').click();
    // One the open card (420 px at most, from below the photo) leaves free: a hold it covers comes up on purpose (wall-phone-card.spec.mjs).
    await pickHold(page, await page.locator('.editing svg.hold-overlay').evaluate(svg => {
        const v = document.querySelector('.editing .photo-viewport').getBoundingClientRect();
        return [...svg.querySelectorAll(':scope > [data-hold]:not([pointer-events="none"])')].find(e => {
            const r = e.getBoundingClientRect();
            return r.top > v.top + 60 && r.bottom < v.bottom - 400 && r.left > v.left && r.right < v.right;
        }).dataset.hold;
    }));
    await still('a hold picked');
    await changeType(page);
    await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
    await still('a change');
    await page.getByRole('button', { name: 'More', exact: true }).click();
    await page.getByRole('button', { name: 'Discard unsaved changes' }).click();
    await expect(page.locator('.wall-top-save')).toHaveText('Saved');
    await still('the change discarded');

    // A step of the walk moves the photo on purpose, in a box that stays.
    await layersButton(page).click();
    await page.getByRole('radio', { name: 'Changes' }).check();
    await closeMenu(page);
    await page.getByTitle('Next hold').click();
    await expect(page.locator('.wall-walk b')).toHaveText(/^1 of/);
    await still('a step of the walk', true);
    expect(moved).toEqual([]);
});
