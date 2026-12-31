// Hold products: the wall's inventory with Edit, the product form, the wall editor's block and the administrator's page,
// on a phone and on a desktop, light and dark. Each engine has its own wall (seed/SeedHoldProducts.cs), which it changes.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { liveWall } from '../harness/box.mjs';
import { startEditing } from '../harness/wall-wide.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 1280, height: 900 }];
const SHOTS = process.env.BW_SHOTS || '.out/shots';

test.afterEach(({ page }) => leaveEditors(page));

async function shots(page, name, engine, prepare) {
    for (const size of SIZES) {
        await page.setViewportSize(size);
        await prepare?.(size);
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await expect(page.getByText('Loading...')).toHaveCount(0);
            await page.screenshot({ path: `${SHOTS}/2-${name}-${engine}-${size.width}-${colorScheme}.png`, fullPage: true, animations: 'disabled' });
            const sticksOut = await page.evaluate(() => {
                const width = document.documentElement.clientWidth;
                return document.documentElement.scrollWidth <= width ? [] : [...document.querySelectorAll('body *')]
                    .filter(e => e.getBoundingClientRect().right > width + 1)
                    .map(e => `${e.tagName}.${e.className} ${Math.round(e.getBoundingClientRect().right)}`).slice(0, 8);
            });
            expect(sticksOut, `${name} at ${size.width}`).toEqual([]);
        }
    }
}

async function openInventory(page, world, engine) {
    const wall = world.walls[`products-${engine}`];
    const url = `/walls/${wall.id}/inventory`;
    await signIn(page, world.users[`products-${engine}`], url);
    await page.goto(url);
    await expect(page.locator('.hold-inventory')).toBeVisible();
    return wall;
}

test('the inventory shows the set, the price and what the wall changed, and Edit saves for the wall', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[0]);
    await openInventory(page, world, browserName);
    const crimp = page.locator('.hi-group', { hasText: 'Technical Crimp' });
    await expect(crimp).toContainText('3 of 4 on this wall');
    await expect(crimp).toContainText('Missing: 3/4');
    await expect(crimp).toContainText('94.00 EUR');
    await shots(page, 'inventory', browserName);

    const form = page.locator('.product-form');
    await clickUntil(page.getByRole('button', { name: 'Edit Technical Crimp' }), () => expect(form).toBeVisible({ timeout: 1500 }));
    await expect(form.getByLabel('Name', { exact: true })).toHaveValue('Technical Crimp');
    await expect(form.getByRole('button', { name: 'Back to the shared data' })).toBeVisible();
    await shots(page, 'product-form', browserName);

    await form.getByLabel('Amount').first().fill('99');
    await form.getByLabel('Amount').first().blur();
    await form.getByRole('button', { name: 'Save' }).click();
    await expect(page.locator('.hi-group', { hasText: 'Technical Crimp' })).toContainText('99.00 EUR');
});

test('the wall editor says which one of the set a hold is, and opens the product data', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[1]);
    const wall = world.walls[`products-${browserName}`];
    await signIn(page, world.users[`products-${browserName}`], `/walls/${wall.id}`);
    await page.goto(`/walls/${wall.id}`);
    await liveWall(page);
    await startEditing(page, '[data-hold]');
    const which = page.getByRole('group', { name: 'Which one of the set' });
    await expect(async () => {
        if (!await which.isVisible()) {
            const holds = page.locator('.editing svg.hold-overlay > [data-hold]');
            const lefts = await holds.evaluateAll(all => all.map(h => h.getBoundingClientRect().left));
            await holds.nth(lefts.indexOf(Math.min(...lefts))).dispatchEvent('click');
        }

        await expect(which).toBeVisible({ timeout: 2000 });
    }).toPass({ timeout: 20000 });
    await expect(page.getByRole('group', { name: 'Mounted with' })).toBeVisible();
    // On a phone the card shows its fields after "More"; the block under test is then scrolled to.
    const show = target => async size => {
        const more = page.locator('button.opt-btn.wall-narrow-only', { hasText: 'More' });
        if (size.width < 1000 && !await target.isVisible()) {
            await more.click();
        }

        await target.scrollIntoViewIfNeeded();
    };
    await shots(page, 'editor', browserName, show(which));

    await page.setViewportSize(SIZES[1]);
    await page.getByRole('button', { name: 'Open product data' }).click();
    await expect(page.locator('.wall-product-dialog .product-form')).toBeVisible();
    await shots(page, 'editor-product', browserName, show(page.locator('.wall-product-dialog').getByLabel('Name', { exact: true })));
});

test('the administrator sees the wall\'s change and edits the shared product', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[1]);
    await signIn(page, world.users.tara, '/administration/hold-products');
    await page.goto('/administration/hold-products');
    const change = page.locator('.hold-wall-changes li', { hasText: `Kieselform ${browserName}` });
    await expect(change).toContainText('Buy link');
    const maker = page.locator('.option-group', { has: page.getByLabel(`Name of Kieselform ${browserName}`, { exact: true }) });
    const edit = page.getByRole('button', { name: 'Edit Sloper M' });
    await clickUntil(maker.getByRole('button', { name: 'Products' }), () => expect(edit).toBeVisible({ timeout: 1500 }));
    await edit.click();
    await expect(page.locator('.wall-product-dialog .product-form')).toBeVisible();
    await shots(page, 'admin', browserName);

    await page.setViewportSize(SIZES[1]);
    await change.getByRole('button', { name: 'Decline' }).click();
    await expect(change).toHaveCount(0);
});
