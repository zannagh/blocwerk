// What a boulder felt like: a climber who logged it is asked, their vote shows as a dispute without a name, and the
// setter moves the grade.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

// The browsers and a retry share one world: the vote may be there already, and another grade than the last run left is given.
async function vote(page, grade) {
    const ask = page.locator('.vote-ask');
    const change = page.locator('.vote-said').getByRole('button', { name: 'Change' });
    await expect(ask.or(change)).toBeVisible();
    if (await change.isVisible()) {
        await clickUntil(change, () => expect(ask).toBeVisible({ timeout: 1000 }));
    }

    // The list only chooses. A button sends the vote, so the arrow keys vote for nothing on their way.
    const send = ask.locator('.vote-send');
    await expect(async () => {
        await ask.locator('select').selectOption('');
        await ask.locator('select').selectOption(grade);
        await expect(send).toHaveText(`Vote ${grade}`, { timeout: 1000 });
    }).toPass();
    await expect(page.locator('.vote-said')).toHaveCount(0);
    await clickUntil(send, () => expect(page.locator('.vote-said')).toContainText(`Your vote: ${grade}`, { timeout: 2000 }));
}

test('a climber votes, and the setter moves the grade', async ({ page, browser, world, baseURL }) => {
    const alpha = world.walls.alpha;
    const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
    await signIn(page, world.users.carol, boulder);
    await expect(page.locator('.vote-ask, .vote-said').first()).toBeVisible();
    const grade = await page.locator('.grade-badge', { hasText: '7A' }).count() ? '7B' : '7A';
    await vote(page, grade);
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

test('on a share link, a member\'s votes are read again after what they do there', async ({ page, context, world }) => {
    const alpha = world.walls.alpha;
    const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
    await signIn(page, world.users.carol, `${boulder}/shared/${world.shareToken}`);
    await expect(page.locator('.vote-ask, .vote-said').first()).toBeVisible();
    const before = await page.locator('.vote-said').textContent({ timeout: 1000 }).catch(() => '');
    const grade = before.includes('5+') ? '5' : '5+';

    const own = await context.newPage();
    await own.goto(boulder);
    await vote(own, grade);
    await expect(page.locator('.vote-said')).not.toContainText(`Your vote: ${grade}`);

    // Marking a favourite reads the page again as a log does, and can be taken back.
    const favorite = page.locator('.boulder-marks .mark-favorite');
    await favorite.click();
    await expect(page.locator('.vote-said')).toContainText(`Your vote: ${grade}`);
    await favorite.click();
});
