// A new wall made, and its page left or the phone locked in the same moment: the next new wall starts empty. It came back
// with the first one's form and key, so what was typed over it opened the first wall instead of making a second.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { liveWall } from '../harness/box.mjs';

test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));
test.afterEach(({ page }) => leaveEditors(page));

const nameOf = page => page.getByPlaceholder('e.g. Garage Wall');
const notices = page => page.locator('.bw-deploy-notice');
const create = page => page.getByRole('button', { name: 'Create wall' });
const keptKeys = page => page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('bw-kept:')));
const hide = page => page.evaluate(() => window.dispatchEvent(new PageTransitionEvent('pagehide', { persisted: true })));

async function typed(page, name) {
    await page.goto('/walls/create');
    await expect(nameOf(page)).toBeEnabled();
    await nameOf(page).fill(name);
    await nameOf(page).press('Tab');
    const form = page.locator(`[data-bw-keep-payload*="${name}"]`);
    await expect(form).toBeAttached();
    return form.evaluate(e => [e.dataset.bwKeepKey, e.dataset.bwKeepPayload]);
}

/** Puts back the copy a page makes that is hidden before it hears that its wall was made; from another page. */
async function putBack(page, [key, payload]) {
    await page.goto('/walls');
    await page.evaluate(([k, value]) => localStorage.setItem(k, value),
        [`bw-kept:${key}`, JSON.stringify({ payload, reason: 'hidden', at: Date.now() })]);
}

// Tara has no wall of her own in the seed, so no other spec counts hers (as in small-look.spec.mjs).
test('the form of a wall that was made does not come back', async ({ page, world }) => {
    await signIn(page, world.users.tara, '/walls');
    const copy = await typed(page, 'Made and left');
    await Promise.all([
        page.waitForURL(/\/walls\/[0-9a-f-]{36}$/, { waitUntil: 'load' }),
        create(page).click(),
    ]);
    await liveWall(page);
    const first = page.url();
    await hide(page);
    expect(await keptKeys(page)).toEqual([]);

    await putBack(page, copy);
    await typed(page, 'The second wall');
    await expect(notices(page)).toHaveCount(0);
    await create(page).click();
    await expect(page).toHaveURL(/\/walls\/[0-9a-f-]{36}$/);
    expect(page.url()).not.toBe(first);
});

test('the form of a wall that was not made comes back', async ({ page, world }) => {
    await signIn(page, world.users.tara, '/walls');
    await putBack(page, await typed(page, 'Not made yet'));
    await page.goto('/walls/create');
    await expect(nameOf(page)).toHaveValue('Not made yet');
    await expect(notices(page)).toHaveText(/were restored/);
});
