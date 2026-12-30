// "Tick climbs" under a workout from Apple Health that has a length and nothing ticked: the past session takes its day,
// start and length and asks only where; what is ticked there joins that same activity, and no second one appears.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

const sectionUrl = (gym, name) => `/gyms/${gym.id}/sections/${gym.sections[name]}`;

test('tick climbs: a Health workout gets its climbs, and stays the one activity', async ({ page, world, browserName }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    const picture = pictures(page, 390);
    await signIn(page, world.users[`tick-${browserName}`], '/activity?view=list');
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));

    // "All activities", not "Recent activities", which lists the same one again.
    const all = page.locator('.section').filter({ has: page.getByRole('heading', { name: 'All activities' }) });
    const rows = all.locator('a.activity-row');
    await expect(rows).toHaveCount(1);
    const href = await rows.getAttribute('href');
    await rows.click();
    await expect(page).toHaveURL(new RegExp(`${href}$`));
    const tickClimbs = page.getByRole('link', { name: 'Tick climbs', exact: true });
    await expect(tickClimbs).toBeVisible();
    await picture('tick-climbs-button', { screen: true });
    await tickClimbs.click();

    // Day, start and length are taken: the first question is where.
    await expect(page).toHaveURL(/\/session\/past\?activity=/);
    await expect(page.locator('.past-when')).toContainText('for 1 h 30 min');
    await expect(page.locator('#bw-past-start')).toHaveCount(0);
    await picture('tick-climbs-where', { screen: true });
    await page.getByRole('button', { name: /^Gym/ }).click();
    await page.locator('#bw-past-gym-search').fill('Sawmill');
    // The list of all gyms has the same button until the search's answer takes its place: a tap on that one is lost.
    await expect(page.locator('.past-section-title')).toHaveText(['Found']);
    await page.getByRole('button', { name: /^Old Sawmill/ }).click();
    await expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}$`));

    // One boulder of the Mushroom, set five days ago: it hung on that day.
    await page.goto(sectionUrl(gym, 'Mushroom'));
    const boulder = page.locator('a.section-boulder').first();
    const name = (await boulder.innerText()).split('\n')[0].trim();
    await boulder.click();
    await expect(page.getByText('Ticks go to')).toBeVisible();
    const saved = page.waitForResponse(r => r.url().includes('/api/offline/attempts') && r.request().method() === 'POST');
    await page.getByRole('button', { name: 'Send', exact: true }).click();
    expect((await saved).status()).toBe(200);

    await page.getByRole('link', { name: 'Logging a past session' }).click();
    await expect(page).toHaveURL(/\/session\/logging$/);
    await expect(page.locator('.past-ticked li')).toHaveCount(1);
    await page.getByRole('button', { name: 'Finish logging' }).click();

    // The same activity, now with the climb, and no "Tick climbs" any more.
    await expect(page).toHaveURL(new RegExp(`${href}$`));
    await expect(page.getByText(name, { exact: false }).first()).toBeVisible();
    await expect(tickClimbs).toHaveCount(0);
    await picture('tick-climbs-entry', { screen: true });
    await page.goto('/activity?view=list');
    await expect(rows).toHaveCount(1);
});
