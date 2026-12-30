// Buttons that only the live page can answer show that they are not ready before it is there, in the same place and size.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { registerKiosk } from '../harness/kiosk.mjs';
import { openFirstHtml, goLive, holdAt } from '../harness/going-live.mjs';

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

// The words of the live page first, for half a second; "Connecting…" only when it is not there by then. The same for the look.
async function expectConnectingOnlyLater(page, form, title) {
    const ready = form.getByText(title, { exact: true });
    const connecting = form.getByText('Connecting…', { exact: true });
    const strength = () => form.locator('.grade-pad-grade').first().evaluate(grade => getComputedStyle(grade).opacity);
    await expect(form.locator('.grade-pad-grid')).toHaveAccessibleName('Connecting…');
    await holdAt(page, 100);
    await expect(ready).toBeVisible();
    await expect(connecting).toBeHidden();
    expect(await strength()).toBe('1');
    await holdAt(page, 600);
    await expect(connecting).toBeVisible();
    await expect(ready).toBeHidden();
    expect(await strength()).toBe('0.6');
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
        await expectConnectingOnlyLater(page, pad, 'Which grade did you climb?');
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
        await expect(pad.locator('.grade-pad-grid')).toHaveAccessibleName('Grades');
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
    await expectConnectingOnlyLater(page, form, 'Grade');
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
        [`/gyms/${world.gym.id}/manage-sections`, '.section-add-form input', 1],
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

// Where each control stands on the page, by its place in the order; folded ones have no box.
const places = page => page.locator('.until-live').evaluateAll(groups => groups.flatMap(group =>
    Array.from(group.querySelectorAll('button, input, select, textarea')).filter(e => e.getClientRects().length > 0).map(e => {
        const box = e.getBoundingClientRect();
        return [e.id || e.textContent.trim(), Math.round(box.left), Math.round(box.top + window.scrollY), Math.round(box.width), Math.round(box.height)].join(' ');
    })));

test('what is typed, picked or ended only on the live page is off before it, and nothing moves', async ({ page, world }) => {
    test.setTimeout(120000);
    await startByGrade(page, world.users.hugo);
    const urls = ['/session', '/session/past', '/gyms/suggest', `/gyms/${world.gym.id}/settings`, '/walls/create', '/profile', '/training/pullups', '/training/hangboard'];
    for (const url of urls) {
        await openFirstHtml(page, url);
        const controls = page.locator('.until-live').locator('button, input, select, textarea');
        await expect(controls.first(), url).toBeDisabled();
        await expect(page.locator('.until-live').first(), url).toHaveAccessibleName('Connecting…');
        const enabled = page.locator('.until-live').locator('button:enabled, input:enabled, select:enabled, textarea:enabled');
        await expect(enabled, url).toHaveCount(0);
        const before = await places(page);

        await goLive(page);
        await expect(enabled.filter({ visible: true }).first(), url).toBeVisible();
        await expect.poll(() => places(page), url).toEqual(before);
    }
});

// What is switched off sits in a group of its own. A style rule that goes by the parent or the neighbour does not see past
// it, so: with the group taken out, every element stands where it stood.
test('the group around what is switched off moves nothing', async ({ page, world }) => {
    test.setTimeout(180000);
    await startByGrade(page, world.users.hugo);
    const compare = `/walls/${world.walls.compare.id}/boulders/0b1d0000-0000-4000-8000-00000000f402`;
    const urls = ['/session', '/session/past', '/gyms/suggest', `/gyms/${world.gym.id}/settings`, '/walls/create', '/profile', '/profile?tab=app',
        '/training/pullups', '/training/hangboard', `/gyms/${world.gym.id}/sections/${world.gym.sections.Slab}`,
        `/gyms/${world.gym.id}/boulders/${world.gym.boulders.climbed}`, '/activity', compare];
    for (const url of urls) {
        if (url === compare) {
            await signIn(page, world.users.noor, '/walls');
        }
        await openFirstHtml(page, url);
        await goLive(page);
        await expect(page.locator('.until-live').first(), url).toBeAttached();
        await page.waitForTimeout(500);
        for (const [width, height] of [[390, 844], [844, 390], [1280, 844]]) {
            await page.setViewportSize({ width, height });
            const moved = await page.evaluate(() => {
                const all = Array.from(document.querySelectorAll('.content *:not(.until-live)'));
                const at = () => all.map(e => { const r = e.getBoundingClientRect(); return [r.left, r.top + scrollY, r.width, r.height].map(Math.round).join(' '); });
                const groups = Array.from(document.querySelectorAll('.until-live'));
                const before = at();
                const back = groups.map(group => {
                    const [parent, next, children] = [group.parentNode, group.nextSibling, Array.from(group.childNodes)];
                    group.replaceWith(...children);
                    return () => { group.append(...children); parent.insertBefore(group, next); };
                });
                const after = at();
                back.reverse().forEach(put => put());
                return all.flatMap((e, i) => before[i] === after[i] ? [] : [`${e.tagName}.${e.className}: ${before[i]} -> ${after[i]}`]).slice(0, 5);
            });
            expect(moved, `${url} at ${width}`).toEqual([]);
        }
    }
});

test('today\'s project of a running session stands below the attempts on a phone, and is off until the page is live', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const { alpha } = world.walls;
    await signIn(page, world.users.carol, `/walls/${alpha.id}/boulders/${alpha.boulder}`);
    const project = page.locator('.session-project-btn');
    const log = page.locator('.attempt-section .attempt-btn.try');
    await expect(log).toBeEnabled();
    if (!await project.isVisible()) {
        await log.click();
    }
    await expect(project).toBeVisible({ timeout: 20000 });
    await openFirstHtml(page, `/walls/${alpha.id}/boulders/${alpha.boulder}`);
    await expect(project).toBeDisabled();
    const top = async locator => (await locator.boundingBox()).y;
    expect(await top(project)).toBeGreaterThan(await top(page.locator('.attempt-section')));
    await goLive(page);
    await expect(project).toBeEnabled();
    expect(await top(project)).toBeGreaterThan(await top(page.locator('.attempt-section')));
});

// The socket is there some milliseconds before the live page is: a tap in between reached nobody.
test('End session between the connection and the live page is off, and one tap ends it once it is on', async ({ page, world }) => {
    await startByGrade(page, world.users.hugo);
    await page.addInitScript(() => {
        window.__early = [];
        document.addEventListener('DOMContentLoaded', () => window.blocwerkConnection.subscribe(status => {
            const end = document.querySelector('.session-end');
            if (status === 'connected' && end) {
                window.__early.push(end.matches(':disabled'));
                end.click();
            }
        }));
    });
    await openFirstHtml(page, '/session');
    await goLive(page);
    const end = page.locator('.session-end');
    await expect(end).toBeEnabled();
    expect(await page.evaluate(() => window.__early[0])).toBe(true);
    await end.click();
    await expect(end).toHaveCount(0);
});
