// A full page load away from an open editor frees the deploy gate within seconds. Blazor's pagehide beacon
// (_blazor/disconnect) terminates the circuit, it does not park it for a reconnect, so the circuit's CircuitEditActivity
// is disposed and its edit leases go with it. Only a page that never fires pagehide (killed, crashed, offline) leaves
// its lease to the circuit's retention. The page is one the service worker controls: Chromium used to lose the beacon
// on such a page until the worker routed /_blazor/ past itself (service-worker.js, NETWORK_ROUTES).
import { test, expect, signIn, clickUntil, controlled, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const gate = async page => {
    const ready = await page.request.get('/health/ready-to-deploy');
    return `${ready.status()} ${(await ready.text()).trim()}`;
};

test('leaving the wall editor with a full page load frees the deploy gate within seconds', async ({ page, world }) => {
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    await controlled(page);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await expect.poll(() => page.evaluate(() => window.bwEditGuard.isEditing())).toBe(true);

    // The click that opened the editor is presence, so the lease holds the gate.
    await expect.poll(() => gate(page), { timeout: 10000 }).not.toBe('200 idle');

    await page.goto('/walls');

    await expect.poll(() => gate(page), { timeout: 5000 }).toBe('200 idle');
});
