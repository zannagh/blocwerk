// A hold of the boulder moved at an update: the notice's Archive works, the page then says how to bring it back, and the
// boulder comes back still marked. Pictures in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const moved = page => page.locator('.bw-moves-notice');
const archived = page => page.locator('.bw-archived-notice');

for (const width of [390, 1280]) {
    test(`a boulder whose hold moved goes to the archive and comes back, ${width} wide`, async ({ page, world }) => {
        const wall = world.walls.moved;
        await page.setViewportSize({ width, height: width < 600 ? 812 : 900 });
        await signIn(page, world.users.mona, `/walls/${wall.id}/boulders/${wall.boulder}`);
        await expect(moved(page).or(archived(page))).toBeVisible();
        if (await archived(page).isVisible()) {
            // A try that failed halfway left it in the archive.
            await archived(page).getByRole('button', { name: 'Restore from archive' }).click();
        }
        await expect(moved(page)).toContainText('A hold of this boulder moved a little.');
        await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});

        await moved(page).getByRole('button', { name: 'Archive', exact: true }).click();
        await expect(archived(page)).toContainText('This boulder is in the archive. It is still marked for review.');
        await expect(moved(page)).toHaveCount(0);
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.screenshot({ path: `.out/shots/moved-archived-${width}-${colorScheme}.png` });
        }

        await archived(page).getByRole('button', { name: 'Restore from archive' }).click();
        await expect(moved(page)).toContainText('A hold of this boulder moved a little.');
        await expect(archived(page)).toHaveCount(0);
    });
}
