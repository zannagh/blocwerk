// The wall editor's pull directions on a crowded wall (Pam's Busy wall): a press on a hold's centre dot and a drag set
// its direction, with a thin arrow following the pointer; while a hold is chosen a tap anywhere, on another hold too,
// aims it and never chooses that other hold; Escape lets go. BW_SHOT_DIR=<dir> also writes the screenshots of the wall
// (the default view, the Pull tool, the missing-information overlay) for a before/after comparison.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const openEditor = async (page, world) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.pam, `/walls/${world.walls.busy.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    const consent = page.locator('.bw-consent button');
    if (await consent.isVisible()) {
        await consent.click();
    }
};

const pickPull = async (page) => {
    const pull = page.getByTitle('Pull direction (W)');
    await pull.click();
    await expect(pull).toHaveClass(/is-active/);
};

/** The centre of a hold's dot (or of any element) in page pixels. */
const centre = locator => locator.evaluate(el => {
    const r = el.getBoundingClientRect();
    return { x: r.left + (r.width / 2), y: r.top + (r.height / 2) };
});

const dot = (page, i) => page.locator('.editing [data-pull-dot]').nth(i);

/** The visible dot of the i-th hold, when it is drawn as the chosen one (each hold's dots share a group). */
const chosenDot = (page, i) => dot(page, i).locator('xpath=..').locator('.hold-pull-dot.chosen');

/** The chosen hold's thin arrow as its shaft's direction (x2 - x1, y2 - y1) in viewBox units. */
const chosenArrow = page => page.locator('.editing [data-pull-chosen] .hold-pull-main line').evaluate(l => ({
    dx: l.x2.baseVal.value - l.x1.baseVal.value, dy: l.y2.baseVal.value - l.y1.baseVal.value,
}));

test('screenshots of the busy wall', async ({ page, world }, info) => {
    const dir = process.env.BW_SHOT_DIR;
    test.skip(!dir || info.project.name !== 'chromium', 'only with BW_SHOT_DIR, once');
    await openEditor(page, world);
    const photo = page.locator('.editing .photo-viewport');
    const tag = process.env.BW_SHOT_TAG || 'shot';
    await page.waitForTimeout(500);
    await photo.screenshot({ path: `${dir}/${tag}-1-default.png` });
    await pickPull(page);
    await page.waitForTimeout(300);
    await photo.screenshot({ path: `${dir}/${tag}-2-pull-tool.png` });
    await page.locator('.editing [data-hold]').nth(12).click({ force: true });
    await page.waitForTimeout(300);
    await photo.screenshot({ path: `${dir}/${tag}-3-pull-chosen.png` });
    await page.keyboard.press('Escape');
    await page.getByTitle('Pull direction (W)').click();
    await page.keyboard.press('i');
    await page.waitForTimeout(300);
    await photo.screenshot({ path: `${dir}/${tag}-4-missing-info.png` });
    await page.keyboard.press('i');
    await page.keyboard.press('i');
});

test('a drag from a hold\'s dot sets its direction, with an arrow that follows', async ({ page, world }) => {
    await openEditor(page, world);
    await pickPull(page);
    const from = await centre(dot(page, 1));
    await page.mouse.move(from.x, from.y);
    await page.mouse.down();
    await page.mouse.move(from.x + 20, from.y + 5, { steps: 3 });
    await page.mouse.move(from.x + 60, from.y + 2, { steps: 4 });
    await expect(page.locator('.editing [data-pull-layer] line')).toHaveCount(2);
    await page.mouse.up();

    await expect(page.locator('.editing [data-pull-layer] line')).toHaveCount(0);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    const arrow = await chosenArrow(page);
    expect(arrow.dx).toBeGreaterThan(0);
    expect(Math.abs(arrow.dy)).toBeLessThan(arrow.dx / 3);
    await page.locator('.batch-discard').click();
});

test('a pen or a finger drag sets the direction too', async ({ page, world }) => {
    await openEditor(page, world);
    await pickPull(page);
    for (const [i, pointerType] of ['pen', 'touch'].entries()) {
        const target = dot(page, pointerType === 'pen' ? 2 : 4);
        const from = await centre(target);
        await target.evaluate((el, { from, pointerType }) => {
            const base = { bubbles: true, cancelable: true, composed: true, pointerId: 7, pointerType, isPrimary: true };
            el.dispatchEvent(new PointerEvent('pointerdown', { ...base, clientX: from.x, clientY: from.y, buttons: 1 }));
            for (let s = 1; s <= 5; s++) {
                window.dispatchEvent(new PointerEvent('pointermove', { ...base, clientX: from.x, clientY: from.y - (s * 12), buttons: 1 }));
            }
            window.dispatchEvent(new PointerEvent('pointerup', { ...base, clientX: from.x, clientY: from.y - 60 }));
        }, { from, pointerType });
        await expect(page.locator('.batch-save')).toContainText(`(${i + 1})`);
        const arrow = await chosenArrow(page);
        expect(arrow.dy).toBeLessThan(0);
        expect(Math.abs(arrow.dx)).toBeLessThan(-arrow.dy / 3);
    }
    await page.locator('.batch-discard').click();
});

test('while a hold is chosen, a tap on another hold aims it and Escape lets go', async ({ page, world }) => {
    await openEditor(page, world);
    await pickPull(page);
    const hint = page.locator('.bw-toolbar-row .option-hint').first();
    await dot(page, 11).click();
    await expect(hint).toContainText('Tap where');
    await expect(chosenDot(page, 11)).toHaveCount(1);
    const chosen = await hint.textContent();

    // A tap on another hold's centre aims the chosen one at it.
    const from = await centre(dot(page, 11));
    const other = await centre(dot(page, 12));
    await page.mouse.click(other.x, other.y);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    await expect(hint).toHaveText(chosen);
    const arrow = await chosenArrow(page);
    expect(Math.sign(arrow.dx)).toBe(Math.sign(other.x - from.x));
    expect(Math.sign(arrow.dy)).toBe(Math.sign(other.y - from.y));

    await page.keyboard.press('Escape');
    await expect(hint).toContainText('Press on a hold');
    await expect(page.locator('.editing [data-pull-chosen]')).toHaveCount(0);

    // With nothing chosen a tap chooses the hold again.
    await dot(page, 12).click();
    await expect(hint).toContainText('Tap where');
    await expect(chosenDot(page, 12)).toHaveCount(1);
    await expect(page.locator('.editing [data-pull-chosen]')).toHaveCount(0);
    await page.locator('.batch-discard').click();
});
