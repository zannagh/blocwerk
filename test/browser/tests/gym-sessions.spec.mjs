// Logging by grade in a gym belongs to a session there: a grade tapped without one asks first, the session's page has the
// grades too, and a session that is over can be added with the grade that was tapped. BW_PICTURES names a folder for
// pictures, light and dark.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

test.setTimeout(180000);

test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));

const button = (page, name) => page.getByRole('button', { name, exact: true });
const link = (page, name) => page.getByRole('link', { name, exact: true });
const dialog = page => page.getByRole('dialog');
const menuItem = (page, text) => page.locator('.training-dropdown .dropdown-item', { hasText: text });
const width = (page, px) => page.setViewportSize({ width: px, height: 844 });

async function openMenu(page) {
    await clickUntil(page.locator('.btn-add-training'), () => expect(menuItem(page, 'Log by grade')).toBeVisible({ timeout: 1000 }));
}

// Without what a run that broke off left open.
async function begin(page) {
    await openMenu(page);
    if (await menuItem(page, 'End session').isVisible()) {
        await menuItem(page, 'End session').click();
        await expect(page.locator('.bw-tabbar').getByText('Session')).toHaveCount(0);
    }
}

async function openGym(page, gym) {
    await page.goto(`/gyms/${gym.id}`);
    await clickUntil(page.getByText('Not in a section? Log by grade'), () => expect(button(page, '6B')).toBeVisible({ timeout: 1000 }));
}

async function pick(page, grade, shows) {
    await clickUntil(button(page, grade), () => expect(shows).toBeVisible({ timeout: 2000 }));
}

for (const px of [390, 1280]) {
    test(`climbing now: from the tapped grade to the ended session (${px})`, async ({ page, world }) => {
        const { gym } = world;
        const picture = pictures(page, px);
        await width(page, px);
        await signIn(page, world.users.finn, '/activity');
        await begin(page);
        await openGym(page, gym);
        await expect(page.getByText("You're in a session here.")).toHaveCount(0);

        await pick(page, '6B', dialog(page));
        await expect(dialog(page)).toContainText('Are you climbing now, or was it earlier?');
        await picture('gym-asks', { screen: true });
        await button(page, 'Cancel').click();
        await expect(dialog(page)).toHaveCount(0);
        await expect(button(page, 'Flash')).toHaveCount(0);

        await pick(page, '6B', dialog(page));
        await button(page, 'Climbing now').click();
        await expect(dialog(page)).toHaveCount(0);
        await expect(page.getByText("You're in a session here.")).toBeVisible();
        await expect(button(page, '6B')).toHaveAttribute('aria-pressed', 'true');
        await picture('gym-here', { screen: true });
        await button(page, 'Flash').click();
        await expect(page.locator('.grade-logged')).toContainText('Logged 6B · Flash');
        await picture('gym-logged', { screen: true });

        await link(page, 'Go to session').click();
        await expect(page).toHaveURL(/\/session$/);
        await expect(page.locator('.session-wall')).toHaveText(gym.name);
        await expect(page.locator('.summary-row')).toHaveCount(1);
        await button(page, '6C').click();
        await button(page, 'Send').click();
        await expect(page.locator('.summary-row')).toHaveCount(2);
        await picture('gym-session', { screen: true });
        await button(page, 'Undo').click();
        await expect(page.locator('.summary-row')).toHaveCount(1);

        await link(page, 'Go to gym').click();
        await expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}$`));
        await link(page, 'Go to session').click();
        await button(page, 'End session').click();

        // Shorter than ten minutes, so there is no activity to rate.
        await expect(page).toHaveURL(/\/activity$/);
    });
}

for (const px of [390, 1280]) {
    test(`earlier: the past session is in the gym and keeps the tapped grade (${px})`, async ({ page, world }) => {
        const { gym } = world;
        const picture = pictures(page, px);
        await width(page, px);
        await signIn(page, world.users.finn, '/activity');
        await begin(page);
        await openGym(page, gym);
        await pick(page, '6A+', dialog(page));
        await link(page, 'Log a past session').click();
        await expect(page.locator('.past-place')).toHaveText(gym.name);
        await expect(page.locator('#bw-past-start')).not.toHaveValue('');
        await picture('past-form', { screen: true });
        await page.locator('#bw-past-start').fill('2026-01-14T18:00');
        await button(page, 'Next').click();

        // From the gym with a grade: straight to logging, the grades open at the tapped one.
        await expect(page).toHaveURL(/\/session\/logging\?grade=/);
        await expect(button(page, '6A+')).toHaveAttribute('aria-pressed', 'true');
        await picture('past-climbs', { screen: true });
        await button(page, 'Send').click();
        await expect(button(page, 'Undo')).toBeVisible();
        await button(page, 'Finish logging').click();
        await expect(page).toHaveURL(/\/activity\/[0-9a-f-]+$/);
        await expect(page.getByText('Back to activities')).toBeVisible();
        await expect(page.locator('body')).toContainText('6A+');
    });
}

test('a session on a wall is named, and ended only by starting here', async ({ page, world }) => {
    const wide = 'Wide';
    await width(page, 390);
    await signIn(page, world.users.pia, '/activity');
    await begin(page);
    await openMenu(page);
    await menuItem(page, 'Start session').click();
    await page.locator('.wall-pick-item', { hasText: wide }).click();
    await page.waitForURL('**/walls/**');

    await openGym(page, world.gym);
    await pick(page, '6B', dialog(page));
    await expect(dialog(page)).toContainText(`You're in a session at ${wide}`);
    await pictures(page, 390)('gym-elsewhere', { screen: true });
    await button(page, 'End it and start here').click();
    await expect(page.getByText("You're in a session here.")).toBeVisible();

    await link(page, 'Go to session').click();
    await button(page, 'End session').click();
    await expect(page).toHaveURL(/\/activity$/);
});

for (const px of [390, 1280]) {
    test(`"Start session" offers the gym somebody climbed in, and opens it (${px})`, async ({ page, world }) => {
        const { gym } = world;
        const picture = pictures(page, px);
        await width(page, px);
        await signIn(page, world.users.pia, '/activity');
        await begin(page);
        await openGym(page, gym);
        await pick(page, '6B', dialog(page));
        await button(page, 'Climbing now').click();
        await button(page, 'Send').click();
        await expect(page.locator('.grade-logged')).toContainText('Logged 6B');

        await page.goto('/activity');
        await begin(page);
        await openMenu(page);
        await menuItem(page, 'Start session').click();
        await expect(dialog(page)).toContainText('Where are you climbing?');
        await expect(dialog(page)).toContainText('Your walls');
        await expect(dialog(page).getByRole('button', { name: 'Wide' })).toBeVisible();
        await expect(dialog(page)).toContainText('Gyms you climb in');
        await expect(link(page, 'All gyms →')).toHaveAttribute('href', '/gyms');
        await picture('start-session', { screen: true });
        await dialog(page).getByRole('button', { name: gym.name }).click();

        await expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}$`));
        await expect(page.getByText("You're in a session here.")).toBeVisible();
        await link(page, 'Go to session').click();
        await button(page, 'End session').click();
        await expect(page).toHaveURL(/\/activity$/);
    });
}
