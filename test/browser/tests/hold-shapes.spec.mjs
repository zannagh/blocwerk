// A hold's 3D shape: the button in the inventory, on a boulder's page and in the wall editor, the viewer, and the
// administrator's queue. Each engine has its own wall (seed/SeedHoldShapes.cs).
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { liveWall } from '../harness/box.mjs';
import { startEditing } from '../harness/wall-wide.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 1280, height: 900 }];
const SHOTS = process.env.BW_SHOTS || '.out/shots';
const NAME = '3D shape of Shaped Crimp, 1/2';

// A service worker would answer for the routes that hold the file back or break it.
test.use({ serviceWorkers: 'block' });
test.afterEach(({ page }) => leaveEditors(page));

const FILE = /\/model\?v=/;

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

test('closing while it loads leaves no viewer behind, and a file that fails is said', async ({ page, world, browserName }) => {
    await page.addInitScript(() => {
        window.glContexts = 0;
        const get = HTMLCanvasElement.prototype.getContext;
        HTMLCanvasElement.prototype.getContext = function (type, ...rest) {
            window.glContexts += String(type).startsWith('webgl') ? 1 : 0;
            return get.call(this, type, ...rest);
        };
    });
    await signedIn(page, world, browserName, () => '/inventory');
    let release;
    const held = new Promise(resolve => { release = resolve; });
    await page.route(FILE, async route => {
        await held;
        await route.continue();
    });
    const button = page.getByRole('button', { name: NAME });
    const asked = page.waitForRequest(FILE);
    await clickUntil(button, () => expect(dialog(page)).toBeVisible({ timeout: 2000 }));
    await asked;
    await expect(dialog(page).getByRole('status')).toHaveText('Loading');
    await expect(dialog(page).getByRole('button', { name: 'Turn left' })).toBeDisabled();
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    const arrived = page.waitForResponse(FILE);
    release();
    await arrived;
    await page.waitForTimeout(1000);
    expect(await page.evaluate(() => window.glContexts)).toBe(0);

    await page.unroute(FILE);
    await page.route(FILE, route => route.fulfill({ status: 500 }));
    await clickUntil(button, () => expect(dialog(page)).toBeVisible({ timeout: 2000 }));
    await expect(dialog(page).getByRole('status')).toHaveText('The shape could not be shown.');
});

test('the turn buttons turn it', async ({ page, world, browserName }) => {
    await signedIn(page, world, browserName, () => '/inventory');
    await openViewer(page);
    const before = await drawn(page).screenshot();
    await dialog(page).getByRole('button', { name: 'Turn left' }).click();
    await expect.poll(async () => (await drawn(page).screenshot()).equals(before)).toBe(false);
});

test('someone with the share link sees the shape', async ({ page, world, browserName }) => {
    const wall = world.walls[`shapes-${browserName}`];
    await page.goto(`/walls/${wall.id}/shared/browser-shapes-${browserName}/inventory`);
    await openViewer(page);
});

async function setOpen(browser, world, engine, open) {
    const context = await browser.newContext();
    const page = await context.newPage();
    await signIn(page, world.users[`shapes-${engine}`], `/walls/${world.walls[`shapes-${engine}`].id}?view=settings`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    const make = page.getByRole('button', { name: 'Make this wall public…' });
    const unmake = page.getByRole('button', { name: 'Make this wall private' });
    await expect(make.or(unmake)).toBeVisible();
    if (open && await make.isVisible()) {
        const card = page.locator('.public-wall-card');
        await clickUntil(make, () => expect(card.getByRole('checkbox').first()).toBeVisible({ timeout: 1000 }));
        for (const box of await card.getByRole('checkbox').all()) {
            await box.check();
        }

        await page.getByRole('button', { name: 'Make this wall public', exact: true }).click();
        await expect(unmake).toBeVisible();
    } else if (!open && await unmake.isVisible()) {
        await clickUntil(unmake, () => expect(make).toBeVisible({ timeout: 1000 }));
    }

    await context.close();
}

test('a visitor of a public wall sees the shape', async ({ browser, page, world, browserName }) => {
    await setOpen(browser, world, browserName, true);
    try {
        await page.goto(`/walls/${world.walls[`shapes-${browserName}`].id}/inventory`);
        await openViewer(page);
    } finally {
        await setOpen(browser, world, browserName, false);
    }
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
    // The viewer first: once it opens the page is live, and the list is no longer exchanged under the pictures.
    await openViewer(page, change.getByRole('button', { name: /^Turn the 3D shape/ }));
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    await change.scrollIntoViewIfNeeded();
    await shots(page, 'admin', browserName);
    await change.getByRole('button', { name: /^Take over/ }).click();
    await expect(change).toHaveCount(0);
});
