// Tapping "V Scale" in a boulder's edit form changes what is shown, not what is saved: 6A used to be saved as V2, which
// alone is read as 5+. On a phone, saved and opened again each time.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.use({ viewport: { width: 390, height: 844 } });
test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));
test.afterEach(({ page }) => leaveEditors(page));

const grade = page => page.locator('select.grade-select');

async function open(page, wallId, boulderId) {
    await page.goto(`/walls/${wallId}/boulders/${boulderId}/revise`);
    await expect(grade(page)).toBeVisible();
}

async function scale(page, name) {
    await clickUntil(page.locator('.scale-btn', { hasText: name }),
        () => expect(page.locator('.scale-btn.active')).toHaveText(name, { timeout: 1500 }));
}

async function save(page, boulderId) {
    const button = page.locator('.btn-submit');
    // While a selected hold sits on a panel not looked at yet, Save first shows that panel ("Check 3 selected ... first").
    for (let i = 0; i < 3 && /^Check/.test((await button.textContent()).trim()); i++) {
        await button.click();
        await expect(button).toHaveText(/Save Revision/);
    }
    await button.click();
    await expect(page).toHaveURL(new RegExp(`/boulders/${boulderId}$`));
}

test('6A shown as V2 stays 6A, and a picked V3 is saved as V3', async ({ page, world }) => {
    const mp = world.multiPanel;
    await signIn(page, world.users.pia);
    await open(page, mp.wallId, mp.boulder);
    await scale(page, 'V Scale'); // the page answers taps from here on
    await scale(page, 'Font');
    await grade(page).selectOption('6A');
    await save(page, mp.boulder);

    await open(page, mp.wallId, mp.boulder);
    await expect(grade(page)).toHaveValue('6A');
    await scale(page, 'V Scale');
    await expect(grade(page)).toHaveValue('V2');
    await save(page, mp.boulder);

    await open(page, mp.wallId, mp.boulder);
    await expect(grade(page)).toHaveValue('6A');
    await scale(page, 'V Scale');
    await grade(page).selectOption('V3');
    await save(page, mp.boulder);

    await open(page, mp.wallId, mp.boulder);
    await expect(page.locator('.scale-btn.active')).toHaveText('V Scale');
    await expect(grade(page)).toHaveValue('V3');
    await scale(page, 'Font');
    await expect(grade(page)).toHaveValue('6A+');
    await grade(page).selectOption('6B'); // as seeded, for the other specs
    await save(page, mp.boulder);
});
