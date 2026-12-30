// Suggested pull directions in the wall editor (three seeded ones on Pam's Busy wall: a sure one, a guess, and one without a
// direction): drawn only while the Pull tool is on, kept and removed from the tool's row, and gone from the overlay then.
// Nothing is saved: the wall is shared with other tests.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { pickTool, discardChanges, startEditing } from '../harness/wall-wide.mjs';
import { openPhoneEditor, pickFrom } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const layer = page => page.locator('.editing [data-pull-suggestion-layer]');
const button = (page, name) => page.locator('.bw-toolbar-row').getByRole('button', { name });

/** Chooses the hold with this kind of suggestion by its centre dot. */
const choose = async (page, mark) => {
    const id = await page.locator(`.editing [data-suggested][data-mark="${mark}"]`).getAttribute('data-suggested');
    await page.locator(`.editing [data-pull-dot="${id}"]`).click();
    await expect(page.locator(`[data-pull-suggestion="${mark}"]`)).toBeVisible();
};

test('suggestions are shown with the Pull tool, kept, removed and undone', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.pam, `/walls/${world.walls.busy.id}`);
    await startEditing(page, '[data-hold]');
    await expect(layer(page)).toHaveCount(0);

    await pickTool(page, 'Pull direction');
    await expect(page.locator('.editing [data-suggested]')).toHaveCount(3);
    await expect(layer(page)).toHaveAttribute('data-shown', /[1-3]/);

    // The chosen hold's is there in full, whatever lies around it.
    await choose(page, 'sure');
    await expect(layer(page).locator('path.main.shaft.sure.chosen')).toHaveCount(1);
    await button(page, 'Keep').click();
    await expect(page.locator('.batch-save')).toContainText('(1)');
    await expect(page.locator('.editing [data-pull-chosen]')).toHaveCount(1);
    await expect(page.locator('.editing [data-suggested]')).toHaveCount(2);
    await expect(layer(page).locator('.chosen')).toHaveCount(0);
    await page.keyboard.press('Escape');

    await choose(page, 'none');
    await expect(button(page, 'Keep')).toHaveCount(0);
    await expect(layer(page).locator('text.sign')).toHaveCount(1);
    await button(page, 'Remove').click();
    await expect(page.locator('.batch-save')).toContainText('(2)');
    await expect(page.locator('.editing [data-suggested]')).toHaveCount(1);
    await page.keyboard.press('Escape');

    await choose(page, 'unsure');
    await expect(layer(page).locator('path.main.shaft.unsure.chosen')).toHaveCount(1);
    await discardChanges(page);
});

test('the marks of suggested colours make room for the arrows while the Pull tool is on', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await startEditing(page);
    const colours = page.locator('.editing .hold-suggested-color');
    await expect(colours).not.toHaveCount(0);
    await pickTool(page, 'Pull direction');
    await expect(colours).toHaveCount(0);
    await pickTool(page, 'Select');
    await expect(colours).not.toHaveCount(0);
});

/** How far a button reaches below what is shown of the tool's row; 0 or less when all of it can be pressed. */
const cutOff = async (page, name) => {
    await expect(button(page, name)).toBeVisible();
    return button(page, name).evaluate(b => b.getBoundingClientRect().bottom - b.closest('.bw-toolbar-row').getBoundingClientRect().bottom);
};

test('on a phone every button for a suggestion is in sight without scrolling the row', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 375, height: 667 }, world.users.pam, world.walls.busy);
    await pickFrom(page, 'Mark', 'Pull direction');
    await expect(page.locator('.editing [data-suggested]')).toHaveCount(3);
    expect(await cutOff(page, /^Keep the 1 sure/)).toBeLessThanOrEqual(0);

    for (const mark of ['sure', 'unsure']) {
        await choose(page, mark);
        expect(await cutOff(page, 'Keep'), mark).toBeLessThanOrEqual(0);
        expect(await cutOff(page, 'Remove'), mark).toBeLessThanOrEqual(0);
        await page.keyboard.press('Escape');
    }

    await choose(page, 'none');
    expect(await cutOff(page, 'Remove')).toBeLessThanOrEqual(0);
});
