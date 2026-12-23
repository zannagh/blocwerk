// Profile → Account → "Apple Health": somebody without their phone can switch it off and delete what came from it.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';
import { cardEnds } from '../harness/card-ends.mjs';

const card = page => page.locator('#apple-health');
const end = async page => (await cardEnds(page)).find(c => c.card === 'Apple Health').space;
const live = page => expect(page.getByRole('button', { name: 'OK', exact: true })).toBeVisible();

test('ratings from Apple Health count after a yes, and it is all switched off on the web', async ({ page, world, browserName }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const picture = pictures(page, 390);
    await signIn(page, world.users[`health-${browserName}`], '/activity');
    await live(page);
    await page.getByRole('button', { name: 'OK', exact: true }).click(); // the cookie notice, which would lie over the question
    const effort = page.locator('.effort-statistics');
    await expect(effort).toContainText('1 of 3 rated. The others are left out. Only you see this.');
    await effort.scrollIntoViewIfNeeded();
    await picture('effort-question', { screen: true });
    await effort.getByRole('button', { name: 'Yes, count them' }).click();
    await expect(effort).toContainText('3 of 3 rated. Only you see this.');
    await expect(effort.getByRole('button', { name: 'Yes, count them' })).toHaveCount(0);
    await picture('effort-counted');

    await page.goto('/profile?tab=account');
    await expect(card(page)).toContainText('Its ratings count in your effort statistics since');
    await expect(card(page)).toContainText('2 activities use it.');
    await expect(card(page).getByRole('button', { name: "Don't count its ratings" })).toBeEnabled(); // the live page took over
    await card(page).scrollIntoViewIfNeeded();
    await picture('health-on', { screen: true });
    expect(await end(page)).toBe(16);
    await card(page).getByRole('button', { name: "Don't count its ratings" }).click();
    await expect(card(page)).not.toContainText('count in your effort statistics');

    const off = card(page).getByRole('button', { name: 'Switch off and delete' });
    await off.click();
    const question = card(page).getByRole('group', { name: 'Switch off Apple Health and delete what came from it?' });
    await expect(question).toBeVisible();
    await picture('health-question', { screen: true });
    expect(await end(page)).toBe(16);
    const widths = await question.getByRole('button').evaluateAll(all => all.map(b => Math.round(b.getBoundingClientRect().width)));
    expect(widths[1]).toBe(widths[0]);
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
