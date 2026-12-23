// Pull-ups are saved set by set like hangs (hangboard-sets.spec.mjs): a reload goes on, Finish and Discard end it.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { button, sessionKey } from '../harness/hangboard.mjs';
import { pictures } from '../harness/pictures.mjs';

const PAGE = '/training/pullups';
const cards = page => page.locator('.set-card');

async function pull(page, reps) {
    await expect(button(page, 'Add Rep')).toBeEnabled();
    for (let i = 0; i < reps; i++) {
        await button(page, 'Add Rep').click();
        await expect(page.locator('.rep-count')).toHaveText(String(i + 1));
    }
    await button(page, /^Finish Set/).click();
}

test('a reload between two sets of pull-ups loses none, and Finish ends the session', async ({ page, world }) => {
    await signIn(page, world.users.alice, PAGE);
    await expect(button(page, 'Add Rep')).toBeEnabled();
    await page.locator('.stepper').getByRole('button', { name: '+' }).click();
    await expect(page.locator('.step-value')).toHaveText(/^2[.,]5$/);
    await pull(page, 3);
    await expect(page.getByText('Saved. Discard removes it.')).toBeVisible();
    await expect.poll(() => sessionKey(page)).toMatch(/^[0-9a-f-]{36}$/);

    await page.reload();
    await expect(cards(page)).toHaveText([/1 set\s*3 reps/]);
    await expect(page.locator('.step-value')).toHaveText(/^2[.,]5$/);
    await pull(page, 3);
    await expect(cards(page)).toHaveText([/1 set\s*3 reps/, /Set 2\s*3 reps/]);

    await button(page, 'Finish (2 sets, 6 reps)').click();
    await expect(page.getByText('Session Complete')).toBeVisible();
    await expect.poll(() => sessionKey(page)).toBeNull();
    await page.reload();
    await expect(button(page, 'Add Rep')).toBeEnabled();
    await expect(cards(page)).toHaveCount(0);

    // Its page says the total as a total: 6 reps, not 2 sets of 6.
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/activity?view=list');
    const all = page.locator('.section').filter({ has: page.getByRole('heading', { name: 'All activities' }) });
    await all.locator('.activity-row').first().click();
    const pullups = page.locator('.activity-detail .summary-row').filter({ hasText: 'reps' });
    await expect(pullups.first()).toHaveText(/2 sets, 6 reps in all\s*\+2[.,]5 kg/);
    await pictures(page, 390)('pullups-activity');
});

test('Discard asks, and then deletes the saved pull-ups', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const picture = pictures(page, 390);
    await signIn(page, world.users.alice, PAGE);
    await button(page, 'OK').click(); // the cookie notice, which would lie over the question
    await pull(page, 2);
    await pull(page, 1);
    await expect(page.getByText('Saved. Discard removes them.')).toBeVisible();
    await expect.poll(() => sessionKey(page)).not.toBeNull();
    const address = page.url();
    await button(page, 'Discard').click();
    await expect(page.getByText('Delete 2 saved sets?')).toBeVisible();
    await picture('pullups-discard', { screen: true });
    await page.getByRole('group', { name: 'Delete 2 saved sets?' }).getByRole('button', { name: 'Discard' }).click();
    await expect(cards(page)).toHaveCount(0);
    await expect.poll(() => sessionKey(page)).toBeNull();

    await page.goto(address);
    await expect(button(page, 'Add Rep')).toBeEnabled();
    await expect(cards(page)).toHaveCount(0);
});
