// In the boulder editor a hold marked as a foothold is outlined orange, as on the boulder page: on a tiny hold (a foot
// chip) the outline is all that shows, and a blue one read as a hand hold.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

test('a hold marked as foot gets the orange outline', async ({ page, world }) => {
    const mp = world.multiPanel;
    await signIn(page, world.users.pia, `/walls/${mp.wallId}/boulders/${mp.boulder}/revise`);
    const picker = page.locator('.photo-picker .hold-overlay');
    const hand = picker.locator('[stroke="#2196F3"]').first();
    const foot = page.locator('.classify-wedge.wedge-foot');
    await clickUntil(hand, () => expect(foot).toBeVisible({ timeout: 1500 }));
    await expect(picker.locator('[stroke="#FF9800"]')).toHaveCount(0);
    // The label: a wedge is a clipped square, so its own middle is the dial's Cancel button.
    await foot.locator('.classify-label').click();
    await expect(picker.locator('[stroke="#FF9800"]')).toHaveCount(1);
});
