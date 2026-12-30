// During a session Browse stays with its wall or gym: from another tab the boulder last looked at there, tapped again the
// wall's boulders or the gym's page. The other walls and gyms keep a link, and without a session Browse is as before.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { withoutSession } from '../harness/session.mjs';

test.use({ phone: 'iPhone 13 Mini' });
test.setTimeout(120000);

const tab = (page, name) => page.locator('.bw-tabbar .nav-item', { hasText: name });
const browse = page => tab(page, 'Browse');
const allWalls = page => page.getByRole('link', { name: '← All walls' });
const boulders = page => page.locator('.wall-carousel > .wall-page').nth(3);

/**
 * The page of the carousel on screen: 2 is the overview, 3 the boulders. Null until the page is live: before that its
 * start still puts the track where it began, over any move made here; `reported` is what the end of that start sets.
 */
const slide = page => page.evaluate(() => {
    const el = document.querySelector('.wall-carousel:not(.carousel-pending)');
    return el?._bwCarousel?.reported >= 0 ? window.wallCarousel.currentPage(el) : null;
});

async function begin(page, user, place) {
    await signIn(page, user, '/session');
    await withoutSession(page);
    await expect(browse(page)).toHaveAttribute('href', '/walls');
    await page.goto('/activity');
    const start = page.locator('.training-dropdown .dropdown-item', { hasText: 'Start session' });
    await clickUntil(page.locator('.btn-add-training'), () => expect(start).toBeVisible({ timeout: 1000 }));
    await start.click();
    await page.locator('.wall-pick-item', { hasText: place }).click();
    await page.waitForURL('**/walls/**');
}

async function end(page) {
    await tab(page, 'Session').click();
    await withoutSession(page);
    await expect(browse(page)).toHaveAttribute('href', '/walls');
}

test('on a wall: the last boulder, then the wall\'s boulders, and all walls by their link', async ({ page, world }) => {
    const wall = `/walls/${world.walls.wide.id}`;
    await begin(page, world.users.pia, 'Wide');
    await expect(browse(page)).toHaveAttribute('href', `${wall}?view=boulders`);
    await expect(browse(page)).toHaveAttribute('aria-current', 'page');

    // Nothing looked at yet: the boulders, also from another tab.
    await tab(page, 'Tools').click();
    await expect(page).toHaveURL(/\/tools$/);
    await browse(page).click();
    await expect(page).toHaveURL(new RegExp(`${wall}\\?view=boulders$`));
    await expect.poll(() => slide(page)).toBe(3);
    await expect(allWalls(page)).toBeVisible();
    await page.screenshot({ path: `.out/shots/session-browse-${test.info().project.name}.png` });

    await page.evaluate(to => window.Blazor.navigateTo(to), `${wall}?view=boulders&style=all`);
    await boulders(page).locator('.boulder-card').filter({ visible: true }).first().click();
    await expect(page).toHaveURL(new RegExp(`${wall}/boulders/[0-9a-f-]{36}`));
    const boulder = new URL(page.url()).pathname;
    await expect(browse(page)).toHaveAttribute('href', `${wall}?view=boulders`);

    await tab(page, 'Activity').click();
    await expect(page).toHaveURL(/\/activity$/);
    await expect(browse(page)).toHaveAttribute('href', boulder);
    await browse(page).click();
    await expect(page).toHaveURL(new RegExp(`${boulder}$`));
    await expect(browse(page)).toHaveAttribute('href', `${wall}?view=boulders`);
    await browse(page).click();
    await expect(page).toHaveURL(new RegExp(`${wall}\\?view=boulders$`));
    await expect.poll(() => slide(page)).toBe(3);

    // Moved to another page of the wall, a tap comes back to the boulders.
    await page.evaluate(() => window.wallCarousel.scrollToPage(document.querySelector('.wall-carousel'), 2, false));
    await expect(page).toHaveURL(new RegExp(`${wall}$`));
    await browse(page).click();
    await expect.poll(() => slide(page)).toBe(3);

    // Another wall, by the link; there is no such link on it, and Browse leads back.
    await allWalls(page).click();
    await expect(page).toHaveURL(/\/walls$/);
    await expect(browse(page)).toHaveAttribute('href', `${wall}?view=boulders`);

    await end(page);
    await browse(page).click();
    await expect(page).toHaveURL(/\/walls$/);
});

test('a last boulder that is archived meanwhile leads to the wall\'s boulders', async ({ page, context, world }) => {
    const { moved } = world.walls;
    const wall = `/walls/${moved.id}`;
    const boulder = `${wall}/boulders/${moved.boulder}`;
    await signIn(page, world.users.mona, boulder);
    const other = await context.newPage();
    await other.goto(boulder);
    const restore = other.locator('.bw-archived-notice').getByRole('button', { name: 'Restore from archive' });
    const archive = other.locator('.bw-moves-notice').getByRole('button', { name: 'Archive', exact: true });
    await expect(archive.or(restore)).toBeVisible();
    if (await restore.isVisible()) {
        await restore.click();          // a try that failed halfway left it there
    }

    await begin(page, world.users.mona, 'Moved');
    await page.evaluate(to => window.Blazor.navigateTo(to), boulder);
    await expect(page).toHaveURL(new RegExp(`${boulder}$`));
    await tab(page, 'Tools').click();
    await expect(browse(page)).toHaveAttribute('href', boulder);

    await other.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await archive.click();
    await expect(restore).toBeVisible();
    await tab(page, 'Activity').click();
    await expect(browse(page)).toHaveAttribute('href', `${wall}?view=boulders`);

    await restore.click();
    await expect(archive).toBeVisible();
    await tab(page, 'Tools').click();
    await expect(browse(page)).toHaveAttribute('href', boulder);
    await end(page);
});

test('in a gym: the last boulder there, then the gym\'s page with its link to the gyms', async ({ page, world }) => {
    const gym = `/gyms/${world.gym.id}`;
    const boulder = `${gym}/boulders/${world.gym.boulders.fresh}`;
    await signIn(page, world.users.finn, '/session');
    await withoutSession(page);
    await page.goto(gym);
    const grade = page.getByRole('button', { name: '6B', exact: true });
    await clickUntil(page.getByText('Not in a section? Log by grade'), () => expect(grade).toBeVisible({ timeout: 1000 }));
    await clickUntil(grade, () => expect(page.getByRole('dialog')).toBeVisible({ timeout: 2000 }));
    await page.getByRole('button', { name: 'Climbing now' }).click();
    await expect(page.getByText("You're in a session here")).toBeVisible();
    await expect(browse(page)).toHaveAttribute('href', gym);
    await expect(page.locator('.gym-map-head').getByRole('link', { name: 'Gyms', exact: true })).toBeVisible();

    await page.evaluate(to => window.Blazor.navigateTo(to), boulder);
    await expect(page).toHaveURL(new RegExp(`${boulder}$`));
    await tab(page, 'Tools').click();
    await expect(browse(page)).toHaveAttribute('href', boulder);
    await browse(page).click();
    await expect(page).toHaveURL(new RegExp(`${boulder}$`));
    await expect(browse(page)).toHaveAttribute('href', gym);
    await browse(page).click();
    await expect(page).toHaveURL(new RegExp(`${gym}$`));
    await end(page);
});
