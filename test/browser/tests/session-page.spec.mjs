// The live session at 375 px: the first tab turns into Session, the boulder page offers it as today's project, the session
// page logs on it with the usual buttons, and ending it asks for two optional ratings.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone 13 Mini' });

const slot = testInfo => ['chromium', 'webkit', 'firefox'].indexOf(testInfo.project.name);
const firstTab = page => page.locator('.bw-tabbar .nav-item').first();
const shot = (page, name, testInfo) => page.screenshot({ path: `.out/shots/session-${name}-${testInfo.project.name}.png` });

// A click on the prerendered page before its circuit is interactive does nothing, and CI is slow enough to land there
// (the click came 8 ms after the circuit connected). Retried until the menu shows; the button toggles, so only while closed.
async function openMenu(page, item) {
    await expect(async () => {
        if (!(await item.isVisible())) {
            await page.locator('.btn-add-training').click();
        }
        await expect(item).toBeVisible({ timeout: 1000 });
    }).toPass();
}

async function startSession(page, world) {
    await signIn(page, world.users.pia, '/activity');
    const start = page.locator('.training-dropdown .dropdown-item', { hasText: 'Start session' });
    const end = page.locator('.training-dropdown .dropdown-item', { hasText: 'End session' });
    await openMenu(page, start.or(end));
    if (await end.isVisible()) {
        await end.click();
        await openMenu(page, start);
    }
    await start.click();
    await page.locator('.wall-pick-item', { hasText: 'Wide' }).click();
    await page.waitForURL('**/walls/**');
}

for (const scheme of ['light', 'dark']) {
    test(`a session from start to end (${scheme})`, async ({ page, world }, testInfo) => {
        await page.emulateMedia({ colorScheme: scheme });
        await startSession(page, world);
        await expect(firstTab(page)).toHaveAccessibleName('Session, active');

        await firstTab(page).click();
        await expect(page).toHaveURL(/\/session$/);
        await expect(page.locator('.session-duration')).toHaveText(/min/);
        await expect(page.locator('.session-set')).toHaveText('+ Set project for the day');
        await shot(page, `empty-${scheme}`, testInfo);

        await page.locator('.session-set').click();
        await page.waitForURL('**/walls/**');
        // The list opens on the browse landing; every boulder is one step further.
        await page.goto(`/walls/${world.walls.wide.id}?view=boulders&style=all`);
        await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
        await page.locator('.wall-carousel > .wall-page').nth(3).locator('.boulder-card', { hasText: `Logging boulder ${slot(testInfo)}` }).click();
        const project = page.locator('.session-project-btn');
        await expect(project).toHaveText("Today's project");
        await project.click();
        await expect(project).toHaveText("Today's project ✓");
        await project.scrollIntoViewIfNeeded();
        await shot(page, `boulder-${scheme}`, testInfo);

        await firstTab(page).click();
        await expect(page.locator('.session-project-name')).toHaveText(`Logging boulder ${slot(testInfo)}`);
        // The same climb within a minute is taken for a double tap, so each scheme logs its own kind.
        await page.locator(`[data-bw-action="attempt"][data-bw-type="${scheme === 'light' ? 'Attempt' : 'Send'}"]`).click();
        await expect(page.locator('.session-page .summary-row')).toHaveCount(1);
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        await shot(page, `project-${scheme}`, testInfo);

        await page.locator('.session-end').click();
        // Under ten minutes there is no history entry, so nothing to rate: straight to Activity.
        await expect(page).toHaveURL(/\/activity$/);
        await expect(firstTab(page)).toHaveText('Walls');
    });
}

test('a session ended on another device disappears without an error', async ({ page, context, world }) => {
    await startSession(page, world);
    await firstTab(page).click();
    await expect(page.locator('.session-end')).toBeVisible();

    const other = await context.newPage();
    await other.goto('/session');
    // The same race on the freshly loaded page: retried until it leaves for Activity.
    await expect(async () => {
        if (await other.locator('.session-end:enabled').isVisible()) {
            await other.locator('.session-end').click();
        }
        await expect(other).toHaveURL(/\/activity$/, { timeout: 1000 });
    }).toPass();

    await page.locator('.bw-tabbar .nav-item', { hasText: 'Profile' }).click();
    await expect(firstTab(page)).toHaveText('Walls');
    await expect(page.locator('#blazor-error-ui')).toBeHidden();
});
