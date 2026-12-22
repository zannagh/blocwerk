// A boulder's form can be typed into as soon as the page shows, before it is live. What was entered then has to be in the
// form of the live page, and count: on the screen, and in the boulder that is saved. What can't be kept (a clip, the
// styles) is off until then.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const nameOf = page => page.locator('[data-bw-carry="name-and-grade"] input').first();
const gradeOf = page => page.locator('.grade-select');
const ruleOf = page => page.locator('#boulder-custom-rule');
const noMatchOf = page => page.getByLabel('No match');
const loaded = page => expect(page.locator('[data-bw-carry="rules"][data-bw-carry-ready]')).toBeAttached({ timeout: 30000 });

async function enter(page, name) {
    await gradeOf(page).selectOption('7A');
    await ruleOf(page).fill('Without the arete');
    await noMatchOf(page).check();
    await nameOf(page).fill(name);
}

async function expectEntered(page, name) {
    await expect(nameOf(page)).toHaveValue(name);
    await expect(gradeOf(page)).toHaveValue('7A');
    await expect(ruleOf(page)).toHaveValue('Without the arete');
    await expect(noMatchOf(page)).toBeChecked();
}

test('a new boulder keeps what was entered before the page was live, and saves it', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/create`);
    await expect(page.locator('.until-live button').first()).toBeDisabled();
    await enter(page, 'Typed early');

    await goLive(page);
    await loaded(page);
    await expectEntered(page, 'Typed early');
    await expect(page.locator('.until-live button').first()).toBeEnabled();
    // Somebody in the middle of the name types on: same field, same place.
    await expect(nameOf(page)).toBeFocused();
    await page.keyboard.type(' and late');
    await page.keyboard.press('Tab');

    await page.getByRole('button', { name: 'Save as Draft' }).click();
    await expect(page).toHaveURL(/\/boulders\/[0-9a-f-]{36}$/);
    await expect(page.locator('h1')).toContainText('Typed early and late');
    await expect(page.locator('.content')).toContainText('Without the arete');
    // The finished HTML of the edit page shows what is stored; this page is held back from going live again.
    await page.goto(`${page.url()}/revise`);
    await expectEntered(page, 'Typed early and late');
});

test('a boulder being edited keeps what was entered before the page was live', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}/revise`);
    await enter(page, 'Renamed early');

    await goLive(page);
    await loaded(page);
    await expectEntered(page, 'Renamed early');
    // The server has it too: it counts as unsaved.
    await expect(page.locator('[data-bw-keep-payload*="Renamed early"]')).toBeAttached();
});

// The live fields are there, but the page still asks for a kept copy: nothing has been handed over yet.
async function goLiveHeld(page) {
    await page.evaluate(() => {
        const take = window.bwDeployDrafts.take;
        const released = new Promise(resolve => { window.__release = resolve; });
        window.bwDeployDrafts.take = async key => {
            await released;
            return take(key);
        };
    });
    await goLive(page);
    await expect(page.locator('.until-live button').first()).toBeEnabled();
}

test('nothing can be saved while the fields show what the page has not heard of yet', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/create`);
    await enter(page, 'Not saved too early');
    await goLiveHeld(page);
    const save = page.getByRole('button', { name: 'Save as Draft' });
    await expect(nameOf(page)).toHaveValue('Not saved too early');
    await expect(save).toBeDisabled();

    await page.evaluate(() => window.__release());
    await save.click();
    await expect(page).toHaveURL(/\/boulders\/[0-9a-f-]{36}$/);
    await expect(page.locator('h1')).toContainText('Not saved too early');
});

test('a grade the live list does not offer leaves the boulder its own', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/create`);
    await enter(page, 'Has a grade');
    await goLive(page);
    await page.getByRole('button', { name: 'Save as Draft' }).click();
    await expect(page).toHaveURL(/\/boulders\/[0-9a-f-]{36}$/);

    await openFirstHtml(page, `${page.url()}/revise`);
    await gradeOf(page).selectOption('6B');
    await goLiveHeld(page);
    await page.getByRole('button', { name: 'V Scale' }).click();
    await expect(gradeOf(page).locator('option', { hasText: /^VB$/ })).toBeAttached();
    const shown = await gradeOf(page).inputValue();
    expect(shown).toMatch(/^V/);

    await page.evaluate(() => window.__release());
    await loaded(page);
    // Whatever the script sent is on its way before this one.
    await ruleOf(page).fill('Sent after it');
    await expect(page.locator('#bw-boulder-form[data-bw-boulder-snapshot*="Sent after it"]')).toBeAttached();
    expect(await page.locator('#bw-boulder-form').evaluate(e => JSON.parse(e.dataset.bwBoulderSnapshot).grade)).toBe('7A');
    await expect(gradeOf(page)).toHaveValue(shown);
});

test('a clip can be added only once the page is live', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`);
    const clip = page.locator('input[id^="bw-beta-file"]').first();
    await expect(clip).toBeDisabled();
    await goLive(page);
    await expect(clip).toBeEnabled();
});
