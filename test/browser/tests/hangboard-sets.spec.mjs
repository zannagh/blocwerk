// Each hangboard set is saved when it is stopped (HangboardSets.cs): a reload goes on with the same session, and Finish and
// Discard end it.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { button, chips, hang, sessionKey } from '../harness/hangboard.mjs';
import { pictures } from '../harness/pictures.mjs';

const PAGE = '/training/hangboard';

test.afterEach(({ page }) => leaveEditors(page));

const edge = page => page.locator('.step-value').first();
const weight = page => page.locator('.step-value').last();

test('a reload between two sets loses none, and keeps the edge and weight', async ({ page, world }) => {
    await signIn(page, world.users.alice, PAGE);
    await expect(button(page, 'Start')).toBeEnabled();
    await page.getByTitle('−2 mm').click();
    await expect(edge(page)).toHaveText('18');
    await page.locator('.stepper').last().getByRole('button', { name: '+' }).click();
    await expect(weight(page)).toHaveText(/^2[.,]5$/);
    await hang(page);
    await expect(page.getByText('Saved. Discard removes it.')).toBeVisible();
    await expect.poll(() => sessionKey(page)).toMatch(/^[0-9a-f-]{36}$/);
    const key = sessionKey(page);
    const time = (await chips(page).textContent()).replace('Set 1: ', '');

    await page.reload();
    await expect(chips(page)).toHaveText([`1 set: ${time}`]);
    await expect(edge(page)).toHaveText('18');
    await expect(weight(page)).toHaveText(/^2[.,]5$/);

    await hang(page);
    await expect(page.getByText('Saved. Discard removes them.')).toBeVisible();
    await expect(chips(page)).toHaveText([/^1 set: /, /^Set 2: /]);
    expect(sessionKey(page)).toBe(key);

    // Finished: the address no longer names it, so a reload starts fresh.
    await button(page, 'Finish (2 sets)').click();
    await expect(page.getByText('Session Complete')).toBeVisible();
    await expect(page.locator('.finish-detail')).toContainText('18 mm edge');
    await expect.poll(() => sessionKey(page)).toBeNull();
    await page.reload();
    await expect(button(page, 'Start')).toBeEnabled();
    await expect(chips(page)).toHaveCount(0);
    await expect(edge(page)).toHaveText('20');

    // The day under Activity says the time as the total of both sets.
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/activity');
    await page.locator('button.grid-cell:not(.intensity-0)').last().click();
    const row = page.locator('.day-summary .summary-row').filter({ hasText: '18 mm edge' }).first();
    await expect(row).toContainText(/2 sets, \d+ s in all \+2[.,]5 kg/);
    await pictures(page, 390)('hangboard-day');
});

test('Discard asks, and then deletes the saved sets', async ({ page, world }) => {
    const width = 390;
    await page.setViewportSize({ width, height: 844 });
    const picture = pictures(page, width);
    await signIn(page, world.users.alice, PAGE);
    await button(page, 'OK').click(); // the cookie notice, which would lie over the question
    await hang(page);
    await expect(page.getByText('Saved. Discard removes it.')).toBeVisible();
    await hang(page);
    await hang(page);
    await expect(page.getByText('Saved. Discard removes them.')).toBeVisible();
    await expect.poll(() => sessionKey(page)).not.toBeNull();
    const address = page.url();
    await picture('hangboard-saved', { screen: true });

    await button(page, 'Discard').click();
    await expect(page.getByText('Delete 3 saved sets?')).toBeVisible();
    // The whole question is on the screen, above the tab bar, without the person scrolling.
    await expect.poll(() => button(page, 'Cancel').evaluate(e => {
        const box = e.closest('.confirm-action').getBoundingClientRect();
        const bars = document.querySelector('.bw-tabbar').getBoundingClientRect().top;
        return box.top >= 0 && box.bottom <= bars;
    })).toBe(true);
    await picture('hangboard-discard', { screen: true });
    await button(page, 'Cancel').click();
    await expect(chips(page)).toHaveCount(3);

    await button(page, 'Discard').click();
    await page.getByRole('group', { name: 'Delete 3 saved sets?' }).getByRole('button', { name: 'Discard' }).click();
    await expect(chips(page)).toHaveCount(0);
    await expect.poll(() => sessionKey(page)).toBeNull();

    // Really gone: the old address finds nothing either.
    await page.goto(address);
    await expect(button(page, 'Start')).toBeEnabled();
    await expect(chips(page)).toHaveCount(0);
});

// Stop still waits for the address when Finish is through: the late answer must not put the finished session back.
test('Finish right after the first Stop leaves no session in the address', async ({ page, world, server }) => {
    await server.faults([{ path: '^/js/page-address.js', delay: 2500 }]);
    await signIn(page, world.users.alice, PAGE);
    const asked = page.waitForRequest(/page-address\.js/);
    const came = page.waitForResponse(/page-address\.js/);
    await hang(page);
    await asked;
    await button(page, 'Finish (1 set)').click();
    await expect(page.getByText('Session Complete')).toBeVisible();
    expect(sessionKey(page), 'the address is still on its way').toBeNull();
    await came;
    await page.waitForTimeout(1000);
    expect(sessionKey(page)).toBeNull();
});

for (const broken of ['', 'nonsense', '00000000-0000-0000-0000-000000000000', '3f2b8c1e-0000-4000-8000-000000000001']) {
    test(`an address with the session "${broken}" starts fresh and works`, async ({ page, world }) => {
        await signIn(page, world.users.alice, `${PAGE}?session=${broken}`);
        await expect(chips(page)).toHaveCount(0);
        await hang(page);
        await expect(page.getByText('Saved. Discard removes it.')).toBeVisible();
        await expect.poll(() => sessionKey(page)).not.toBe(broken);
    });
}
