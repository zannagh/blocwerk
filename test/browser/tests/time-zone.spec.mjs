// The browser tells the server its time zone, and the profile shows it. A tablet on the wall never reports one: it stands
// where the wall is, not where the person lives.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ timezoneId: 'America/New_York' });

test('a visit stores the time zone of the person\'s own browser', async ({ page, world }) => {
    await signIn(page, world.users.carol, '/');
    const zone = page.locator('.profile-time-zone');
    await expect(async () => {
        await page.goto('/profile?tab=app');
        await expect(zone).toContainText('America/New York', { timeout: 2000 });
    }).toPass();
});
