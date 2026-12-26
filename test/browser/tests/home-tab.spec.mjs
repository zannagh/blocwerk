// Home sits in the middle of the bar for everybody. The page behind it saves the wall that is picked, and the tab leads
// there at once, without a reload.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { withoutSession } from '../harness/session.mjs';

test.use({ phone: 'iPhone 13 Mini' });

const tabs = page => page.locator('.bw-tabbar .nav-item');

test('the bar keeps its order, and a picked wall becomes Home', async ({ page, world }) => {
    await signIn(page, world.users.pia, '/session');
    await withoutSession(page);

    await expect(tabs(page)).toHaveText(['Browse', 'Activity', 'Home', 'Tools', 'Profile']);

    await page.goto('/home/choose');
    const wide = page.locator('.wall-pick-item', { hasText: 'Wide' });
    await clickUntil(wide, () => expect(page).toHaveURL(new RegExp(`/walls/${world.walls.wide.id}`), { timeout: 2000 }));
    await expect(tabs(page).nth(2)).toHaveAttribute('href', `/walls/${world.walls.wide.id}`);

    await tabs(page).filter({ hasText: 'Tools' }).click();
    await expect(page).toHaveURL(/\/tools$/);
    await tabs(page).nth(2).click();
    await expect(page).toHaveURL(new RegExp(`/walls/${world.walls.wide.id}$`));
    await expect(tabs(page).nth(2)).toHaveAttribute('aria-current', 'page');
});

test('a picked gym becomes Home', async ({ page, world }) => {
    const { gym } = world;
    await signIn(page, world.users.pia, '/session');
    await withoutSession(page);

    await page.goto('/home/choose');
    const pick = page.locator('.wall-pick-item', { hasText: gym.name });
    await clickUntil(pick, () => expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}$`), { timeout: 2000 }));
    await expect(tabs(page).nth(2)).toHaveAttribute('href', `/gyms/${gym.id}`);

    await tabs(page).filter({ hasText: 'Tools' }).click();
    await expect(page).toHaveURL(/\/tools$/);
    await tabs(page).nth(2).click();
    await expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}$`));
    await expect(tabs(page).nth(2)).toHaveAttribute('aria-current', 'page');
});
