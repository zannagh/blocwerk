// Hold products: the wall's inventory with Edit, the product form, the wall editor's block and the administrator's page,
// on a phone and on a desktop, light and dark. Each engine has its own wall (seed/SeedHoldProducts.cs), which it changes.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { liveWall } from '../harness/box.mjs';
import { startEditing, save } from '../harness/wall-wide.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 1280, height: 900 }];
const SHOTS = process.env.BW_SHOTS || '.out/shots';
// A one-pixel PNG: enough to be uploaded, scaled and stored.
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==', 'base64');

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
    await expect(crimp).toContainText('94 €');
    await shots(page, 'inventory', browserName);

    const form = page.locator('.product-form');
    await clickUntil(page.getByRole('button', { name: 'Edit Technical Crimp' }), () => expect(form).toBeVisible({ timeout: 1500 }));
    await expect(form.getByLabel('Name', { exact: true })).toHaveValue('Technical Crimp');
    await expect(form.getByRole('button', { name: 'Back to the shared data' })).toBeVisible();
    await shots(page, 'product-form', browserName);

    await form.getByLabel('Amount').first().fill('99');
    await form.getByLabel('Amount').first().blur();
    await form.getByRole('button', { name: 'Save' }).click();
    await expect(page.locator('.hi-group', { hasText: 'Technical Crimp' })).toContainText('99 €');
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

const crimpOf = page => page.locator('.hi-group', { hasText: 'Technical Crimp' });

async function editCrimp(page) {
    const form = page.locator('.product-form');
    await clickUntil(page.getByRole('button', { name: 'Edit Technical Crimp' }), () => expect(form).toBeVisible({ timeout: 1500 }));
    return form;
}

test('leaving typed input asks first, large text fits, and back to the shared data drops the wall\'s own', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[0]);
    await openInventory(page, world, browserName);
    let form = await editCrimp(page);
    await expect(form.getByLabel('Name', { exact: true })).toBeFocused();

    await form.getByLabel('Name', { exact: true }).fill('Typed, not saved');
    await form.getByLabel('Name', { exact: true }).blur();
    await form.getByRole('button', { name: 'Cancel' }).click();
    await page.getByRole('button', { name: 'Keep editing' }).click();
    await form.getByRole('button', { name: 'Cancel' }).click();
    await page.getByRole('button', { name: 'Discard', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Edit Technical Crimp' })).toBeFocused();

    form = await editCrimp(page);
    await page.evaluate(() => { document.documentElement.style.fontSize = '200%'; });
    await page.screenshot({ path: `${SHOTS}/2-product-form-200-${browserName}.png`, fullPage: true, animations: 'disabled' });
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
    await page.evaluate(() => { document.documentElement.style.fontSize = ''; });

    await form.getByRole('button', { name: 'Back to the shared data' }).click();
    await expect(form).toHaveCount(0);
    await expect(crimpOf(page)).toContainText('89 €');
});

test('an uploaded picture and link are saved for the wall, and an administrator takes them over', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[1]);
    await openInventory(page, world, browserName);
    const form = await editCrimp(page);
    await form.locator('input[type=file]').setInputFiles({ name: 'hold.png', mimeType: 'image/png', buffer: PNG });
    await expect(form.locator('img.hold-product-thumb')).toHaveAttribute('src', /^data:image/);
    await form.getByLabel('Buy link').fill('https://kieselform.example/ours');
    await form.getByLabel('Buy link').blur();
    await form.getByRole('button', { name: 'Save' }).click();
    await expect(crimpOf(page).getByRole('link', { name: 'Buy' })).toHaveAttribute('href', 'https://kieselform.example/ours');

    await signIn(page, world.users.tara, '/administration/hold-products');
    await page.goto('/administration/hold-products');
    const change = page.locator('.hold-wall-changes li', { hasText: `Kieselform ${browserName}` });
    await expect(change).toContainText('kieselform.example/ours');
    await page.getByRole('button', { name: `Take over Technical Crimp from Products ${browserName}` }).click();
    await expect(change).toHaveCount(0);
});

test('the administrator\'s save shows the other one\'s change instead of writing over it', async ({ page, context, world, browserName }) => {
    await page.setViewportSize(SIZES[1]);
    await signIn(page, world.users.tara, '/administration/hold-products');
    const open = async tab => {
        await tab.goto('/administration/hold-products');
        const maker = tab.locator('.option-group', { has: tab.getByLabel(`Name of Kieselform ${browserName}`, { exact: true }) });
        const edit = tab.getByRole('button', { name: 'Edit Sloper M' });
        await clickUntil(maker.getByRole('button', { name: 'Products' }), () => expect(edit).toBeVisible({ timeout: 1500 }));
        await edit.click();
        const form = tab.locator('.wall-product-dialog .product-form');
        await expect(form).toBeVisible();
        return form;
    };
    const second = await context.newPage();
    const theirs = await open(second);
    const mine = await open(page);

    await mine.getByLabel('Amount').first().fill('36');
    await mine.getByLabel('Amount').first().blur();
    await mine.getByRole('button', { name: 'Save' }).click();
    await expect(mine).toHaveCount(0);

    await theirs.getByLabel('Amount').first().fill('40');
    await theirs.getByLabel('Amount').first().blur();
    await theirs.getByRole('button', { name: 'Save' }).click();
    await expect(second.getByRole('alert')).toContainText('Somebody else changed this product');
    await expect(theirs.getByLabel('Amount').first()).toHaveValue('36');
    await second.close();
});

test('which one and the mount are saved and cleared in the editor, with undo', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[1]);
    const wall = world.walls[`products-${browserName}`];
    await signIn(page, world.users[`products-${browserName}`], `/walls/${wall.id}`);
    const which = page.getByRole('group', { name: 'Which one of the set' });
    const screws = page.getByRole('group', { name: 'Mounted with' }).getByRole('button', { name: 'Screws (Spax)' });
    const first = which.getByRole('button', { name: /^1\/4/ });
    const open = async () => {
        await page.goto(`/walls/${wall.id}`);
        await liveWall(page);
        await startEditing(page, '[data-hold]');
        await expect(async () => {
            if (!await which.isVisible()) {
                const holds = page.locator('.editing svg.hold-overlay > [data-hold]');
                const lefts = await holds.evaluateAll(all => all.map(h => h.getBoundingClientRect().left));
                await holds.nth(lefts.indexOf(Math.min(...lefts))).dispatchEvent('click');
            }

            await expect(which).toBeVisible({ timeout: 2000 });
        }).toPass({ timeout: 20000 });
    };

    await open();
    await expect(screws).toHaveAttribute('aria-pressed', 'false');
    await screws.click();
    await expect(screws).toHaveAttribute('aria-pressed', 'true');
    await page.locator('.wall-top').getByRole('button', { name: 'Undo' }).click();
    await expect(screws).toHaveAttribute('aria-pressed', 'false');
    await screws.click();
    await save(page).click();
    await expect(save(page)).toBeDisabled();

    await open();
    await expect(screws).toHaveAttribute('aria-pressed', 'true');
    await expect(first).toHaveAttribute('aria-pressed', 'true');
    await screws.click();
    await first.click();
    await save(page).click();
    await expect(save(page)).toBeDisabled();

    await open();
    await expect(screws).toHaveAttribute('aria-pressed', 'false');
    await expect(first).toHaveAttribute('aria-pressed', 'false');
});
