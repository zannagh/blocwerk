// The wall editor's toolbar never scrolls sideways: whatever tool is picked, its bar and the options row under it wrap
// inside their width (a control pushed off the right edge read as cut off). Phone and laptop width.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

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
