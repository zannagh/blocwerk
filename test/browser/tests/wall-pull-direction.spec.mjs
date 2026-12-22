// The wall editor's pull directions on a crowded wall (Pam's Busy wall): a press on a hold's centre dot and a drag set
// its direction, with a thin arrow following the pointer, and leave the chosen hold as it was; while a hold is chosen a
// tap anywhere, on another hold too, aims it and never chooses that other hold; Escape lets go. Real finger input
// (Chromium's protocol) drags, taps right after and pinches; a short finger drag is not also a tap, and a swipe off
// the dots still scrolls the page. BW_SHOT_DIR=<dir> also writes the screenshots of the wall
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

/** A thin arrow as its shaft's direction (x2 - x1, y2 - y1) in viewBox units. */
const shaft = arrow => arrow.locator('.hold-pull-main line').evaluate(l => ({
    dx: l.x2.baseVal.value - l.x1.baseVal.value, dy: l.y2.baseVal.value - l.y1.baseVal.value,
}));

/** The chosen hold's arrow. */
const chosenArrow = page => shaft(page.locator('.editing [data-pull-chosen]'));

/** The i-th hold's arrow while it is not chosen (rendered hidden until hovered). */
const holdArrow = async (page, i) => shaft(page.locator(`.editing [data-pull-for="${await dot(page, i).getAttribute('data-pull-dot')}"]`));

/** Fingers on the page through Chromium's protocol: real touch events, so pointer, touch and click all follow. */
const fingers = async page => {
    const cdp = await page.context().newCDPSession(page);
    await cdp.send('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    const send = (type, ...points) => cdp.send('Input.dispatchTouchEvent', {
        type, touchPoints: points.map((p, id) => ({ x: p.x, y: p.y, id })),
    });
    return {
        send,
        tap: async p => {
            await send('touchStart', p);
            await send('touchEnd');
        },
        drag: async (from, dx, dy, steps = 6) => {
            await send('touchStart', from);
            for (let s = 1; s <= steps; s++) {
                await send('touchMove', { x: from.x + (dx * s / steps), y: from.y + (dy * s / steps) });
                await page.waitForTimeout(16);
            }
            await send('touchEnd');
        },
        detach: () => cdp.detach(),
    };
};

/** The photo's zoom and scroll, which a drag on a dot must leave alone. */
const viewportState = page => page.locator('.editing .photo-viewport').evaluate(v => ({
    zoom: Number(v.firstElementChild.style.getPropertyValue('--zoom') || 1), left: v.scrollLeft, top: v.scrollTop,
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
    const arrow = await holdArrow(page, 1);
    expect(arrow.dx).toBeGreaterThan(0);
    expect(Math.abs(arrow.dy)).toBeLessThan(arrow.dx / 3);

    // The drag chose nothing: the next tap on another hold chooses that hold, and the dragged one keeps its direction.
    await expect(page.locator('.editing [data-pull-chosen]')).toHaveCount(0);
    const other = await centre(dot(page, 12));
    await page.mouse.click(other.x, other.y);
    await expect(chosenDot(page, 12)).toHaveCount(1);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    expect(await holdArrow(page, 1)).toEqual(arrow);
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
        const arrow = await holdArrow(page, pointerType === 'pen' ? 2 : 4);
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
    // The holds come in the order of their random ids, so these two may be level or in one column: then that part of the
    // arrow is only a rounding remainder, and its sign says nothing.
    expect(other).not.toEqual(from);
    for (const [part, distance] of [[arrow.dx, other.x - from.x], [arrow.dy, other.y - from.y]]) {
        if (Math.abs(distance) > 1) {
            expect(Math.sign(part)).toBe(Math.sign(distance));
        } else {
            expect(Math.abs(part)).toBeLessThan(0.2);
        }
    }

    await page.keyboard.press('Escape');
    await expect(hint).toContainText('Press on a hold');
    await expect(page.locator('.editing [data-pull-chosen]')).toHaveCount(0);

    // With nothing chosen a tap chooses the hold again.
    await dot(page, 12).click();
    await expect(hint).toContainText('Tap where');
    await expect(chosenDot(page, 12)).toHaveCount(1);
    const twelve = await dot(page, 12).getAttribute('data-pull-dot');
    await expect(page.locator(`.editing [data-pull-chosen]:not([data-pull-chosen="${twelve}"])`)).toHaveCount(0);
    await page.locator('.batch-discard').click();
});

test('a real finger drags a direction, a quick tap after it lands, and a second finger cancels', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await openEditor(page, world);
    await pickPull(page);
    const hint = page.locator('.bw-toolbar-row .option-hint').first();
    const touch = await fingers(page);

    // A tap chooses hold 3; a finger drag on hold 6 sets that one's direction, chooses nothing and moves no photo.
    await touch.tap(await centre(dot(page, 3)));
    await expect(chosenDot(page, 3)).toHaveCount(1);
    const before = await viewportState(page);
    const done = await centre(page.getByTitle('Let go of this hold (Esc)'));
    const six = await centre(dot(page, 6));
    await touch.drag(six, 0, -60);

    // Right away, a tap on Done lets go of hold 3: the drag swallowed no tap.
    await touch.tap(done);
    await expect(hint).toContainText('Press on a hold');
    await expect(page.locator('.batch-save')).toContainText('(1)');
    const arrow = await holdArrow(page, 6);
    expect(arrow.dy).toBeLessThan(0);
    expect(Math.abs(arrow.dx)).toBeLessThan(-arrow.dy / 3);
    expect(await viewportState(page)).toEqual(before);

    // A second finger while dragging hold 8: the drag is dropped and the two fingers pinch the photo.
    const from = await centre(dot(page, 8));
    const moved = { x: from.x + 30, y: from.y };
    await touch.send('touchStart', from);
    await touch.send('touchMove', moved);
    await expect(page.locator('.editing [data-pull-layer] line')).toHaveCount(2);
    await touch.send('touchStart', moved, { x: from.x + 30, y: from.y + 60 });
    for (let s = 1; s <= 6; s++) {
        await touch.send('touchMove', { x: from.x + 30, y: from.y - (s * 15) }, { x: from.x + 30, y: from.y + 60 + (s * 15) });
        await page.waitForTimeout(16);
    }
    await touch.send('touchEnd');
    await touch.detach();
    await expect(page.locator('.editing [data-pull-layer] line')).toHaveCount(0);
    expect((await viewportState(page)).zoom).toBeGreaterThan(before.zoom);
    await page.waitForTimeout(300);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    await page.locator('.batch-discard').click();
});

