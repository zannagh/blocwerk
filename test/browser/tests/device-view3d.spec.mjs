// The companion app's 3D view (Web: DeviceView3DController, Authentication: View3D/*). Theo links a device as the app
// does, asks for his wall Model's 3D status and a session, and a fresh browser with no cookies of his opens the URL:
// the token turns into the 3D view's own cookie (never the visitor link's), the 3D page shows the wall with no back
// link, every other page treats the browser as signed out (the cookie counts nowhere else, not even on Theo's other wall
// with a 3D model), and the same URL does not work twice. Theo and his walls are the spec's own (SeedView3D), so the
// device key it mints touches no other spec.
// Chromium only: the viewer cookie is Secure, which WebKit keeps only over https.
// Screenshots land in test/browser/.out/device-view3d-*.png.
import { createHash, randomBytes } from 'node:crypto';
import { test, expect, signIn } from '../harness/fixtures.mjs';

const PHONE = { width: 402, height: 874 };
const DESKTOP = { width: 1440, height: 900 };
const b64url = buf => buf.toString('base64').replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');

test.beforeEach(({ context, baseURL }) =>
    context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));

// The device link, as device-link.spec.mjs walks it: consent, then the code exchange for a device key.
async function deviceKey(page, user) {
    const verifier = b64url(randomBytes(32));
    const query = new URLSearchParams({
        state: b64url(randomBytes(32)),
        code_challenge: b64url(createHash('sha256').update(verifier).digest()),
        code_challenge_method: 'S256',
        device: 'Theo’s iPhone',
        redirect_uri: 'blocwerk-companion://auth',
    });
    await signIn(page, user, `/device-link?${query}`);
    let location = null;
    await page.route('**/device-link/confirm', async route => {
        const response = await route.fetch({ maxRedirects: 0 });
        location = response.headers()['location'] ?? null;
        await route.fulfill({ status: 200, contentType: 'text/html', body: '<p>back to the app</p>' });
    });
    await page.getByRole('button', { name: 'Link', exact: true }).click();
    await expect.poll(() => location).not.toBeNull();
    const code = new URL(location).searchParams.get('code');
    const exchange = await page.request.post('/api/device-link/token', {
        data: { code, code_verifier: verifier, device: 'Theo’s iPhone' },
    });
    expect(exchange.status()).toBe(200);
    return (await exchange.json()).token;
}

async function shoot(page, name) {
    for (const [size, viewport] of [['phone', PHONE], ['desktop', DESKTOP]]) {
        await page.setViewportSize(viewport);
        for (const scheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme: scheme });
            await page.waitForTimeout(400);
            await page.screenshot({ path: `.out/device-view3d-${name}-${size}-${scheme}.png` });
        }
    }
}

test('the app opens its 3D view in a cookie-less web view, for that wall only, once', async ({ page, browser, baseURL, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'the viewer cookie is Secure; WebKit keeps it only over https');
    const model = world.walls.model;
    const token = await deviceKey(page, world.users.theo);
    const auth = { Authorization: `Bearer ${token}` };

    const status = await page.request.get(`/api/v1/walls/${model.id}/view3d`, { headers: auth });
    expect(status.status()).toBe(200);
    expect((await status.json()).status).toBe('Ok');

    const session = await page.request.post(`/api/v1/walls/${model.id}/view3d/session`, { headers: auth, data: {} });
    expect(session.status()).toBe(200);
    const { url } = await session.json();
    const opened = new URL(url);
    expect(opened.pathname).toBe(`/walls/${model.id}/3d`);
    expect(opened.searchParams.get('vt')).toBeTruthy();
    expect(url).not.toContain(token);

    const webView = await browser.newContext({ baseURL, viewport: PHONE });
    await webView.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]);
    try {
        const viewer = await webView.newPage();
        await viewer.goto(opened.pathname + opened.search);
        await expect(viewer).toHaveURL(new RegExp(`/walls/${model.id}/3d$`));
        await expect(viewer.locator('.wall3d-stage-el canvas')).toBeVisible({ timeout: 30000 });
        await expect(viewer.locator('.back-link')).toHaveCount(0);
        const names = (await webView.cookies()).map(c => c.name);
        expect(names).toContain('blocwerk-view3d');
        expect(names).not.toContain('blocwerk-visit');
        await shoot(viewer, 'viewer');

        // Anywhere else the cookie is ignored: the browser is signed out there, so it is sent to sign in.
        for (const path of [`/walls/${model.id}`, `/walls/${world.walls.modelTwo.id}/3d`, '/profile']) {
            const other = await viewer.request.get(path, { maxRedirects: 0 });
            expect([301, 302, 303, 401, 403], path).toContain(other.status());
        }

        const second = await browser.newContext({ baseURL });
        const again = await second.request.get(opened.pathname + opened.search, { maxRedirects: 0 });
        expect(again.status()).toBe(403);
        await second.close();
    } finally {
        await webView.close();
    }
});
