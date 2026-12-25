// The wall editor's toolbar never scrolls sideways: whatever tool is picked, its bar and the options row under it wrap
// inside their width (a control pushed off the right edge read as cut off). Phone and laptop width.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));
// The old editor's toolbar; the new one's places are in wall-phone-fits.spec.mjs.
test.skip(!process.env.BW_OLD_EDITOR, 'only the old editor, BW_OLD_EDITOR=true');

const overflow = locator => locator.evaluate(el => el.scrollWidth - el.clientWidth);

for (const width of [402, 1440]) {
    test(`no tool's toolbar is wider than the screen (${width}px)`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 900 });
        await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));

        const bar = page.locator('.bw-toolbar-bar');
        const row = page.locator('.bw-toolbar-row');
        const tools = page.locator('.bw-toolbar .tb-tool:not(:disabled)');
        const count = await tools.count();
        expect(count).toBeGreaterThan(3);
        for (let i = 0; i < count; i++) {
            await tools.nth(i).click();
            await expect(tools.nth(i)).toHaveClass(/is-active/);
            expect(await overflow(bar), `bar, tool ${i}`).toBeLessThanOrEqual(1);
            expect(await overflow(row), `row, tool ${i}`).toBeLessThanOrEqual(1);
        }

        expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(1);
    });
}

const openEditor = async (page, world, size) => {
    await page.setViewportSize(size);
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
};
const height = locator => locator.evaluate(el => el.getBoundingClientRect().height);
const middle = locator => locator.evaluate(el => el.getBoundingClientRect().top + el.getBoundingClientRect().height / 2);

// A phone on its side: the bar wraps to a height no fixed figure fits, and the photo takes what the tools leave, down to
// a floor below which the page scrolls instead.
const PHOTO_FLOOR = 200;
for (const size of [{ width: 874, height: 402 }, { width: 932, height: 430 }]) {
    test(`landscape phone: tools and photo share one screen (${size.width}x${size.height})`, async ({ page, world }) => {
        await openEditor(page, world, size);
        const tools = page.locator('.bw-toolbar .tb-tool:not(:disabled)');
        const topbar = await page.locator('.wall-page').first().evaluate(el => el.getBoundingClientRect().top);
        for (let i = 0; i < await tools.count(); i++) {
            await tools.nth(i).click();
            await expect(tools.nth(i)).toHaveClass(/is-active/);
            const toolbar = await height(page.locator('.bw-toolbar'));
            const photo = await height(page.locator('.editing .photo-viewport'));
            expect(photo, `photo, tool ${i}`).toBeGreaterThanOrEqual(PHOTO_FLOOR - 1);
            expect(toolbar + photo, `toolbar and photo, tool ${i}`)
                .toBeLessThanOrEqual(Math.max(size.height - topbar, toolbar + PHOTO_FLOOR) + 1);
        }
    });
}

for (const size of [{ width: 402, height: 874 }, { width: 874, height: 402 }]) {
    test(`'Sits on' keeps its label with its value (${size.width}x${size.height})`, async ({ page, world }) => {
        await openEditor(page, world, size);
        // The cookie notice lies over the docked bar's row.
        await page.locator('.bw-consent button').click();
        // Two holds in the working copy only (never saved): one to put on the other.
        const photo = page.locator('.editing .photo-viewport');
        const add = page.getByTitle('Add hold (A)');
        await expect(add).not.toHaveClass(/is-active/);         // so until the browser has said that no tool is stored
        await add.click();
        await expect(add).toHaveClass(/is-active/);
        for (const [i, x] of [0.3, 0.7].entries()) {
            const box = await photo.evaluate(el => ({ w: el.clientWidth, h: el.clientHeight }));
            await photo.click({ position: { x: box.w * x, y: box.h * 0.5 } });
            await expect(page.locator('.batch-save')).toContainText(`(${i + 1})`);
        }
        const ids = await page.locator('.editing [data-hold]').evaluateAll(els => [...new Set(els.map(el => el.dataset.hold))]);
        const hold = id => page.locator(`.editing [data-hold="${id}"]`).first();
        const select = page.getByTitle('Select / Move (M)');
        await select.click();
        await expect(select).toHaveClass(/is-active/);
        await hold(ids[0]).click();

        const pair = page.locator('.hold-stack-pair');
        await page.getByRole('button', { name: 'Put on another hold…' }).click();
        await expect(page.getByRole('button', { name: 'Cancel', exact: true })).toBeVisible();
        await hold(ids[1]).click();
        await expect(page.getByRole('button', { name: 'Not on a hold' })).toBeVisible();

        const label = await middle(pair.locator('label'));
        expect(Math.abs(label - await middle(pair.locator('.hold-stack-base')))).toBeLessThan(8);
        expect(await overflow(page.locator('.bw-toolbar-row'))).toBeLessThanOrEqual(1);
        // With a hold selected the tools are at their tallest: on its side the photo still keeps its floor.
        if (size.width > size.height) {
            expect(await height(photo)).toBeGreaterThanOrEqual(PHOTO_FLOOR - 1);
        }
        await page.locator('.batch-discard').click();
    });
}
