// A hold's 3D shape: the button in the inventory, on a boulder's page and in the wall editor, the viewer, and the
// administrator's queue. Each engine has its own wall (seed/SeedHoldShapes.cs).
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { liveWall } from '../harness/box.mjs';
import { startEditing } from '../harness/wall-wide.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 1280, height: 900 }];
const SHOTS = process.env.BW_SHOTS || '.out/shots';
const NAME = '3D shape of Shaped Crimp, 1/2';

test.afterEach(({ page }) => leaveEditors(page));

const dialog = page => page.getByRole('dialog', { name: NAME });
const drawn = page => page.locator('.hold-shape-stage[data-ready="true"] canvas');

async function openViewer(page, button = page.getByRole('button', { name: NAME })) {
    await clickUntil(button, () => expect(dialog(page)).toBeVisible({ timeout: 2000 }));
    await expect(drawn(page)).toBeVisible({ timeout: 20000 });
    await expect(dialog(page)).not.toContainText('could not be shown');
}

async function shots(page, name, engine) {
    for (const size of SIZES) {
        await page.setViewportSize(size);
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.screenshot({ path: `${SHOTS}/3-${name}-${engine}-${size.width}-${colorScheme}.png`, animations: 'disabled' });
            expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
                `${name} at ${size.width}`).toBeLessThanOrEqual(0);
        }
    }
}

async function signedIn(page, world, engine, path) {
    const wall = world.walls[`shapes-${engine}`];
    await signIn(page, world.users[`shapes-${engine}`], `/walls/${wall.id}${path(wall)}`);
    await page.goto(`/walls/${wall.id}${path(wall)}`);
}

test('the inventory\'s button opens the hold, which turns, and closing gives the focus back', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[0]);
    await signedIn(page, world, browserName, () => '/inventory');
    const button = page.getByRole('button', { name: NAME });
    await expect(page.locator('.hi-group', { hasText: 'Shaped Crimp' })).toContainText('Shape of hold 1/2');
    await shots(page, 'inventory', browserName);
    await page.setViewportSize(SIZES[0]);
    await openViewer(page);
    const before = await drawn(page).screenshot();
    await page.locator('.hold-shape-stage').focus();
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ArrowLeft');
    await expect.poll(async () => (await drawn(page).screenshot()).equals(before)).toBe(false);
    await shots(page, 'viewer', browserName);
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    await expect(button).toBeFocused();

    await page.evaluate(() => { document.documentElement.style.fontSize = '200%'; });
    await page.setViewportSize(SIZES[0]);
    await openViewer(page);
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
    await page.screenshot({ path: `${SHOTS}/3-viewer-200-${browserName}.png`, animations: 'disabled' });
    await dialog(page).getByRole('button', { name: 'Close' }).click();
    await expect(dialog(page)).toHaveCount(0);
});

test('a boulder\'s list of hold products has the button', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[0]);
    await signedIn(page, world, browserName, wall => `/boulders/${wall.boulder}`);
    const products = page.locator('.boulder-hold-products');
    await openViewer(page, products.getByRole('button', { name: NAME }));
    await shots(page, 'boulder-viewer', browserName);
});

test('the wall editor shows the button at the hold of the set it belongs to', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[1]);
    await signedIn(page, world, browserName, () => '');
    await liveWall(page);
    await startEditing(page, '[data-hold]');
    const button = page.locator('.hold-product-picker').getByRole('button', { name: NAME });
    await expect(async () => {
        if (!await button.isVisible()) {
            await page.locator('.editing svg.hold-overlay > [data-hold]').first().dispatchEvent('click');
        }

        await expect(button).toBeVisible({ timeout: 2000 });
    }).toPass({ timeout: 20000 });
    await openViewer(page, button);
    await shots(page, 'editor-viewer', browserName);
    await page.setViewportSize(SIZES[1]);
    await dialog(page).getByRole('button', { name: 'Close' }).click();
    await expect(dialog(page)).toHaveCount(0);
});

test('an administrator turns the waiting shape and takes it over', async ({ page, world, browserName }) => {
    await page.setViewportSize(SIZES[0]);
    await signIn(page, world.users.tara, '/administration/hold-products');
    await page.goto('/administration/hold-products');
    const change = page.locator('.hold-shape-changes li', { hasText: `Formwerk ${browserName}` });
    await expect(change).toContainText(`New 3D shape from Hold shapes ${browserName}`);
    await change.scrollIntoViewIfNeeded();
    await shots(page, 'admin', browserName);
    await page.setViewportSize(SIZES[1]);
    await openViewer(page, change.getByRole('button', { name: /^Turn the 3D shape/ }));
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    await change.getByRole('button', { name: /^Take over/ }).click();
    await expect(change).toHaveCount(0);
});
