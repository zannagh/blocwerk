// What a boulder felt like: a climber who logged it is asked, their vote shows as a dispute without a name, and the
// setter moves the grade.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

test('a climber votes, and the setter moves the grade', async ({ page, browser, world, baseURL }) => {
    const alpha = world.walls.alpha;
    const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
    await signIn(page, world.users.carol, boulder);
    const ask = page.locator('.vote-ask');
    const change = page.locator('.vote-said').getByRole('button', { name: 'Change' });
    await expect(ask.or(change)).toBeVisible();
    if (await change.isVisible()) {
        await clickUntil(change, () => expect(ask).toBeVisible({ timeout: 1000 }));
    }

    // The browsers and a retry share one world: another grade than the last run left.
    const grade = await page.locator('.grade-badge', { hasText: '7A' }).count() ? '7B' : '7A';
    await expect(async () => {
        await ask.locator('select').selectOption(grade, { timeout: 1000 });
        await expect(page.locator('.vote-said')).toContainText(`Your vote: ${grade}`, { timeout: 2000 });
    }).toPass();
    await expect(page.getByRole('button', { name: `Make it ${grade}` }).or(page.getByRole('button', { name: `Move to ${grade}` }))).toHaveCount(0);

    const setter = await browser.newContext({ baseURL });
    try {
        const theirs = await setter.newPage();
        await signIn(theirs, world.users.alice, boulder);
        await expect(theirs.locator('.grade-dispute, .vote-column').first()).toBeVisible();
        await expect(theirs.locator('.grade-dispute')).not.toContainText('Carol');
        const move = theirs.getByRole('button', { name: new RegExp(`^(Make it|Move to) ${grade}$`) });
        await clickUntil(move, () => expect(theirs.locator('.grade-badge')).toHaveText(grade, { timeout: 1500 }));
        await expect(theirs.locator('.grade-dispute')).toHaveCount(0);
    } finally {
        await setter.close();
    }

    await expect(page.locator('.grade-dispute')).toHaveCount(0);
});
