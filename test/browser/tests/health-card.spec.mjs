// Profile → Account → "Apple Health": somebody without their phone can switch it off and delete what came from it.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

const card = page => page.locator('#apple-health');
const live = page => expect(page.getByRole('button', { name: 'OK', exact: true })).toBeVisible();

test('Apple Health is switched off on the web, after a question', async ({ page, world, browserName }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const picture = pictures(page, 390);
    await signIn(page, world.users[`health-${browserName}`], '/profile?tab=account');
    await live(page);
    await page.getByRole('button', { name: 'OK', exact: true }).click(); // the cookie notice, which would lie over the question
    await expect(card(page)).toContainText('2 activities use it.');
    await card(page).scrollIntoViewIfNeeded();
    await picture('health-on', { screen: true });

    const off = card(page).getByRole('button', { name: 'Switch off and delete' });
    await off.click();
    const question = card(page).getByRole('group', { name: 'Switch off Apple Health and delete what came from it?' });
    await expect(question).toBeVisible();
    await picture('health-question', { screen: true });
    await question.getByRole('button', { name: 'Cancel' }).click();
    await expect(card(page)).toContainText('2 activities use it.');

    await off.click();
    await question.getByRole('button', { name: 'Switch off and delete' }).click();
    await expect(card(page).getByRole('status')).toContainText('Apple Health is off');
    await picture('health-off', { screen: true });

    // Ratings from Health went, the one given here stayed.
    await page.goto('/activity?view=list');
    const all = page.locator('.section').filter({ has: page.getByRole('heading', { name: 'All activities' }) });
    await expect(all.locator('.activity-row')).toHaveCount(3);
    await expect(all.locator('.activity-effort')).toHaveCount(1);
});

test('without Apple Health the card is not there', async ({ page, world }) => {
    await signIn(page, world.users.carol, '/profile?tab=account');
    await live(page);
    await expect(page.locator('#sign-out-everywhere')).toBeVisible();
    await expect(card(page)).toHaveCount(0);
});
