// The wall editor's toolbar sits where the profile says, also when the setting was changed in the same session: a
// circuit's HttpContext still carries the cookies from when the circuit started, so the editor must read the
// preference through the page on an interactive pass, not from the request.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));
// Only the old editor has a toolbar to place.
test.skip(!process.env.BW_OLD_EDITOR, 'only the old editor, BW_OLD_EDITOR=true');

test('a toolbar placement chosen on the profile is used by the editor without a reload', async ({ page, world }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    const wall = world.walls.alpha;
    await signIn(page, world.users.alice, '/profile');

    const card = page.locator('.profile-section-card', { has: page.getByRole('heading', { name: 'Names and usage buttons' }) });
    // A change on the prerendered page before its circuit is interactive goes nowhere: pick again until it is saved.
    const select = card.locator('select');
    await expect(async () => {
        await select.selectOption('topbar');
        await select.selectOption('sidebar');
        await expect.poll(() => page.evaluate(() => document.cookie), { timeout: 1500 }).toContain('blocwerk-toolbar-placement=sidebar');
    }).toPass({ timeout: 30000 });

    // An in-app navigation in the same circuit, not a reload.
    await page.evaluate(id => window.Blazor.navigateTo(`/walls/${id}`), wall.id);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));

    await expect(page.locator('.bw-toolbar')).toHaveClass(/placement-sidebar/);
});