test('a short finger drag is not also a tap on the dragged hold', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await openEditor(page, world);
    await pickPull(page);
    const touch = await fingers(page);
    await touch.tap(await centre(dot(page, 3)));
    await expect(chosenDot(page, 3)).toHaveCount(1);

    // Just past the 12 px a direction needs, still inside the browser's tap slop: the browser also sends a click on
    // hold 5, which would aim hold 3 at it. Only hold 5's direction is written, and hold 3 stays chosen.
    await touch.drag(await centre(dot(page, 5)), 13, 0, 2);
    await touch.detach();
    await expect(page.locator('.batch-save')).toContainText('(1)');
    await page.waitForTimeout(600);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    await expect(chosenDot(page, 3)).toHaveCount(1);
    await page.locator('.batch-discard').click();
});

test('a quick tap right after a long finger drag still chooses the tapped hold', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await openEditor(page, world);
    await pickPull(page);
    const other = await centre(dot(page, 9));
    const touch = await fingers(page);

    // A long drag ends without a click, so nothing waits to swallow the tap that follows at once.
    await touch.drag(await centre(dot(page, 7)), 0, -60);
    await touch.tap(other);
    await touch.detach();
    await expect(chosenDot(page, 9)).toHaveCount(1);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    await page.locator('.batch-discard').click();
});

test('a finger swipe that starts off the dots scrolls the page', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await openEditor(page, world);
    await pickPull(page);
    const box = await page.locator('.editing .photo-viewport').boundingBox();

    // The editor fits the window, so its scroll container (.wall-page) gets room below it; and every touchmove is
    // recorded as the page left it.
    await page.locator('.editing .photo-viewport').evaluate(v => {
        const spacer = document.createElement('div');
        spacer.style.cssText = 'flex: 0 0 1500px; height: 1500px';
        v.closest('.wall-page').appendChild(spacer);
        window.__moves = [];
        window.addEventListener('touchmove', e => window.__moves.push(e.defaultPrevented));
    });
    const scrollTop = () => page.locator('.editing .photo-viewport').evaluate(v => v.closest('.wall-page').scrollTop);
    const before = await scrollTop();

    // The photo's left edge, left of every hold, low on the screen: a swipe up from there.
    const from = { x: box.x + (box.width * 0.015), y: Math.min(box.y + box.height - 10, 880) };
    const touch = await fingers(page);
    await touch.drag(from, 0, -200, 10);
    await touch.detach();
    await expect.poll(scrollTop).toBeGreaterThan(before);
    const moves = await page.evaluate(() => window.__moves);
    expect(moves.length).toBeGreaterThan(0);
    expect(moves.filter(prevented => prevented)).toEqual([]);
    await expect(page.locator('.batch-save')).toHaveCount(0);
});
