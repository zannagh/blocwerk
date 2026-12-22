// The wall page says where a new wall's first 3D scan is, to members too; only admins get the reason and the button.
// Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const line = page => page.locator('.photo-status');

const states = {
    scanRuns: { text: 'The 3D scan of this wall is being processed', role: 'status', spins: true },
    scanModel: { text: 'Open the Blocwerk app to check it and confirm it.', role: 'status', spins: false },
    scanFailed: { text: 'could not be used yet: A photo could not be placed on the scan.', role: 'alert', spins: false },
};

for (const [name, state] of Object.entries(states)) {
    test(`the wall's admin sees the scan's line (${name})`, async ({ page, world }) => {
        await page.setViewportSize({ width: 375, height: 812 });
        await signIn(page, world.users.sina, `/walls/${world.walls[name].id}`);

        await expect(line(page)).toContainText(state.text);
        await expect(line(page)).toBeInViewport({ ratio: 1 });
        await expect(line(page)).toHaveAttribute('role', state.role);
        await expect(line(page).locator('.photo-status-spinner')).toHaveCount(state.spins ? 1 : 0);
        await expect(line(page).getByRole('button', { name: 'Retry' })).toHaveCount(name === 'scanFailed' ? 1 : 0);
        expect(await line(page).evaluate(e => e.scrollWidth <= e.clientWidth)).toBe(true);
        for (const [width, height] of [[375, 812], [1440, 900]]) {
            await page.setViewportSize({ width, height });
            for (const colorScheme of ['light', 'dark']) {
                await page.emulateMedia({ colorScheme });
                await page.screenshot({ path: `.out/shots/scan-line-${name}-${width}-${colorScheme}.png` });
            }
        }
    });
}

test('a member sees that the scan failed, without its reason and without a button', async ({ page, world }) => {
    await signIn(page, world.users.timo, `/walls/${world.walls.scanFailed.id}`);

    await expect(line(page)).toContainText('The 3D scan of this wall could not be used yet.');
    await expect(line(page)).not.toContainText('A photo');
    await expect(line(page).getByRole('button')).toHaveCount(0);
});

test('Retry says why it cannot start, and the line stays', async ({ page, world }) => {
    await signIn(page, world.users.sina, `/walls/${world.walls.scanFailed.id}`);
    // The page is live once its own content is; a click before that would be lost.
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached();

    await line(page).getByRole('button', { name: 'Retry' }).click();

    await expect(page.locator('.photo-status + .error-msg')).toBeVisible();
    await expect(line(page)).toContainText('could not be used yet');
});
