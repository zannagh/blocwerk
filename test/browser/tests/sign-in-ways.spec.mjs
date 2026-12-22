// Every way in from the sign-in page: a password, a password with a code, a password reset by mail, and a provider's
// button (as far as the provider's own page). SeedSignIn has a person for each test, browser and retry; its mail people
// came with a provider and have neither a username nor a password.
import { test, expect } from '../harness/fixtures.mjs';
import { totpCode } from '../harness/totp.mjs';

const FIRST = 'the-first-password';
const SECOND = 'the-second-password';
const REFUSED = 'Invalid username, e-mail or password.';

const mailPersonOf = info => `mail-${(info.project.name === 'webkit' ? 2 : 0) + Math.min(info.retry, 1)}@browser.test`;
const personOf = (info, which) => `way-${(info.project.name === 'webkit' ? 4 : 0) + (2 * which) + Math.min(info.retry, 1)}`;

async function enterPassword(page, name, password) {
    await page.goto('/oauth-select?returnUrl=%2Fprofile%3Ftab%3Daccount');
    await page.locator('#pw-username').fill(name);
    await page.locator('#pw-password').fill(password);
    await page.getByRole('button', { name: 'Sign in', exact: true }).click();
}

async function enterCode(page, code) {
    await expect(page).toHaveURL(/\/account\/totp/);
    await page.locator('#totp-code').fill(code);
    await page.getByRole('button', { name: 'Verify' }).click();
}

const signedIn = page => expect(page.locator('#sign-out-everywhere')).toBeVisible();

/** Switches two-factor on and returns its secret. */
async function switchCodeOn(page) {
    const card = page.locator('details', { hasText: 'Two-factor authentication' });
    const secret = card.locator('code');
    // Opened again when the page goes live: that closes a section opened before. The password is typed again with each
    // click: a try empties the field.
    await expect(async () => {
        if (!await card.evaluate(section => section.open)) {
            await card.locator('summary').click({ timeout: 2000 });
        }
        await page.locator('#totp-password').fill(FIRST, { timeout: 1000 });
        await card.getByRole('button', { name: 'Enable 2FA' }).click({ timeout: 1000 });
        await expect(secret).toBeVisible({ timeout: 2000 });
    }).toPass({ timeout: 40000 });
    const text = await secret.textContent();
    await page.locator('#totp-confirm').fill(totpCode(text));
    await card.getByRole('button', { name: 'Confirm & enable' }).click();
    await expect(card.locator('summary')).toContainText('all set');
    return text;
}

async function changePassword(page, name, code) {
    await page.locator('#password-section > summary').click();
    await page.locator('#login-current-password').fill(FIRST);
    await page.locator('#login-totp').fill(code);
    await page.locator('#login-username').fill(name);
    await page.locator('#login-password').fill(SECOND);
    await page.locator('#login-password-confirm').fill(SECOND);
    await page.locator('#password-section .btn-primary').click();
    await page.waitForURL(url => url.searchParams.get('saved') === 'password');
}

test('a password signs in, a wrong code gets another try, and a new password starts a waiting sign-in again', async ({ page, browser, baseURL }, info) => {
    test.setTimeout(120000);
    const name = personOf(info, 0);
    await enterPassword(page, name, 'not-the-password');
    await expect(page.getByRole('alert')).toHaveText(REFUSED);
    await enterPassword(page, name, FIRST);
    await signedIn(page);
    const secret = await switchCodeOn(page);

    const elsewhere = await browser.newContext({ baseURL });
    const later = await browser.newContext({ baseURL });
    try {
        const other = await elsewhere.newPage();
        await enterPassword(other, name, FIRST);
        await enterCode(other, '12');
        await expect(other.getByRole('alert')).toHaveText("That code didn't work. Please try again.");
        await enterCode(other, totpCode(secret));
        await signedIn(other);

        // Waits for its code while the password changes in the first browser.
        const waiting = await later.newPage();
        await enterPassword(waiting, name, FIRST);
        await expect(waiting).toHaveURL(/\/account\/totp/);
        await changePassword(page, name, totpCode(secret));
        await signedIn(page);
        await enterCode(waiting, totpCode(secret, 1));
        await expect(waiting.getByRole('alert')).toContainText('Your sign-in was not finished.');
        await expect(waiting.getByRole('alert')).toContainText('use the new one');

        await enterPassword(waiting, name, SECOND);
        await enterCode(waiting, totpCode(secret, 1));
        await signedIn(waiting);
    } finally {
        await elsewhere.close();
        await later.close();
    }
});

async function resetPassword(page, email) {
    await page.goto(`/reset-password?email=${encodeURIComponent(email)}`);
    const done = () => new URL(page.url()).pathname === '/oauth-select';
    // Repeated until the page has left: what is typed before the page is interactive is lost.
    await expect(async () => {
        if (done()) {
            return;
        }
        await page.locator('#rp-code').fill('246810', { timeout: 1000 });
        await page.locator('#rp-password').fill(SECOND, { timeout: 1000 });
        await page.getByRole('button', { name: 'Reset password' }).click({ timeout: 1000 });
        await page.waitForURL(done, { timeout: 5000 });
    }).toPass({ timeout: 40000 });
    await expect(page.getByRole('status').filter({ hasText: 'Your password was reset.' })).toBeVisible();
}

test('a password reset by mail signs in with the new password only', async ({ page }, info) => {
    const name = personOf(info, 1);
    await resetPassword(page, `${name}@browser.test`);

    await enterPassword(page, name, FIRST);
    await expect(page.getByRole('alert')).toHaveText(REFUSED);
    await enterPassword(page, name, SECOND);
    await signedIn(page);
});

test('an account without a username resets its password by mail and signs in with its address', async ({ page }, info) => {
    const email = mailPersonOf(info);
    await resetPassword(page, email);

    await enterPassword(page, email, FIRST);
    await expect(page.getByRole('alert')).toHaveText(REFUSED);
    await enterPassword(page, email.toUpperCase(), SECOND);
    await signedIn(page);
    await page.locator('#password-section > summary').click();
    await expect(page.locator('#password-section')).toContainText('You sign in with it and your confirmed e-mail address.');
});

test.describe('without the service worker', () => {
    // A page it controls sends the form through the worker, which page.route never sees (apple-link.spec.mjs).
    test.use({ serviceWorkers: 'block' });

    test('the Apple button leaves for Apple', async ({ page }) => {
        const seen = {};
        await page.route('**/account/external', async route => {
            const response = await route.fetch({ maxRedirects: 0 });
            Object.assign(seen, { status: response.status(), location: response.headers()['location'] });
            await route.fulfill({ status: 200, contentType: 'text/html', body: '<!doctype html><title>Left for Apple</title>' });
        });
        await page.goto('/oauth-select');
        await page.locator('button[name="provider"][value="apple"]').click();
        await expect(page).toHaveTitle('Left for Apple');
        expect(seen.status).toBe(302);
        expect(seen.location).toMatch(/^https:\/\/appleid\.apple\.com\/auth\/authorize\?/);
    });
});
