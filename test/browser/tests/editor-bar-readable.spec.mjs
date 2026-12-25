// Every text on the wall editor's dark bar can be read, in light and in dark, whatever tool is picked: the bar is dark in
// both, so a text without a colour of its own takes the page's, which in light is nearly black.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));
// The old editor's dark bar.
test.skip(!process.env.BW_OLD_EDITOR, 'only the old editor, BW_OLD_EDITOR=true');

// What the bar's hints reach today, the faintest text on it. It is less than the 4.5:1 WCAG asks for text of this size.
const LEAST = 3;

// An error has to be read, so it gets what WCAG asks.
const LEAST_ERROR = 4.5;

// One hold of the busy wall by its place (SeedBusyWall: row 1, column 7), as the holds' order differs from one database to the
// next, and the marks of holds without a colour carry data-hold too, but take no click.
const PICKED = '[data-hold][cx="76.50"][cy="22.20"]';

/** The bar's texts whose contrast to what is behind them is below `least`, as "text (contrast)"; `which` picks some of them. */
const unreadable = (page, least, which = '*') => page.locator('.bw-toolbar').evaluate((bar, { limit, only }) => {
    const canvas = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
    const over = (colours) => {
        canvas.clearRect(0, 0, 1, 1);
        for (const colour of colours) {
            canvas.fillStyle = colour;
            canvas.fillRect(0, 0, 1, 1);
        }
        return [...canvas.getImageData(0, 0, 1, 1).data].slice(0, 3);
    };
    const light = rgb => {
        const [r, g, b] = rgb.map(v => v / 255).map(v => v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    };
    const contrast = element => {
        const behind = [];
        for (let e = element; e; e = e.parentElement) {
            behind.unshift(getComputedStyle(e).backgroundColor);
        }
        const [a, b] = [light(over(behind)), light(over([...behind, getComputedStyle(element).color]))];
        return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
    };
    const own = e => [...e.childNodes].some(n => n.nodeType === Node.TEXT_NODE && n.textContent.trim() !== '');
    return [...bar.querySelectorAll(only)]
        .filter(e => (own(e) || e.matches('input[type="file"]')) && !e.closest('select, datalist, svg, :disabled') && e.checkVisibility())
        .map(e => ({ text: e.textContent.trim().slice(0, 40) || e.type, value: contrast(e) }))
        .filter(t => t.value < limit)
        .map(t => `${t.text} (${t.value.toFixed(1)})`);
}, { limit: least, only: which });

for (const colorScheme of ['light', 'dark']) {
    test(`every text on the editor's bar can be read (${colorScheme})`, async ({ page, world }) => {
        await page.emulateMedia({ colorScheme });
        await page.setViewportSize({ width: 390, height: 844 });
        await signIn(page, world.users.pam, `/walls/${world.walls.busy.id}`);
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));

        const tools = page.locator('.bw-toolbar .tb-tool:not(:disabled)');
        for (let i = 0; i < await tools.count(); i++) {
            await tools.nth(i).click();
            await expect(tools.nth(i)).toHaveClass(/is-active/);
            expect(await unreadable(page, LEAST), `tool ${i}`).toEqual([]);
        }

        // A picked hold's row has the most labels; its product can be picked there too.
        const select = page.getByTitle('Select / Move (M)');
        await select.click();
        await expect(select).toHaveClass(/is-active/);
        await page.locator(`.editing ${PICKED}`).click();
        const product = page.locator('.hold-product-picker');
        await expect(product).toBeVisible();
        expect(await unreadable(page, LEAST), 'a hold is picked').toEqual([]);
        await product.getByRole('button', { name: 'Set' }).click();
        await expect(product.getByLabel('Manufacturer')).toBeVisible();
        expect(await unreadable(page, LEAST), 'its product is set').toEqual([]);

        // A product without a name is refused, with an error on the bar.
        await product.getByRole('button', { name: 'OK' }).click();
        await expect(product.getByRole('alert')).toBeVisible();
        expect(await unreadable(page, LEAST_ERROR, '.hold-product-picker [role="alert"]'), 'an error').toEqual([]);

        // The product's own row, with the only file field on the bar. Never saved: the hold's edit is discarded.
        await product.getByLabel('Manufacturer').fill('Bar Holds');
        await product.getByLabel('Product', { exact: true }).fill('Readable One');
        await product.getByRole('button', { name: 'OK' }).click();
        await product.getByRole('button', { name: 'Edit product' }).click();
        await expect(page.getByLabel('Picture:')).toBeVisible();
        expect(await unreadable(page, LEAST), 'its product is edited').toEqual([]);
        await page.locator('.batch-discard').click();
    });
}
