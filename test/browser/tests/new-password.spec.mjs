// A new password ends the person's sessions in every browser but the one that set it, on live pages: that one gets a new
// cookie by a page load of its own, and another browser's open page leaves at its next click.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const PASSWORD = 'a-password-for-the-test';

// Repeated until the page has left: what is typed before the page is interactive is lost.
async function saveNewPassword(page) {
    const saved = () => new URL(page.url()).searchParams.get('saved') === 'password';
    const section = page.locator('#password-section');
    await expect(async () => {
        if (saved()) {
            return;
        }
        // Opened again when the page goes live: that closes a section opened before.
        if (!await section.evaluate(details => details.open)) {
            await section.locator('> summary').click({ timeout: 1000 });
        }
        const current = page.locator('#login-current-password');
        if (await current.count()) {
            await current.fill(PASSWORD, { timeout: 1000 });
        }
        await page.locator('#login-username').fill('new-password-test', { timeout: 1000 });
        await page.locator('#login-password').fill(PASSWORD, { timeout: 1000 });
        await page.locator('#login-password-confirm').fill(PASSWORD, { timeout: 1000 });
        await page.locator('#password-section .btn-primary').click({ timeout: 1000 });
        await page.waitForURL(saved, { timeout: 5000 });
    }).toPass({ timeout: 40000 });
}

test('the browser that sets a new password stays signed in, another one does not', async ({ page, browser, baseURL, world }) => {
    const elsewhere = await browser.newContext({ baseURL });
    try {
        const other = await elsewhere.newPage();
        await signIn(other, world.users.uma, '/profile?tab=account');
        const button = other.locator('#sign-out-everywhere').getByRole('button', { name: 'Sign out everywhere' });
        await expect(button).toBeVisible();

        await signIn(page, world.users.uma, '/profile?tab=account');
        await saveNewPassword(page);

        await expect(page.locator('#password-section')).toContainText('Password saved. Your other browsers are signed out.');
        await page.goto('/profile?tab=account');
        await expect(page.locator('#sign-out-everywhere')).toBeVisible();
        await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', /^u-/);

        await clickUntil(button, () =>
            expect(other.locator('meta[name="bw-partition"]')).toHaveAttribute('content', 'anon', { timeout: 2000 }));
        await other.goto('/profile?tab=account');
        await expect(other.locator('#sign-out-everywhere')).toHaveCount(0);
    } finally {
        await elsewhere.close();
    }
});

test.describe('while the browser asks for something else', () => {
    // The renewal is held back below, and a request the service worker makes cannot be.
    test.use({ serviceWorkers: 'block' });

    test('the browser that sets a new password stays signed in', async ({ page, context, world }) => {
        await signIn(page, world.users.uma, '/profile?tab=account');
        const tab = await context.newPage();
        await tab.goto('/about');

        // The sessions have ended and the page is on its way to its new cookie: now a second tab asks with the old one.
        const seen = [];
        await page.route(/\/account\/renew-session/, async route => {
            const answer = tab.waitForResponse(/\/alive$/);
            await tab.evaluate(() => fetch('/alive', { cache: 'no-store' }).then(r => r.text()));
            const set = (await (await answer).headersArray()).filter(h => h.name.toLowerCase() === 'set-cookie').map(h => h.value.split('=')[0]);
            seen.push({ set, kept: (await context.cookies()).some(c => c.name === '.AspNetCore.Cookies') });
            await route.continue();
        });
        await saveNewPassword(page);

        expect(seen).toEqual([{ set: [], kept: true }]);
        await expect(page.locator('#password-section')).toContainText('Password saved. Your other browsers are signed out.');
        await page.goto('/profile?tab=account');
        await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', /^u-/);
    });
});
