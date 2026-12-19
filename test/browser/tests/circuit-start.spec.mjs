import { test, expect, signIn } from '../harness/fixtures.mjs';

test('a refused StartCircuit offers a fresh page load', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'one engine covers the SignalR refusal');
    await page.setViewportSize({ width: 390, height: 844 });
    let refused = false;
    await page.routeWebSocket(/\/_blazor\?id=/, ws => {
        const server = ws.connectToServer();
        ws.onMessage(message => {
            // An unknown hub method returns an invocation error on the open socket, like a cap
            // refusal. Keep the MessagePack lengths intact and let the next start through.
            if (!refused && Buffer.isBuffer(message)) {
                const offset = message.indexOf('StartCircuit');
                if (offset >= 0) {
                    refused = true;
                    message = Buffer.from(message);
                    message.write('NoSuchMethod', offset);
                }
            }
            server.send(message);
        });
    });

    await signIn(page, world.users.alice, '/walls');
    const banner = page.locator('#bw-start-failed');
    await expect(banner).toBeVisible({ timeout: 18000 });
    expect(refused).toBe(true);
    await expect(banner).toContainText("This page is still trying to connect");
    await Promise.all([
        page.waitForEvent('load'),
        banner.getByRole('button', { name: 'Try again' }).click(),
    ]);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection?.circuitOpened())).toBe(true);
    await expect(banner).toBeHidden();
});
