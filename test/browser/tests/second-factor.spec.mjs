// Two open pages of one person: the one from before two-factor was switched on cannot replace it.
import { test, expect } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';
import { unusedCode } from '../harness/totp.mjs';

// SeedSignIn has a person for each browser and retry.
const personOf = info => `way-${8 + (info.project.name === 'webkit' ? 2 : 0) + Math.min(info.retry, 1)}`;

const card = page => page.locator('details', { has: page.locator('summary', { hasText: 'Two-factor authentication' }) });

// Opened again when the page goes live: that closes a section opened before.
async function open(page) {
    if (!await card(page).evaluate(section => section.open)) {
        await card(page).locator('summary').click({ timeout: 2000 });
    }
}

// Typed again with each click: what is typed before the page is interactive is lost, and a try empties the field.
async function enable(page, done) {
    await expect(async () => {
        await open(page);
        await page.locator('#totp-password').fill('the-first-password', { timeout: 1000 });
        await card(page).getByRole('button', { name: 'Enable 2FA' }).click({ timeout: 1000 });
        await done();
    }).toPass({ timeout: 40000 });
}

// What is typed or pressed in the finished HTML would reach nobody.
async function offUntilLive(page) {
    await openFirstHtml(page, '/profile?tab=account');
    await open(page);
    const button = card(page).getByRole('button', { name: 'Enable 2FA' });
    await expect(button).toBeDisabled();
    await expect(page.locator('#totp-password')).toBeDisabled();
    await goLive(page);
    await expect(button).toBeEnabled();
    await expect(page.locator('#totp-password')).toBeEnabled();
}

test('a page from before two-factor was on says so, shows it, and changes nothing', async ({ page, context }, info) => {
    const name = personOf(info);
    const enter = async password => {
        await page.goto('/oauth-select?returnUrl=%2Fprofile%3Ftab%3Daccount');
        await page.locator('#pw-username').fill(name);
        await page.locator('#pw-password').fill(password);
        await page.getByRole('button', { name: 'Sign in', exact: true }).click();
    };
    await enter('the-first-password');
    // The other page needs the sign-in's cookie: opened before the answer is here, it lands on the sign-in page and stays.
    await expect(page).toHaveURL(/\/profile/);
    const early = await context.newPage();
    await offUntilLive(early);
    await early.close();
    const old = await context.newPage();
    await old.goto('/profile?tab=account');
    await expect(async () => {
        await open(old);
        await expect(card(old).getByRole('button', { name: 'Enable 2FA' })).toBeVisible({ timeout: 1000 });
    }).toPass();

    const secret = card(page).locator('code');
    await enable(page, () => expect(secret).toBeVisible({ timeout: 2000 }));
    const text = await secret.textContent();
    const first = await unusedCode(text);
    await page.locator('#totp-confirm').fill(first);
    await card(page).getByRole('button', { name: 'Confirm & enable' }).click();
    await expect(card(page).locator('summary')).toContainText('all set');

    await enable(old, () =>
        expect(card(old).locator('.field-error')).toContainText('Two-factor is already on', { timeout: 2000 }));
    await expect(card(old).locator('summary')).toContainText('all set');
    await expect(card(old).getByRole('button', { name: 'Disable 2FA' })).toBeVisible();

    // The first secret still counts: a sign-in elsewhere asks for its code, and for one that was not used before.
    await context.clearCookies();
    await enter('the-first-password');
    await expect(page).toHaveURL(/\/account\/totp/);
    await page.locator('#totp-code').fill(first);
    await page.getByRole('button', { name: 'Verify' }).click();
    await expect(page.getByRole('alert')).toHaveText("This code was already used. Wait for the next one. You didn't use it? Then set a new password.");
    await page.locator('#totp-code').fill(await unusedCode(text));
    await page.getByRole('button', { name: 'Verify' }).click();
    await expect(page.getByRole('status')).toContainText('Two-factor was switched on.');
    await page.getByRole('link', { name: 'Continue' }).click();
    await expect(page.locator('#sign-out-everywhere')).toBeVisible();
});
