// The card of a picked hold in the new wall editor on a phone, on Wes's Large wall: what is mostly done is at hand, the rest
// is under More, a name that was typed is never lost, and neither the card nor the keyboard hides the hold for good.
import path from 'node:path';
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
import { finger } from '../harness/finger.mjs';
import { openPhoneEditor, card, cardButton, pickHold, photo, showChanges, wrongPlaces } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const PHONE = { width: 390, height: 844 };
const title = page => card(page).locator('.wall-hold-head b');
const nameField = page => card(page).getByRole('textbox', { name: 'Name' });
const row = page => page.locator('.bw-toolbar-row');
const height = locator => locator.evaluate(e => e.getBoundingClientRect().height);
const save = page => page.locator('.wall-top-save');

/** How many colours the picture of the hold has; an empty one has one. */
const colours = page => card(page).locator('canvas').evaluate(c => {
    const d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data, seen = new Set();
    for (let i = 0; i < d.length; i += 4) {
        seen.add(`${d[i]},${d[i + 1]},${d[i + 2]}`);
    }

    return seen.size;
});

/** A finger where no real one can be had: WebKit's driver taps but does not hold. Pointer and touch events, in a browser's order. */
const touchByHand = page => {
    const send = (kind, at) => page.evaluate(({ kind, at }) => {
        const [pointer, touch] = { down: ['pointerdown', 'touchstart'], move: ['pointermove', 'touchmove'], up: ['pointerup', 'touchend'] }[kind];
        const target = kind === 'down' ? document.elementFromPoint(at.x, at.y) : window.__finger.target;
        const { x, y } = at ?? window.__finger;
        window.__finger = { target, x, y };
        target.dispatchEvent(new PointerEvent(pointer, {
            bubbles: true, cancelable: true, pointerId: 7, pointerType: 'touch', isPrimary: true, clientX: x, clientY: y,
        }));
        const points = [{ identifier: 1, clientX: x, clientY: y, target }], event = new Event(touch, { bubbles: true, cancelable: true });
        Object.defineProperty(event, 'touches', { value: kind === 'up' ? [] : points });
        Object.defineProperty(event, 'changedTouches', { value: points });
        target.dispatchEvent(event);
        if (kind === 'up') {
            document.elementFromPoint(x, y).dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, clientX: x, clientY: y }));
        }
    }, { kind, at });
    return { down: at => send('down', at), move: at => send('move', at), up: () => send('up') };
};

test('the card says which hold it is, and shows all fields only when asked', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    await pickHold(page, 300);
    await expect(card(page).locator('.wall-hold-head span')).toHaveText(/boulder/);
    await expect.poll(() => colours(page), { message: 'the picture has the hold' }).toBeGreaterThan(3);
    await expect(card(page).locator('select').first()).toBeHidden();
    expect(await height(row(page))).toBeLessThan(150);

    await cardButton(page, 'More').click();
    await expect(nameField(page)).toBeVisible();
    await expect(card(page).locator('select').last()).toBeAttached();
    await expect(card(page).getByRole('button', { name: 'Del', exact: true })).toBeHidden();
    await pickHold(page, 310);
    await expect(nameField(page), 'open from hold to hold').toBeVisible();
    await card(page).getByRole('button', { name: 'Let go of this hold' }).click();
    await expect(card(page)).toHaveCount(0);
    await pickHold(page, 300);
    await expect(nameField(page), 'closed for the next one').toBeHidden();
});

test('a name counts with the next touch, whatever is touched', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    const other = await pickHold(page, 310), named = await pickHold(page, 300);
    await cardButton(page, 'More').click();
    await nameField(page).fill('Big one');
    // As Safari does it on a phone: the touch leaves the field focused, so no change is told by itself.
    for (const event of ['pointerdown', 'pointerup']) {
        await page.locator('.editing .photo-viewport').dispatchEvent(event, { pointerId: 5, pointerType: 'touch', isPrimary: true });
    }

    await expect(title(page)).toHaveText('Big one');
    await expect(save(page)).toHaveText('Save 1');
    await pickHold(page, other);
    await expect(title(page)).not.toHaveText('Big one');
    await expect(nameField(page)).not.toHaveValue('Big one');
    await pickHold(page, named);
    await expect(nameField(page)).toHaveValue('Big one');
    await nameField(page).fill('Big two');
    await nameField(page).press('Enter');
    await expect(title(page)).toHaveText('Big two');
});

