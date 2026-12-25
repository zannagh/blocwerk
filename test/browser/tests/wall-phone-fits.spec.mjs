// The new wall editor on the phones people have, on Wes's Large wall: every control lies on the screen, none over another,
// a finger meets each of them, and every tool of the wide toolbar is reached from its new place.
// BW_PICTURES names a folder that gets the pictures, light and dark.
import path from 'node:path';
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
import {
    PHONES, GROUPS, openPhoneEditor, tool, sheet, layersButton, openGroup, pickFrom, closeMenu, showChanges, wrongPlaces, cardButton, pickHold, changeType,
} from '../harness/wall-phone.mjs';
import { press, touch } from '../harness/lens.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const more = page => page.getByRole('button', { name: 'More', exact: true });

const picture = async (page, name) => {
    if (process.env.BW_PICTURES) {
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-${test.info().project.name}.png`) });
    }
};

const fits = async (page, what) => {
    // Settled: WebKit draws a few frames a second here, and what lies above the options follows them with the next one.
    await page.waitForTimeout(200);
    await expect.soft.poll(() => wrongPlaces(page), { message: what, timeout: 3000 }).toEqual([]);
};

/** Through everything that opens; `name` begins the pictures' names. */
const walkThrough = async (page, name) => {
    await fits(page, 'opened');
    await picture(page, `${name}-1-open`);
    await more(page).click();
    await expect(sheet(page)).toBeVisible();
    await fits(page, 'More');
    await picture(page, `${name}-2-more`);
    await closeMenu(page);
    await openGroup(page, 'Add');
    await fits(page, 'the group Add');
    await picture(page, `${name}-3-group`);
    await closeMenu(page);
    for (const [group, tools] of Object.entries(GROUPS)) {
        for (const [label] of tools) {
            await pickFrom(page, group, label);
            await fits(page, label);
            await picture(page, `${name}-tool-${label.split(' ')[0]}`);
        }
    }

    await tool(page, 'Select').click();
    await layersButton(page).click();
    await expect(page.locator('.wall-layers')).toBeVisible();
    await fits(page, 'Layers');
    await picture(page, `${name}-4-layers`);
    await closeMenu(page);
    await showChanges(page);
    await fits(page, 'the changes');
    await picture(page, `${name}-5-changes`);
    await page.getByTitle('Next hold').click();
    await expect(page.locator('.wall-walk b')).toHaveText(/^1 of/);
    await expect(cardButton(page, 'More')).toBeVisible();
    await fits(page, 'a hold of the walk');
    await picture(page, `${name}-6-walk`);
    await page.getByRole('button', { name: 'Stop highlighting' }).click();
    await fits(page, 'its card');
    await picture(page, `${name}-7-card`);
    await cardButton(page, 'More').click();
    await expect(cardButton(page, 'Less')).toBeVisible();
    await fits(page, 'all its fields');
    await picture(page, `${name}-8-fields`);
    await page.locator('.bw-toolbar-row').evaluate(e => { e.scrollTop = e.scrollHeight; });
    await picture(page, `${name}-9-last-fields`);
};

for (const size of PHONES) {
    for (const colorScheme of ['light', 'dark']) {
        test(`everything has its place (${size.width}x${size.height}, ${colorScheme})`, async ({ page, world }) => {
            await page.emulateMedia({ colorScheme });
            await openPhoneEditor(page, world, size);
            await walkThrough(page, `${size.width}-${colorScheme}`);
        });
    }
}

test('it keeps clear of the notch and the home bar, and large text fits', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 393, height: 852 });
    await page.addStyleTag({ content: '.app-shell { --wall-inset-top: 59px !important; --wall-inset-bottom: 34px !important; }' });
    await fits(page, 'with insets');
    const { top, bottom } = await page.evaluate(() => {
        const of = css => [...document.querySelectorAll(css)].map(e => e.getBoundingClientRect()).filter(r => r.width > 0);
        return { top: Math.min(...of('.wall-top button').map(r => r.top)), bottom: Math.max(...of('.wall-tool').map(r => r.bottom)) };
    });
    expect(top).toBeGreaterThanOrEqual(59);
    expect(bottom).toBeLessThanOrEqual(852 - 34);
    await page.addStyleTag({ content: 'html { font-size: 130% !important; }' });
    await walkThrough(page, 'large-text');
});

test('zoomed in, the photo\'s right edge comes out from under the round buttons', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 390, height: 844 });
    const view = page.locator('.editing .photo-viewport');
    await expect.poll(() => page.locator('.editing img.wall-photo').first().evaluate(i => i.complete && i.naturalWidth > 0
        && i.closest('.photo-viewport').style.getPropertyValue('--fit-aspect') !== '')).toBe(true);
    // It may open on the wall in it, which is zoomed in already.
    await page.waitForTimeout(500);
    if (await view.evaluate(v => v._bwModel.getZoom()) <= 1.01) {
        await view.evaluate(v => v._bwModel.zoomTo(3));
    }

    await expect.poll(() => view.evaluate(v => {
        v.scrollLeft = v.scrollWidth;
        const photo = v.querySelector('img.wall-photo').getBoundingClientRect();
        return photo.right - document.querySelector('.wall-floats').getBoundingClientRect().left;
    }), 'how far the photo reaches under the buttons').toBeLessThanOrEqual(0.5);
    await picture(page, 'past-the-edge');
});

test('the top row fits the narrowest phone with two photos and a change to save', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 320, height: 568 }, world.users.pia, world.walls.wide);
    await expect(page.locator('.wall-top-photo')).toBeVisible();
    await tool(page, 'Add').click();
    await expect(tool(page, 'Add')).toHaveAttribute('aria-pressed', 'true');
    const photo = await page.locator('.editing .photo-viewport').boundingBox();
    await page.mouse.click(photo.x + (photo.width / 2), photo.y + (photo.height / 2));
    await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
    await expect(page.locator('.wall-top').getByRole('button', { name: 'Undo' })).toBeEnabled();
    const { over, wrong } = await page.locator('.wall-top').evaluate(top => {
        const all = [...top.querySelectorAll('button')].filter(b => b.checkVisibility()).map(b => [b.getAttribute('aria-label') || b.textContent.trim(), b.getBoundingClientRect()]);
        const wrong = all.flatMap(([name, r], i) => [
            ...(r.left < -0.5 || r.right > innerWidth + 0.5 ? [`${name} is outside`] : []),
            ...all.slice(i + 1).filter(([, o]) => r.left < o.right - 0.5 && o.left < r.right - 0.5 && r.top < o.bottom - 0.5 && o.top < r.bottom - 0.5)
                .map(([other]) => `${name} lies over ${other}`),
        ]);
        return { over: top.scrollWidth - top.clientWidth, wrong };
    });
    expect(over, 'wider than the row').toBeLessThanOrEqual(0);
    expect(wrong).toEqual([]);
    await picture(page, '320-top-row');
});

test('every tool is reached from the bar, and the bar says which one is in use', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 390, height: 844 });
    for (const [group, tools] of Object.entries(GROUPS)) {
        await expect(tool(page, group)).toContainText(group);           // until one of its tools was used
        for (const [label, word] of tools) {
            await pickFrom(page, group, label);
            await expect(tool(page, group)).toHaveAttribute('aria-pressed', 'true');
            await expect(tool(page, group)).toContainText(word);
            await expect(page.locator('.bw-toolbar-row')).toHaveText(/\w/);
        }

        await tool(page, 'Select').click();
        await expect(tool(page, group)).toContainText(tools.at(-1)[1]);
    }

    await more(page).click();
    for (const label of ['Re-detect holds on this panel', 'Discard unsaved changes']) {
        await expect(sheet(page).getByRole('button', { name: label })).toBeVisible();
    }

    await closeMenu(page);
    await layersButton(page).click();
    for (const label of ['Hold names', 'Missing details', 'Suggested colours', 'Usage', 'Pull directions']) {
        await expect(page.locator('.wall-layers label').filter({ hasText: label })).toBeVisible();
    }
});

test('every visit to the editor begins with the first tool of each group', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 390, height: 844 });
    const words = () => page.locator('.wall-tool').allInnerTexts();
    const first = ['Select', 'Add', 'Shape', 'Colour', 'Mark'];
    expect((await words()).map(w => w.trim())).toEqual(first);
    await pickFrom(page, 'Shape', 'Merge two holds into one');
    await pickFrom(page, 'Colour', 'Pipette');
    await expect(tool(page, 'Shape')).toContainText('Merge');
    await page.getByRole('button', { name: 'Leave the editor' }).click();
    await expect(page.locator('.wall-top')).toHaveCount(0);
    await page.getByTitle('Edit wall').click();
    await expect(tool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');
    expect((await words()).map(w => w.trim())).toEqual(first);
});

test('the cross asks before it drops a change', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 390, height: 844 });
    await pickHold(page, 300);
    await changeType(page);
    await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
    const question = page.getByRole('dialog', { name: 'Discard unsaved hold changes?' });
    await page.getByRole('button', { name: 'Leave the editor' }).click();
    await picture(page, 'leave');
    await question.getByRole('button', { name: 'Cancel' }).click();
    await expect(question).toHaveCount(0);
    await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
    await page.getByRole('button', { name: 'Leave the editor' }).click();
    await question.getByRole('button', { name: 'Discard & leave' }).click();
    await expect(page.locator('.wall-top')).toHaveCount(0);
    await expect(page.getByTitle('Edit wall')).toBeVisible();
});

test('the magnifier lies over the chips and the round buttons', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 390, height: 844 });
    await showChanges(page);
    await page.locator('.editing .photo-viewport').evaluate(v => v._bwModel.centerOn(0.5, 0.5, 2));
    await page.waitForTimeout(300);
    for (const css of ['.wall-chip[data-only="moved"]', '[data-wall-fit]']) {
        // The magnifier is 140 wide and ends 24 above the finger: a free spot of the photo from which it covers the control.
        const { finger, control } = await page.locator(css).evaluate(e => {
            const r = e.getBoundingClientRect(), x = r.x + (r.width / 2), y = r.y + (r.height / 2);
            for (let dy = 60; dy < 130; dy += 6) {
                for (let dx = -50; dx <= 50; dx += 6) {
                    const under = document.elementFromPoint(x + dx, y + dy);
                    if (Math.hypot(dx, dy - 94) < 60 && under?.closest('.photo-viewport') && !window.bwGestures.isInteractiveTarget(under)) {
                        return { finger: { x: x + dx, y: y + dy }, control: { x, y } };
                    }
                }
            }

            return {};
        });
        expect(finger, `a free spot below ${css}`).toBeDefined();
        await press(page, finger, `the magnifier over ${css}`);
        expect(await page.evaluate(({ x, y }) => {
            const el = [...document.querySelectorAll('.bw-zoom-lens')].find(e => e.style.display !== 'none');
            el.style.pointerEvents = 'auto';
            const top = document.elementFromPoint(x, y);
            el.style.pointerEvents = 'none';
            return el.contains(top) ? 'on top' : `under ${top?.className}`;
        }, control), css).toBe('on top');
        await touch(page, 'touchend', finger);
        await page.waitForTimeout(200);
    }
});
