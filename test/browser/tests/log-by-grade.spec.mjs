// Logging by grade at 375 px, on no wall: from the Activity menu to a live session with the grade pad, and a session
// added afterwards whose times are the browser's own zone.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone 13 Mini', timezoneId: 'Europe/Berlin' });

const item = (page, text) => page.locator('.training-dropdown .dropdown-item', { hasText: text });
const button = (page, name) => page.getByRole('button', { name, exact: true });

async function openMenu(page, world) {
    await signIn(page, world.users.pia, '/activity');
    await clickUntil(page.locator('.btn-add-training'), () => expect(item(page, 'Log by grade')).toBeVisible({ timeout: 1000 }));
}

async function log(page, grade, how) {
    await button(page, grade).click();
    await button(page, how).click();
    await expect(page.locator('.grade-logged')).toContainText(`Logged ${grade} · ${how}`);
}

test('climbing now: a session in no place, logged, taken back and ended', async ({ page, world }) => {
    await openMenu(page, world);
    if (await item(page, 'End session').isVisible()) {
        await item(page, 'End session').click();
        await openMenu(page, world);
    }
    await item(page, 'Log by grade').click();
    await button(page, 'Climbing now').click();
    await expect(page).toHaveURL(/\/session$/);

    await button(page, 'Font').click();
    await log(page, '6B', 'Flash');
    await log(page, '7A', 'Send');
    await expect(page.locator('.summary-row')).toHaveCount(2);
    await button(page, 'Undo').click();
    await expect(page.locator('.summary-row')).toHaveCount(1);

    await button(page, 'V').click();
    await expect(page.locator('.summary-name')).toHaveText('V4-');
    await button(page, 'Font').click();
    await expect(page.locator('.summary-name')).toHaveText('6B');
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);

    await button(page, 'End session').click();
    await expect(page).toHaveURL(/\/activity$/);
});

test('afterwards: the session keeps the hours that were picked, and its climbs', async ({ page, world }) => {
    await openMenu(page, world);
    await item(page, 'Log a past session').click();
    await expect(page.locator('#bw-past-start')).not.toHaveValue('');
    await page.locator('#bw-past-start').fill('2026-01-14T18:00');
    await button(page, '2 h').click();
    await button(page, 'Next').click();
    await page.locator('.past-choice', { hasText: 'Grades only' }).click();

    await expect(page.locator('.past-banner')).toContainText('18:00');
    await expect(page.locator('.past-banner')).toContainText('20:00');
    await expect(page.locator('.past-banner time').first()).toHaveAttribute('datetime', /^2026-01-14T17:00:00/);
    await button(page, 'Font').click();
    await log(page, '6C', 'Attempt');
    await button(page, 'Done').click();
    await expect(page).toHaveURL(/\/activity\/[0-9a-f-]+$/);
});