test('Shape goes on with the same hold, and Remove takes it off', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    const id = await pickHold(page, 300);
    await cardButton(page, 'Shape').click();
    await expect(page.locator('.wall-tool[data-group="Shape"]')).toHaveAttribute('aria-pressed', 'true');
    await expect(page.locator(`.editing svg.hold-overlay > [data-hold="${id}"][stroke="#ffffff"]`)).toBeAttached();
    await page.locator('.wall-tool[data-group="Select"]').click();
    await pickHold(page, id);
    await cardButton(page, 'Remove').click();
    const sure = page.getByRole('button', { name: 'Delete on save' });
    await expect.poll(async () => await sure.count() + (await card(page).count() ? 0 : 1)).toBeGreaterThan(0);
    if (await sure.count()) {
        await sure.click();
    }

    await expect(page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]`)).toHaveCount(0);
    await expect(save(page)).toHaveText(/^Save \d/);
});

test('while the hold it sits on is asked for, the card makes room for the photo', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    const lower = await pickHold(page, 310), upper = await pickHold(page, 300);
    await cardButton(page, 'More').click();
    await card(page).getByRole('button', { name: 'Put on another hold' }).click();
    await expect(card(page).locator('.wall-hold-top')).toBeHidden();
    await expect(card(page).getByRole('button', { name: 'Cancel' })).toBeVisible();
    expect(await height(row(page))).toBeLessThan(150);
    expect(await wrongPlaces(page)).toEqual([]);
    await page.locator(`.editing svg.hold-overlay > [data-hold="${lower}"]`).first().dispatchEvent('click');
    await expect(card(page).locator('.wall-hold-head span')).toHaveText(/sits on/i);
    await expect(page.locator(`.editing svg.hold-overlay > [data-hold="${upper}"][stroke="#ffffff"]`).first()).toBeAttached();
    await expect(nameField(page), 'as open as before').toBeVisible();
});

test('a hold the card would cover comes up, and the photo goes back afterwards', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    await page.waitForTimeout(1000);
    const before = await photo(page);
    const low = await page.locator('.editing svg.hold-overlay > [data-hold]').evaluateAll(all => {
        const v = document.querySelector('.editing .photo-viewport').getBoundingClientRect();
        return all.findIndex(e => {
            const r = e.getBoundingClientRect();
            return r.bottom > v.bottom - 40 && r.bottom < v.bottom && r.left > v.left && r.right < v.right;
        });
    });
    expect(low, 'a hold at the lower edge of the screen').toBeGreaterThan(-1);
    const overlap = () => page.evaluate(() => {
        const h = document.querySelector('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]').getBoundingClientRect();
        return Math.round(h.bottom - document.querySelector('.bw-toolbar').getBoundingClientRect().top);
    });
    await pickHold(page, low);
    await expect.poll(overlap).toBeLessThan(0);
    await cardButton(page, 'More').click();
    await expect(nameField(page)).toBeVisible();
    await expect.poll(overlap).toBeLessThan(0);
    await card(page).getByRole('button', { name: 'Let go of this hold' }).click();
    await expect(card(page)).toHaveCount(0);
    await expect.poll(() => photo(page)).toEqual(before);
});

for (const by of ['mouse', 'touch']) {
    test(`a low hold pressed unsteadily moves only as far as the ${by}, and the photo waits for the release`, async ({ page, world, browserName }) => {
        await openPhoneEditor(page, world, PHONE);
        await page.waitForTimeout(1000);
        const at = await page.evaluate(() => {
            const v = document.querySelector('.editing .photo-viewport').getBoundingClientRect();
            // Not a hold's marks, which have its id too; and whole pixels, because WebKit's mouse presses at those.
            for (const e of document.querySelectorAll('.editing svg.hold-overlay > [data-hold]:not([pointer-events="none"])')) {
                const r = e.getBoundingClientRect(), x = Math.round(r.x + (r.width / 2)), y = Math.round(r.y + (r.height / 2));
                if (r.bottom > v.bottom - 60 && r.bottom < v.bottom && document.elementFromPoint(x, y)?.dataset.hold === e.dataset.hold) {
                    return { id: e.dataset.hold, x, y };
                }
            }

            return null;
        });
        expect(at, 'a hold at the lower edge that a finger meets').not.toBeNull();
        const place = () => page.locator(`.editing svg.hold-overlay > [data-hold="${at.id}"]`).first().evaluate(e => {
            const r = e.getBoundingClientRect(), i = document.querySelector('.editing img.wall-photo').getBoundingClientRect();
            return { inPhoto: r.y - i.y, bottom: r.bottom };
        });
        const before = await place(), shown = await photo(page);
        await page.evaluate(() => window.addEventListener('pointerdown', e => { window.pressed = e.target.dataset?.hold; }, { capture: true, once: true }));
        // A finger runs through more than a mouse does: the panning, the pinch and the magnifier (viewport-gestures.js).
        const hand = by === 'touch' && browserName === 'webkit' ? touchByHand(page) : await finger(page, by);
        await hand.down({ x: at.x, y: at.y });
        await expect.poll(() => page.evaluate(() => window.pressed), { message: 'the press meets the hold itself' }).toBe(at.id);
        await expect(card(page)).toBeVisible();
        await page.waitForTimeout(300);
        expect(await photo(page), 'the finger is still down').toEqual(shown);
        await hand.move({ x: at.x, y: at.y - 2 });
        await hand.move({ x: at.x, y: at.y - 4 });
        await hand.up();
        await expect(save(page)).toHaveText('Save 1');
        await expect.poll(async () => (await place()).bottom).toBeLessThan(await page.locator('.bw-toolbar').evaluate(e => e.getBoundingClientRect().top));
        expect(Math.abs((await place()).inPhoto - before.inPhoto + 4)).toBeLessThan(2);
        await expect(page.locator(`.editing svg.hold-overlay > [data-hold="${at.id}"][stroke="#ffffff"]`).first()).toBeAttached();
    });
}

test('during the walk the picked hold takes no more of the photo than the options have', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    const empty = await height(page.locator('.bw-toolbar'));
    await showChanges(page);
    await page.getByTitle('Next hold').click();
    await expect(cardButton(page, 'Changed')).toBeVisible();
    await expect(card(page).locator('.wall-hold-head')).toBeHidden();
    expect(await height(page.locator('.bw-toolbar'))).toBe(empty);
    await page.getByRole('button', { name: 'Stop highlighting' }).click();
    await expect(card(page).locator('.wall-hold-head')).toBeVisible();
    await expect.poll(() => colours(page), { message: 'the picture has the hold' }).toBeGreaterThan(3);
});

test('the card stands on the keyboard with the field in sight, and the photo stays', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONE);
    await pickHold(page, 300);
    await cardButton(page, 'More').click();
    await page.waitForTimeout(500);
    const before = await photo(page), KEYBOARD = 336;
    const keyboard = high => page.evaluate(h => {
        Object.defineProperty(window.visualViewport, 'height', { configurable: true, get: () => innerHeight - h });
        window.visualViewport.dispatchEvent(new Event('resize'));
    }, high);
    await nameField(page).focus();
    await keyboard(KEYBOARD);
    const place = () => page.evaluate(() => {
        const of = css => document.querySelector(css).getBoundingClientRect();
        return { card: of('.bw-toolbar'), field: of('.wall-hold-name input'), top: of('.wall-top').bottom };
    });
    await expect.poll(async () => Math.round((await place()).card.bottom)).toBe(PHONE.height - KEYBOARD);
    const { card: c, field, top } = await place();
    expect(c.top).toBeGreaterThanOrEqual(top);
    expect(field.top).toBeGreaterThan(c.top);
    expect(field.bottom).toBeLessThanOrEqual(c.bottom);
    expect(await photo(page)).toEqual(before);
    if (process.env.BW_PICTURES) {
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `keyboard-${test.info().project.name}.png`) });
    }

    await nameField(page).blur();
    await keyboard(0);
    await expect.poll(async () => Math.round((await place()).card.bottom)).toBeGreaterThan(PHONE.height - 80);
    expect(await wrongPlaces(page)).toEqual([]);
});
