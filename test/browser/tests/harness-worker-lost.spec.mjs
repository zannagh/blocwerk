// The harness itself: a page whose worker never gets ready (WebKit's networking process crashed while it loaded) is
// reloaded once by `controlled`, instead of being asked until the page reloads itself and the test fails.
import { test, expect, controlled, signIn } from '../harness/fixtures.mjs';

// In the page: `ready` never settles on the first `loads` loads of it.
function neverReady(loads) {
    const seen = Number(sessionStorage.getItem('test-loads')) + 1;
    sessionStorage.setItem('test-loads', String(seen));
    if (seen <= loads) {
        Object.defineProperty(ServiceWorkerContainer.prototype, 'ready', { get: () => new Promise(() => {}) });
    }
}

test('a page that lost its worker while loading is reloaded once', async ({ page, world }) => {
    await signIn(page, world.users.alice);
    await page.addInitScript(neverReady, 1);
    await page.goto('/walls');

    await controlled(page);

    expect(await page.evaluate(() => !!navigator.serviceWorker.controller)).toBe(true);
    expect(await page.evaluate(() => sessionStorage.getItem('test-loads'))).toBe('2');
});

test('a page that has no worker after the reload either fails', async ({ page, world }) => {
    await signIn(page, world.users.alice);
    await page.addInitScript(neverReady, 99);
    await page.goto('/walls');

    await expect(controlled(page)).rejects.toThrow('a worker is ready after a reload');
});
