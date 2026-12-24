// Setting a circuit on a phone, on Pam's Busy wall: three holds through the menu a tap opens, a grade for each of three
// laps, Publish. The boulder's page then offers the laps with their grades, and the wall's list shows the range.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone 13 Mini' });

// The form is usable once its circuit answers: a menu that opens proves it. Until then the page may draw the form anew,
// for a moment without any hold, so every try looks for the hold again. A menu that opened late is not tapped away.
async function chooseHold(page, nearest, role) {
    const menu = page.locator('.classify-root');
    await expect(async () => {
        if (!await menu.isVisible()) {
            await page.locator(`.photo-picker svg.hold-overlay [data-hold="${await nearest()}"]`).click({ timeout: 2000 });
        }
        await expect(menu).toBeVisible({ timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await menu.locator('.classify-text', { hasText: role }).click();
    await expect(menu).toHaveCount(0);
}

test('a circuit of three graded laps is published, and shows its laps and its range', async ({ page, world, baseURL }) => {
    const wall = world.walls.busy;
    // Consent answered up front, as a returning climber's is, so the banner does not cover the page's buttons.
    await page.context().addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]);
    await signIn(page, world.users.pam, `/walls/${wall.id}/boulders/create`);

    const publish = page.locator('button.btn-submit');
    await expect(publish).toHaveText('Publish (0 holds)');
    await expect(publish).toBeDisabled();

    // Three holds across the middle, by their place: their order on the page is any, and the photo's corner has a button.
    const holds = page.locator('.photo-picker svg.hold-overlay [data-hold]');
    await expect(holds).toHaveCount(70);
    const nearest = x => holds.evaluateAll((all, wanted) => {
        const off = e => { const b = e.getBBox(); return Math.hypot(b.x + (b.width / 2) - wanted, b.y + (b.height / 2) - 50); };
        return all.reduce((best, e) => off(e) < off(best) ? e : best).getAttribute('data-hold');
    }, x);
    for (const [x, role] of [[30, 'Start'], [50, 'Middle'], [70, 'Top']]) {
        await chooseHold(page, () => nearest(x), role);
    }

    await expect(publish).toHaveText('Publish (3 holds)');

    await page.locator('.grade-picker').getByRole('button', { name: 'Font' }).click();
    await page.locator('.grade-picker .grade-select').selectOption('5');
    const laps = page.locator('.lap-grades-editor');
    await laps.getByRole('checkbox', { name: /Circuit/ }).check();
    await laps.getByLabel('2 laps').selectOption('6A');
    await laps.getByRole('button', { name: 'Add a lap' }).click();
    await laps.getByLabel('3 laps').selectOption('6B');

    const name = await page.locator('#bw-boulder-name').inputValue();
    await publish.click();

    await expect(page).toHaveURL(/\/boulders\/[0-9a-f-]{36}$/);
    const id = page.url().split('/').pop();
    await expect(page.locator('h1').first()).toHaveText(name);
    await expect(page.locator('.draft-badge')).toHaveCount(0);
    const options = page.locator(`#bw-laps-${id} option`);
    await expect(options.nth(0)).toHaveText('1 lap · 5');
    await expect(options.nth(1)).toHaveText('2 laps · 6A');
    await expect(options.nth(2)).toHaveText('3 laps · 6B');

    await page.goto(`/walls/${wall.id}?view=boulders&style=all`);
    await expect(page.locator(`.boulder-card[href*="${id}"] .boulder-grade`)).toHaveText('5–6B');
});
