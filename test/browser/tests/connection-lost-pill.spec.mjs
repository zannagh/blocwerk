// The connection pill when the circuit is down (offline-status.js): "Connection lost. Trying again…", stronger than its
// other states, jumping when a tap lands on a page that cannot act on it, gone when the server is back. And the bar at
// the top while a page is on its way (nav-busy.js).
import { test, expect, signIn } from '../harness/fixtures.mjs';

const pill = page => page.locator('.bw-conn-pill');

async function signedInWithCircuit(page, user, url) {
    await signIn(page, user, url);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.circuitOpened() && window.blocwerkConnection.status() === 'connected'),
        { timeout: 30000 }).toBe(true);
    await page.waitForLoadState('networkidle');
    await page.waitForFunction(() => performance.now() > 3000);
}

test('a lost connection says so in the pill, answers a tap, and clears when the server is back', async ({ page, world, server }) => {
    await signedInWithCircuit(page, world.users.alice, '/walls');
    await expect(pill(page).filter({ hasText: 'Connection lost' })).toHaveCount(0);

    await server.unreachable();
    await expect(pill(page)).toContainText('Connection lost', { timeout: 30000 });
    await expect(pill(page)).toHaveClass(/bw-conn-strong/);

    await page.locator('body').click({ position: { x: 5, y: 5 }, force: true });
    await expect(pill(page)).toHaveClass(/bw-conn-nudge/);

    await server.faults([]);
    // Back on the same circuit, or the server no longer holds it and the page reloads itself (maintenance.js).
    await expect(pill(page).filter({ hasText: 'Connection lost' })).toHaveCount(0, { timeout: 40000 });
});

test('a page on its way shows a bar until it arrives', async ({ page, world, server }) => {
    await signedInWithCircuit(page, world.users.alice, '/walls');
    const target = '/walls/' + world.walls.alpha.id;
    await server.faults([{ path: '^' + target + '$', delay: 2500 }]);

    await page.locator('a[href="' + target + '"]').first().click();
    await expect(page.locator('html.bw-navigating')).toHaveCount(1, { timeout: 2000 });
    await expect(page).toHaveURL(new RegExp(target + '$'), { timeout: 15000 });
    await expect(page.locator('html.bw-navigating')).toHaveCount(0, { timeout: 5000 });
    await server.faults([]);
});
