// Profile → Account → "Sign in with Apple": Link Apple ID is the antiforgery POST to /account/link that the other
// providers' Link buttons make, and it leaves for Apple's authorize page with a round trip of its own. The harness runs
// web Sign in with Apple with a throwaway key; this spec reads the redirect to Apple instead of following it.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { appleServicesId } from '../harness/environment.mjs';

test('Link Apple ID posts the link form and goes to Apple for a fresh round trip', async ({ page, world }) => {
    await signIn(page, world.users.alice);
    // Routes do not see a redirect's follow-up, so the link POST itself is taken here: it reaches the app as sent, the
    // redirect is read instead of followed, and the browser gets a local page. Nothing goes to Apple.
    const seen = {};
    await page.route('**/account/link', async route => {
        seen.method = route.request().method();
        seen.form = new URLSearchParams(route.request().postData() || '');
        const response = await route.fetch({ maxRedirects: 0 });
        seen.status = response.status();
        seen.location = response.headers()['location'];
        await route.fulfill({ status: 200, contentType: 'text/html', body: '<!doctype html><title>Left for Apple</title>' });
    });

    await page.goto('/profile?tab=account');
    const card = page.locator('#apple-section');
    const link = card.getByRole('button', { name: 'Link Apple ID' });
    // The prerendered page turns interactive under the click, which can close the section again: open it until it stays.
    await expect(async () => {
        if (!(await link.isVisible())) {
            await card.locator('summary').click();
        }

        await expect(link).toBeVisible({ timeout: 2000 });
    }).toPass({ timeout: 30000 });
    await link.click();
    await expect(page).toHaveTitle('Left for Apple');

    expect(seen.method).toBe('POST');
    expect(seen.form.get('provider')).toBe('apple');
    expect(seen.form.get('__RequestVerificationToken')).toBeTruthy();
    expect(seen.status).toBe(302);
    const url = new URL(seen.location);
    expect(`${url.origin}${url.pathname}`).toBe('https://appleid.apple.com/auth/authorize');
    expect(url.searchParams.get('client_id')).toBe(appleServicesId);
    expect(url.searchParams.get('response_mode')).toBe('form_post');
    expect(url.searchParams.get('redirect_uri')).toMatch(/\/oauth-callback\/apple$/);
    expect(url.searchParams.get('state')).toBeTruthy();
    expect(url.searchParams.get('nonce')).toMatch(/^[0-9a-f]{64}$/);
});
