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
    await gradeOf(page).selectOption('6B');
    await ruleOf(page).fill('Without the arete');
    await noMatchOf(page).check();
    await nameOf(page).fill(name);
}

async function expectEntered(page, name) {
    await expect(nameOf(page)).toHaveValue(name);
    await expect(gradeOf(page)).toHaveValue('6B');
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
    await page.goto(`${page.url()}/revise`);
    await loaded(page);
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

test('a clip can be added only once the page is live', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`);
    const clip = page.locator('input[id^="bw-beta-file"]').first();
    await expect(clip).toBeDisabled();
    await goLive(page);
    await expect(clip).toBeEnabled();
});
