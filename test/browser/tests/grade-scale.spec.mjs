// Tapping "V Scale" in a boulder's edit form changes what is shown, not what is saved: 6A used to be saved as V2, which
// alone is read as 5+. On a phone, saved and opened again each time.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.use({ viewport: { width: 390, height: 844 } });
// A page left right after a save keeps the saved form as unsaved, and the notice about it then lies over Save on a phone.
test.skip(({ browserName }) => browserName === 'webkit', 'the notice about a kept edit after a clean save lies over Save');
test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));
// Also after a test that failed halfway: grade-picker.spec.mjs expects this boulder's 6B.
test.afterEach(async ({ page, world }) => {
    try {
        await putBack(page, world);
    } finally {
        await leaveEditors(page);
    }
});

const grade = page => page.locator('select.grade-select');
const laps = page => page.locator('.lap-picker select');
const shownLaps = page => laps(page).evaluateAll(all => all.map(s => s.value));

/** The shared boulder as seeded, 6B and no circuit, by a request as the offline queue sends it; its holds stay. */
async function putBack(page, world) {
    const client = { 'X-Blocwerk-Client': '1' };
    const { token } = await (await page.request.get('/api/offline/antiforgery', { headers: client })).json();
    const response = await page.request.post(`/api/offline/boulders/${world.multiPanel.boulder}`, {
        headers: { ...client, 'X-Blocwerk-Antiforgery': token },
        data: { queuedForUserId: world.users.pia.id, grade: '6B', lapGrades: [], holds: null }
    });
    expect(response.status(), await response.text()).toBe(200);
}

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
    // Not left before the form is gone: until then the page would keep the saved form as an unsaved edit.
    await expect(page.locator('[data-bw-keep-key]')).toHaveCount(0);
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
});

test('a circuit only looked at in the V scale keeps its lap grades, and a picked V3 is saved as V3', async ({ page, world }) => {
    const mp = world.multiPanel;
    await signIn(page, world.users.pia);
    await open(page, mp.wallId, mp.boulder);
    await scale(page, 'V Scale'); // the page answers taps from here on
    await scale(page, 'Font');
    await page.locator('.lap-grades-switch input').check();
    await page.getByRole('button', { name: 'Add a lap' }).click();
    await expect(laps(page)).toHaveCount(2);
    await laps(page).first().selectOption('6A');
    await laps(page).last().selectOption('6C');
    await save(page, mp.boulder);

    await open(page, mp.wallId, mp.boulder);
    await expect.poll(() => shownLaps(page)).toEqual(['6A', '6C']);
    await scale(page, 'V Scale');
    await expect(grade(page)).toHaveValue('V4-');
    await expect.poll(() => shownLaps(page)).toEqual(['V2', 'V5']);
    await save(page, mp.boulder);

    await open(page, mp.wallId, mp.boulder);
    await expect(page.locator('.scale-btn.active')).toHaveText('Font');
    await expect(grade(page)).toHaveValue('6B');
    await expect.poll(() => shownLaps(page)).toEqual(['6A', '6C']);
    await scale(page, 'V Scale');
    await laps(page).first().selectOption('V3');
    await save(page, mp.boulder);

    await open(page, mp.wallId, mp.boulder);
    await expect.poll(() => shownLaps(page)).toEqual(['6A+', '6C']);
});
