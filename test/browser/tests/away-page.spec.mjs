// A page whose browser went away without a goodbye (a locked phone) is kept by the server and only notes what changes
// meanwhile. When the browser is back, the same page, not a fresh load, shows it.
import { test, expect, signIn } from '../harness/fixtures.mjs';

// The page's connection through a gate: `cut` ends it and refuses new ones (the fallbacks too) until `restore`.
async function gatedConnection(page) {
    let away = false;
    const open = new Set();
    await page.routeWebSocket(/\/_blazor\?/, ws => {
        if (away) {
            ws.close();
            return;
        }
        const server = ws.connectToServer();
        open.add({ ws, server });
    });
    await page.route(/\/_blazor(\/negotiate)?\?/, route => away ? route.abort() : route.continue());
    return {
        cut: async () => {
            away = true;
            for (const { ws, server } of open) {
                await server.close();
                await ws.close();
            }
            open.clear();
        },
        restore: () => {
            away = false;
        }
    };
}

test('what changed while the browser was away shows on the same page once it is back', async ({ page, browser, baseURL, world }) => {
    const connection = await gatedConnection(page);
    const boulder = `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`;
    await signIn(page, world.users.alice, boulder);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.circuitOpened() && window.blocwerkConnection.status()),
        { timeout: 30000 }).toBe('connected');
    await page.waitForLoadState('networkidle');
    await page.waitForFunction(() => performance.now() > 3000);
    await page.evaluate(() => { window.pwSamePage = true; });
    const summary = page.locator('.rating-summary');
    const before = await summary.innerText();

    await connection.cut();
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.status()), { timeout: 30000 }).not.toBe('connected');

    const theirs = await browser.newContext({ baseURL });
    try {
        const other = await theirs.newPage();
        await signIn(other, world.users.carol, boulder);
        await expect(other.locator('#bw-my-rating')).toBeVisible();
        // No other spec looks at Carol's stars; whichever she gave before, the average moves.
        const stars = await other.getByRole('button', { name: 'Rate 5 stars' }).evaluate(b => b.classList.contains('bw-opt-on')) ? 2 : 5;
        const sent = other.waitForResponse(r => r.request().method() === 'POST' && !r.url().includes('_blazor'));
        await other.getByRole('button', { name: `Rate ${stars} stars` }).click();
        expect((await sent).ok()).toBe(true);
        await expect(other.locator('.rating-summary')).not.toHaveText(before);
    } finally {
        await theirs.close();
    }
    expect(await summary.innerText()).toBe(before);

    connection.restore();
    await page.evaluate(() => window.blocwerkConnection.reconnect());
    await expect(summary).not.toHaveText(before, { timeout: 30000 });
    expect(await page.evaluate(() => window.pwSamePage)).toBe(true);
});
