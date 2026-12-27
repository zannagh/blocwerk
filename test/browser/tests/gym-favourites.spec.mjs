// A person's star on a gym, and the filter they left on its map: kept for them, shown to nobody else.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { forgetFilter } from '../harness/gym-filter.mjs';

async function open(page, user, url) {
    await signIn(page, user, url);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
}

const star = page => page.getByRole('button', { name: /^Favourite: / }).first();
const favourites = page => page.getByRole('heading', { name: 'Favourites', exact: true });

test('a star on the gym page stays, lists the gym first, and is nobody else\'s', async ({ page, browser, world }) => {
    const gym = world.mapGyms.floors;
    await open(page, world.users.finn, `/gyms/${gym.id}`);
    await expect(star(page)).toHaveAttribute('aria-pressed', 'false');
    await clickUntil(star(page), () => expect(star(page)).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));

    await page.reload();
    await expect(star(page)).toHaveAttribute('aria-pressed', 'true');
    await page.goto('/gyms');
    await expect(favourites(page)).toBeVisible();
    await expect(page.locator('.gym-list').getByText('Old Sawmill').first()).toBeVisible();

    const other = await browser.newContext();
    const second = await other.newPage();
    await open(second, world.users.tilda, `/gyms/${gym.id}`);
    await expect(star(second)).toHaveAttribute('aria-pressed', 'false');
    await second.goto('/gyms');
    await expect(favourites(second)).toHaveCount(0);
    await other.close();

    await page.goto(`/gyms/${gym.id}`);
    await clickUntil(star(page), () => expect(star(page)).toHaveAttribute('aria-pressed', 'false', { timeout: 1000 }));
    await page.goto('/gyms');
    await expect(favourites(page)).toHaveCount(0);
});

test('the filter left on a gym\'s map is there on the next visit, and clearing it forgets it', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await open(page, world.users.finn, `/gyms/${gym.id}`);
    await page.waitForSelector('.gym-map-sheet[data-at]');
    await forgetFilter(page);
    const filter = page.locator('.gym-map-filter');
    await expect(filter).toHaveAttribute('aria-pressed', 'false');
    await filter.click();
    const red = page.getByRole('button', { name: 'Red', exact: true });
    await clickUntil(red, () => expect(red).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
    await page.getByRole('button', { name: 'Close the filter' }).click();

    await page.goto('/gyms');
    await page.goto(`/gyms/${gym.id}`);
    await expect(page.locator('.gym-map-filter')).toHaveAttribute('aria-pressed', 'true');

    // Pressed until it has taken: a click on the page before its circuit is live reaches no one (WebKit opens and closes one at the start).
    await page.waitForSelector('.gym-map-sheet[data-at]');
    await forgetFilter(page);
    await page.goto('/gyms');
    await page.goto(`/gyms/${gym.id}`);
    await expect(page.locator('.gym-map-filter')).toHaveAttribute('aria-pressed', 'false');
});
