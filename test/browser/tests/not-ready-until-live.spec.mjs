// Buttons that only the live page can answer show that they are not ready before it is there, in the same place and size.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { registerKiosk } from '../harness/kiosk.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

async function startByGrade(page, user) {
    await signIn(page, user, '/activity');
    const item = text => page.locator('.training-dropdown .dropdown-item', { hasText: text });
    await clickUntil(page.locator('.btn-add-training'), () => expect(item('Log by grade')).toBeVisible({ timeout: 1000 }));
    if (!await item('End session').isVisible()) {
        await item('Log by grade').click();
        await page.getByRole('button', { name: 'Climbing now', exact: true }).click();
        await expect(page).toHaveURL(/\/session$/);
    }
}

for (const place of ['session', 'gym']) {
    test(`the grade pad says it is not ready, and nothing moves when it is (${place})`, async ({ page, world }) => {
        test.setTimeout(60000);
        await startByGrade(page, world.users.hugo);
        await openFirstHtml(page, place === 'gym' ? `/gyms/${world.gym.id}` : '/session');
        const pad = page.locator('.grade-pad');
        // A gym with sections keeps the pad folded away.
        const unfold = () => page.evaluate(() => document.querySelector('.gym-log-more')?.setAttribute('open', ''));
        await unfold();
        await expect(pad).toContainText('Connecting…');
        await expect(pad.locator('button:enabled')).toHaveCount(0);
        const before = await pad.boundingBox();
        // The live page does not come: the page itself says so, and offers another try.
        await expect(page.locator('#bw-start-failed')).toBeVisible({ timeout: 20000 });

        await goLive(page);
        await expect(pad).toContainText('Which grade did you climb?');
        await expect(pad.locator('button:disabled')).toHaveCount(0);
        await unfold();
        const after = await pad.boundingBox();
        expect([after.width, after.height]).toEqual([before.width, before.height]);
        await pad.locator('.grade-pad-grade').first().click();
        await expect(pad).toContainText('How did it go?');
    });
}

test('a wall tablet nobody has signed in on: the log buttons wake with the page', async ({ page, world }) => {
    await registerKiosk(page, world.social.kioskToken);
    await openFirstHtml(page, `/walls/${world.social.wallId}/boulders/${world.social.live}`);
    const bar = page.locator('.attempt-section .attempt-buttons');
    await expect(bar).toHaveAccessibleName('Connecting…');
    await expect(bar.locator('button:disabled')).toHaveCount(3);
    const before = await bar.boundingBox();

    await goLive(page);
    await expect(bar.locator('button:enabled')).toHaveCount(3);
    await expect(bar).toHaveAccessibleName('Log this boulder');
    const after = await bar.boundingBox();
    expect([after.width, after.height]).toEqual([before.width, before.height]);
    await bar.locator('.send').click();
    await expect(page.getByText('Who sent it?')).toBeVisible();
});

test('the grade vote on the boulder of a gym wakes with the page', async ({ page, world }) => {
    await signIn(page, world.users.finn, '/walls');
    await openFirstHtml(page, `/gyms/${world.gym.id}/boulders/${world.gym.boulders.climbed}`);
    const votes = page.locator('.grade-votes');
    await expect(votes.locator('button, select').first()).toBeDisabled();
    await expect(votes.locator('button:enabled, select:enabled')).toHaveCount(0);

    await goLive(page);
    await expect(votes.locator('button:enabled, select:enabled').first()).toBeVisible();
    await expect(votes.locator('button:disabled, select:disabled')).toHaveCount(0);
});

test('logging at a specific time wakes with the page', async ({ page, world }) => {
    await signIn(page, world.users.carol, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`);
    const card = page.locator('.backdate-card');
    await expect(card.locator('button:disabled, input:disabled')).toHaveCount(4);

    await goLive(page);
    await expect(card.locator('button:enabled, input:enabled')).toHaveCount(4);
});

test('adding a boulder to a gym says it is not ready, and nothing moves when it is', async ({ page, world }) => {
    await signIn(page, world.users.hugo, '/walls');
    await openFirstHtml(page, `/gyms/${world.gym.id}/sections/${world.gym.sections.Slab}/add`);
    const form = page.locator('.boulder-form');
    const grade = form.locator('.grade-pad-grade').first();
    await expect(form).toContainText('Connecting…');
    await expect(form.locator('button:enabled, input:enabled')).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Add boulder', exact: true })).toBeDisabled();
    const before = [await form.boundingBox(), await grade.boundingBox()];

    await goLive(page);
    await expect(form).not.toContainText('Connecting…');
    await expect(form.locator('button:disabled, input:disabled')).toHaveCount(0);
    expect([await form.boundingBox(), await grade.boundingBox()]).toEqual(before);
    await grade.click();
    await expect(grade).toHaveAttribute('aria-pressed', 'true');
});

test('marking a boulder of a gym as gone wakes with the page', async ({ page, world }) => {
    await signIn(page, world.users.hugo, '/walls');
    await openFirstHtml(page, `/gyms/${world.gym.id}/boulders/${world.gym.boulders.fresh}`);
    const actions = page.locator('.boulder-actions');
    const gone = actions.getByRole('button', { name: "It's gone from the wall" });
    await expect(actions).toHaveAccessibleName('Connecting…');
    await expect(gone).toBeDisabled();
    const before = await gone.boundingBox();

    await goLive(page);
    await expect(gone).toBeEnabled();
    await expect(actions).toHaveAccessibleName('Change this boulder');
    expect(await gone.boundingBox()).toEqual(before);
    await gone.click();
    await expect(page.getByText('Is this boulder off the wall?')).toBeVisible();
    await page.getByRole('button', { name: 'Cancel', exact: true }).click();
});

test("what a gym's team changes on its pages wakes with them", async ({ page, world }) => {
    await signIn(page, world.users.hugo, '/walls');
    for (const [path, part, count] of [
        [`/gyms/${world.gym.id}`, '.section-add', 1],
        [`/gyms/${world.gym.id}/sections/${world.gym.sections.Slab}`, '.section-manage button, .section-manage input', 4],
        [`/gyms/${world.gym.id}/settings`, 'section[aria-labelledby="gym-climbers"] input', 1],
    ]) {
        await openFirstHtml(page, path);
        const parts = page.locator(part);
        await expect(parts).toHaveCount(count);
        await expect(parts.and(page.locator(':enabled'))).toHaveCount(0);

        // "Rename" stays off until there is another name.
        await goLive(page);
        await expect(parts.and(page.locator(':enabled'))).toHaveCount(count === 4 ? 3 : count);
    }
});
