// A page left, or a phone locked, right after Save must not keep the saved form as an unsaved edit: the next visit then said
// that unsaved changes were restored and that the boulder had changed since, by that very save.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';

test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));
test.afterEach(({ page }) => leaveEditors(page));

const notices = page => page.locator('.bw-deploy-notice');
const rule = page => page.locator('#boulder-custom-rule');
const loaded = page => expect(page.locator('[data-bw-carry="rules"][data-bw-carry-ready]')).toBeAttached({ timeout: 30000 });
const hide = page => page.evaluate(() => window.dispatchEvent(new PageTransitionEvent('pagehide', { persisted: true })));
const kept = page => page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('bw-kept:')));
const formOf = page => page.locator('[data-bw-keep-key]');

async function newBoulder(page, world, name) {
    await page.goto(`/walls/${world.walls.alpha.id}/boulders/create`);
    await loaded(page);
    await page.locator('[data-bw-carry="name-and-grade"] input').first().fill(name);
    await rule(page).fill('Without the arete');
    await expect(page.locator('[data-bw-keep-payload*="Without the arete"]')).toBeAttached();
}

/** The shared boulder without a rule, as seeded, by a request as the offline queue sends it; its holds stay. */
async function withoutRule(page, world) {
    const client = { 'X-Blocwerk-Client': '1' };
    const { token } = await (await page.request.get('/api/offline/antiforgery', { headers: client })).json();
    const response = await page.request.post(`/api/offline/boulders/${world.multiPanel.boulder}`, {
        headers: { ...client, 'X-Blocwerk-Antiforgery': token },
        data: { queuedForUserId: world.users.pia.id, customRule: '', holds: null }
    });
    expect(response.status(), await response.text()).toBe(200);
}

async function pressSave(page) {
    const button = page.locator('.btn-submit');
    // While a selected hold sits on a panel not looked at yet, Save first shows that panel ("Check 3 selected ... first").
    for (let i = 0; i < 3 && /^Check/.test((await button.textContent()).trim()); i++) {
        await button.click();
        await expect(button).toHaveText(/Save Revision/);
    }
    await button.click();
}

async function revise(page, url) {
    await page.goto(`${url}/revise`);
    await loaded(page);
}

async function editRule(page, text) {
    await rule(page).fill(text);
    await rule(page).press('Tab');
    await expect(page.locator(`[data-bw-keep-payload*="${text}"]`)).toBeAttached();
}

/**
 * Puts back the copy a page makes that is hidden before it hears that its save went through. From another page: the one
 * just left still forgets its copies when its form goes.
 */
async function putBack(page, [key, payload]) {
    await page.goto('/walls');
    await page.evaluate(([k, value]) => localStorage.setItem(k, value),
        [`bw-kept:${key}`, JSON.stringify({ payload, reason: 'hidden', at: Date.now() })]);
}

const copyOf = page => formOf(page).evaluate(e => [e.dataset.bwKeepKey, e.dataset.bwKeepPayload]);

test('a new boulder saved and left at once leaves nothing behind', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await newBoulder(page, world, 'Left at once');
    const copy = await copyOf(page);
    await page.getByRole('button', { name: 'Save as Draft' }).click();
    await expect(page).toHaveURL(/\/boulders\/[0-9a-f-]{36}$/);
    await hide(page);
    expect(await kept(page)).toEqual([]);

    await putBack(page, copy);
    await page.goto(`/walls/${world.walls.alpha.id}/boulders/create`);
    await loaded(page);
    await expect(rule(page)).toHaveValue('');
    await expect(notices(page)).toHaveCount(0);
});

test.describe('an edit of a boulder', () => {
    test.beforeEach(({ page, world }) => signIn(page, world.users.pia, '/walls'));
    test.afterEach(({ page, world }) => withoutRule(page, world));

    test('an edit saved and left at once is no unsaved edit', async ({ page, world }) => {
        const url = `/walls/${world.multiPanel.wallId}/boulders/${world.multiPanel.boulder}`;
        await revise(page, url);
        await editRule(page, 'Saved rule');
        const copy = await copyOf(page);
        await pressSave(page);
        await expect(page).toHaveURL(new RegExp(`${url}$`));
        await hide(page);
        expect(await kept(page)).toEqual([]);

        await putBack(page, copy);
        await revise(page, url);
        await expect(rule(page)).toHaveValue('Saved rule');
        await expect(notices(page)).toHaveCount(0);
    });

    test('an unsaved edit comes back, and says when the boulder changed since', async ({ page, world }) => {
        const url = `/walls/${world.multiPanel.wallId}/boulders/${world.multiPanel.boulder}`;
        await revise(page, url);
        await editRule(page, 'Not saved');
        const copy = await copyOf(page);
        await editRule(page, 'Saved by somebody else');
        await pressSave(page);
        await expect(page).toHaveURL(new RegExp(`${url}$`));

        await putBack(page, copy);
        await revise(page, url);
        await expect(rule(page)).toHaveValue('Not saved');
        await expect(notices(page).filter({ hasText: 'were restored' })).toHaveCount(1);
        await expect(notices(page).filter({ hasText: 'changed since' })).toHaveCount(1);
    });

    test('a save that fails keeps the form', async ({ page, world }) => {
        const url = `/walls/${world.multiPanel.wallId}/boulders/${world.multiPanel.boulder}`;
        await revise(page, url);
        // Longer than a rule may be: the field's own limit is taken away, so the server refuses it.
        await rule(page).evaluate(e => e.removeAttribute('maxlength'));
        await editRule(page, 'x'.repeat(5000));
        await pressSave(page);
        await expect(page.locator('.error-msg')).toBeVisible();
        await hide(page);
        expect(await kept(page)).toHaveLength(1);

        await revise(page, url);
        await expect(rule(page)).toHaveValue('x'.repeat(5000));
        await expect(notices(page)).toHaveText(/were restored/);
    });
});
