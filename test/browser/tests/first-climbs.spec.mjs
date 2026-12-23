// Somebody's first climbs, without a wall and on a wide screen: the empty start page leads to logging by grade, the
// first week is a point in the chart, the year's months stand under their squares, and the entry shows a grade once.
import { test, expect, signIn, clickUntil, controlled } from '../harness/fixtures.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });

test('the first climbs are logged from the empty start page and show in the activity', async ({ page, world }) => {
    await signIn(page, world.users.dina, '/walls');
    await clickUntil(button(page, 'Log by grade'), () => expect(button(page, 'Climbing now')).toBeVisible({ timeout: 1000 }));
    await button(page, 'Climbing now').click();
    await button(page, 'Font').click();
    await button(page, '6B').click();
    await button(page, 'Flash').click();
    await expect(page.locator('.summary-row')).toHaveCount(1);
    await button(page, 'End session').click();
    await expect(page).toHaveURL(/\/activity$/);

    const dot = page.locator('.prog-chart-lone > span').first();
    await expect(dot).toBeVisible();
    // The newest week is at the right edge: the whole dot is inside the card, and not inside the drawing that would cut it.
    expect(await dot.evaluate(e => e.closest('svg') === null
        && e.getBoundingClientRect().right <= e.closest('.prog-chart-body').getBoundingClientRect().right)).toBe(true);
    await expect(page.getByText('No sends in this window yet.')).toHaveCount(0);

    // The year is drawn after the chart.
    await expect(page.locator('.contribution-grid .grid-column').last()).toBeVisible();
    await expect(page.locator('.month-labels').first()).toBeVisible();
    const [squares, months] = await page.evaluate(() => [
        document.querySelector('.contribution-grid .grid-column:last-child').getBoundingClientRect().right,
        document.querySelector('.month-labels').getBoundingClientRect().right
    ]);
    expect(Math.abs(squares - months)).toBeLessThan(2);

    await page.locator('.activity-row').first().click();
    await expect(page.locator('.summary-row .summary-name')).toHaveText('6B');
    await expect(page.locator('.summary-row .mini-grade')).toHaveCount(0);
});

test('an address that does not exist says so, and its status stays 404', async ({ page, world }) => {
    await signIn(page, world.users.dina, '/walls');
    // From the second visit on the service worker asks for the page itself, with other headers than the browser's.
    await controlled(page);
    const answer = await page.goto('/nothing-here');
    expect(answer.status()).toBe(404);
    expect(answer.fromServiceWorker()).toBe(true);
    await expect(page.getByRole('heading')).toHaveText('Page not found');
    await page.getByRole('link', { name: 'Back to Blocwerk' }).click();
    await expect(page).not.toHaveURL(/nothing-here/);

    const api = await page.request.get('/api/nothing-here', { failOnStatusCode: false });
    expect(api.status()).toBe(404);
    expect(await api.text()).toBe('');
});
