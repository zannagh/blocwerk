// What somebody who only looks at a wall sees: a share link's guest, a member, and the wall's admin while not editing. Oda's
// wall "Looked at" is drawn two ways: a member gets the panel viewer, the guest, who cannot list panels, the one photo in the
// editor's view. Run before and after a change to the editor and compare. BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 1280, height: 900 }];
const SHARE = 'browser-lookers-share-token';        // as seed/SeedLookers.cs has it

const NAMES = 'Show hold names (L)';
const HEAT = 'Show how often each area is used';
const ALL_HOLDS = 'Show all holds';
const EDIT = 'Edit wall';
const TOOLS = '.wall-phone, .wall-tools, .wall-tool, .bw-toolbar .tb-tool, .bw-toolbar .tb-command, .batch-bar';

const container = page => page.locator('.wall-photo-container');

/** The titles of the buttons on the photo and its bar, sorted: the view switches, and the admin's pencil. */
const switches = page => container(page).locator('button[title]:visible')
    .evaluateAll(buttons => buttons.map(b => b.title).sort());

async function picture(page, viewer, wall, size) {
    expect(page.viewportSize()).toEqual(size);
    if (!process.env.BW_PICTURES) {
        return;
    }

    const browser = test.info().project.name === 'chromium' ? '' : `-${test.info().project.name}`;
    // Not the note that comes and goes by itself; its words stay in the page for screen readers.
    await expect(page.locator('.bw-conn-label', { hasText: 'Offline mode available' })).toHaveCount(0, { timeout: 20000 });
    await page.waitForTimeout(400);
    await page.screenshot({ path: path.join(process.env.BW_PICTURES, `lookers-${viewer}-${wall}-${size.width}${browser}.png`) });
}

async function ready(page) {
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
}

const photoLoaded = page => expect
    .poll(() => container(page).locator('img.wall-photo').first().evaluate(i => i.complete && i.naturalWidth > 0))
    .toBe(true);

async function expectFits(page) {
    const wide = await page.evaluate(() => {
        const found = document.documentElement.scrollWidth > innerWidth ? ['the page'] : [];
        for (const css of ['.wall-photo-container', '.wall-photo-container .bw-toolbar', '.wall-photo-container .photo-viewport']) {
            const r = document.querySelector(css)?.getBoundingClientRect();
            if (r && (r.left < -0.5 || r.right > innerWidth + 0.5)) {
                found.push(css);
            }
        }

        return found;
    });
    expect(wide, 'wider than the window').toEqual([]);
}

async function openShare(page, wallId, token) {
    await page.goto(`/walls/${wallId}/shared/${token}`);
    await ready(page);
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', 'anon');
    await expect(page.locator('.bw-anon-notice')).toContainText('Viewing as guest.');
}

/** The one photo with the editor's view bar: names switch on and off, and one hold tells its own when tapped. */
async function expectOnePhoto(page) {
    const names = page.locator('.hold-overlay foreignObject');
    const toggle = page.getByTitle(NAMES);
    await expect(page.locator('.panel-viewer')).toHaveCount(0);
    await expect(page.locator('.bw-toolbar .hold-count')).toContainText('3H');
    await expect(page.locator('.bw-toolbar .option-hint')).toHaveText('Tap a hold to see its name.');
    await expect(names).toHaveCount(0);

    await clickUntil(toggle, () => expect(names).toHaveCount(3, { timeout: 1500 }));
    await expect(toggle).toHaveAttribute('aria-pressed', 'true');
    // Holds of one size are drawn in no fixed order.
    expect((await names.allTextContents()).map(name => name.trim()).sort()).toEqual(['Hold 1', 'Hold 2', 'Hold 3']);
    await toggle.click();
    await expect(names).toHaveCount(0);
    await expect(toggle).toHaveAttribute('aria-pressed', 'false');

    await page.locator('.hold-overlay circle[data-hold]').first().click();
    await expect(names).toHaveCount(1);
}

/** The panel viewer: no switch for names, and the usage layer goes on and off. */
async function expectPanels(page) {
    await expect(page.locator('.panel-viewer')).toBeVisible();
    await expect(page.locator('.bw-toolbar')).toHaveCount(0);
    const heat = page.getByTitle(HEAT);
    const legend = page.locator('.panel-viewer .heat-legend');
    await expect(legend).toHaveCount(0);
    await clickUntil(heat, () => expect(legend).toBeVisible({ timeout: 1500 }));
    await expect(heat).toHaveAttribute('aria-pressed', 'true');
    await heat.click();
    await expect(legend).toHaveCount(0);
}

for (const size of SIZES) {
    test.describe(`${size.width}x${size.height}`, () => {
        test.use({ viewport: size, colorScheme: 'light' });

        test('a share link\'s guest sees the one photo and may show the names', async ({ page, world }) => {
            test.setTimeout(120000);
            await openShare(page, world.walls.lookers.id, SHARE);
            await photoLoaded(page);
            expect(await switches(page)).toEqual([NAMES]);
            await expect(page.locator(TOOLS)).toHaveCount(0);
            await expectFits(page);
            await picture(page, 'guest', 'flat', size);

            await expectOnePhoto(page);
            await expectFits(page);
        });

        for (const [viewer, user, offered] of [
            ['member', 'piet', [ALL_HOLDS, HEAT]],
            ['admin', 'oda', [EDIT, ALL_HOLDS, HEAT]],
        ]) {
            test(`the ${viewer} who is not editing sees the panel viewer`, async ({ page, world }) => {
                test.setTimeout(120000);
                await signIn(page, world.users[user], `/walls/${world.walls.lookers.id}`);
                await ready(page);
                await photoLoaded(page);
                expect(await switches(page)).toEqual([...offered].sort());
                await expect(page.locator(TOOLS)).toHaveCount(0);
                await expectFits(page);
                await picture(page, viewer, 'panels', size);

                await expectPanels(page);
                await expectFits(page);
            });
        }
    });
}
