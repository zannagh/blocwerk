// The card of the walk through the changes, on phones, on Wes's Large wall: it stays in sight above the toolbar, and the
// hold a step brought in is not under it. Asked by the places on the screen and by script clicks, because Playwright
// scrolls a button into view before it clicks it (and the whole page sideways with it, in Chromium), which no person does.
// BW_PICTURES names a folder that gets the pictures, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const SIZES = [{ width: 414, height: 715 }, { width: 412, height: 915 }, { width: 375, height: 667 }];
const TOTAL = 20;

const openWalk = async (page, world, size) => {
    await page.setViewportSize(size);
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
    await page.getByTitle('Layers and highlights').click();
    await page.getByRole('radio', { name: 'Changes' }).check();
    await page.getByTitle('Layers and highlights').click();
    await page.locator('.wall-chip[data-only="moved"]').evaluate(chip => chip.click());
    await expect(page.locator('.wall-walk b')).toHaveText(`${TOTAL} holds moved`);
};

/** What is wrong with the places on the screen; empty when a person sees the card and the picked hold. */
const wrong = (page, picked) => page.evaluate(wanted => {
    const found = [], card = document.querySelector('.wall-walk'), c = card.getBoundingClientRect();
    const tools = document.querySelector('.bw-toolbar').getBoundingClientRect();
    if (c.height < 40 || c.top < 0 || c.bottom > innerHeight || c.left < 0 || c.right > innerWidth) {
        found.push(`the card is off the screen: ${c.top} to ${c.bottom} of ${innerHeight}, ${c.left} to ${c.right} of ${innerWidth}`);
    }

    if (c.bottom > tools.top) {
        found.push(`the card is under the toolbar: ${c.bottom}, the toolbar begins at ${tools.top}`);
    }

    for (const button of card.querySelectorAll('button')) {
        const b = button.getBoundingClientRect(), top = document.elementFromPoint(b.x + (b.width / 2), b.y + (b.height / 2));
        if (!button.contains(top)) {
            found.push(`something covers ${button.title}: ${top?.className}`);
        }
    }

    if (wanted) {
        const hold = document.querySelector('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]');
        const h = hold?.getBoundingClientRect(), v = document.querySelector('.editing .photo-viewport').getBoundingClientRect();
        const page = document.querySelector('.wall-page:has(.wall-walk)').getBoundingClientRect();
        if (!h) {
            found.push('no hold is picked');
        } else if (h.top < Math.max(v.top, page.top) || h.bottom > Math.min(v.bottom, tools.top) || (h.bottom > c.top && h.top < c.bottom)) {
            found.push(`the hold is not in sight: ${h.top} to ${h.bottom}, page from ${page.top}, card ${c.top} to ${c.bottom}, toolbar from ${tools.top}`);
        }
    }

    return found;
}, picked);

/** In sight, and still so once the toolbar has the picked hold's options. */
const expectInSight = async (page, picked, message) => {
    await expect.poll(() => wrong(page, picked), { message }).toEqual([]);
    await page.waitForTimeout(700);
    expect(await wrong(page, picked), `${message}, a moment later`).toEqual([]);
};

const step = async (page, title, times, place) => {
    for (let i = 0; i < times; i++) {
        await page.getByTitle(title).evaluate(button => button.click());
    }

    await expect(page.locator('.wall-walk b')).toHaveText(`${place} of ${TOTAL}`);
    await expect(page.locator('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]').first()).toBeAttached();
};

const picture = async (page, name) => {
    if (!process.env.BW_PICTURES) {
        return;
    }

    for (const colorScheme of ['light', 'dark']) {
        await page.evaluate(theme => document.documentElement.setAttribute('data-theme', theme), colorScheme);
        await page.waitForTimeout(300);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-${test.info().project.name}-${colorScheme}.png`) });
    }
};

for (const size of SIZES) {
    const phone = `${size.width}x${size.height}`;
    test(`the card and the picked hold stay in sight (${phone})`, async ({ page, world }) => {
        await openWalk(page, world, size);
        await expectInSight(page, false, 'before the first step');
        await step(page, 'Next hold', 1, 1);
        await expectInSight(page, true, 'after the first step');
        await picture(page, `${phone}-first`);
        await step(page, 'Next hold', 8, 9);
        await expectInSight(page, true, 'after a later step');
        await picture(page, `${phone}-later`);
        await step(page, 'Previous hold', 9, TOTAL);
        await expectInSight(page, true, 'at the last hold');
        await picture(page, `${phone}-last`);
    });
}

test('a photo moved by hand stays where it was put', async ({ page, world }) => {
    await openWalk(page, world, SIZES[0]);
    await step(page, 'Next hold', 9, 9);
    await expectInSight(page, true, 'after the step');
    const scroller = page.locator('.wall-page:has(.wall-walk)');
    await page.locator('.editing .photo-viewport').dispatchEvent('pointerdown', { pointerId: 5, pointerType: 'touch', isPrimary: true });
    const put = await scroller.evaluate(e => { e.scrollTop = 0; return e.scrollTop; });
    await page.getByTitle('Pipette').first().evaluate(button => button.click());        // another height of the toolbar
    await page.waitForTimeout(700);
    expect(await scroller.evaluate(e => e.scrollTop)).toBe(put);
    await expectInSight(page, false, 'the card all the same');
});
