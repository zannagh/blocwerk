// Logging laps of a circuit (Pam's "Round the wall": one lap 5, two 6A, three 6B) while the server is away: the list of
// laps still works, keeps what was picked, and the queued send arrives with its laps once the server is back.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test('three laps picked and sent during an outage are stored as three laps', async ({ page, world, server }) => {
    const wall = world.walls.busy;
    await signIn(page, world.users.pam, `/walls/${wall.id}/boulders/${wall.boulder}`);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.circuitOpened() && window.blocwerkConnection.status() === 'connected'),
        { timeout: 30000 }).toBe(true);
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.title-row .grade-badge'), 'the range, as in the lists').toHaveText('5–6B');
    const laps = page.locator(`#bw-laps-${wall.boulder}`);
    await expect(laps.locator('option:checked')).toHaveText('1 lap · 5');

    // Nothing is logged yet: a retry must not find the laps an earlier try stored.
    const before = await page.request.get(`/api/me/walls/${wall.id}/mine`);
    expect((await before.json()).ticks.filter(t => t.boulderId === wall.boulder)).toEqual([]);

    await server.unreachable();
    await laps.selectOption('3');
    await expect(laps.locator('option:checked')).toHaveText('3 laps · 6B');
    await page.locator('.attempt-section [data-bw-type="Send"]').click();
    await expect.poll(() => page.evaluate(async () => (await window.blocwerkOfflineQueue.pending()).map(e => e.payload.laps))).toEqual([3]);

    await server.faults([]);
    await expect.poll(async () => {
        await page.evaluate(() => window.blocwerkOfflineQueue.retryNow()).catch(() => undefined);
        const mine = await page.request.get(`/api/me/walls/${wall.id}/mine`, { failOnStatusCode: false });
        return mine.ok() ? (await mine.json()).ticks.map(t => [t.boulderId, t.sent, t.maxLaps]) : mine.status();
    }, { timeout: 30000 }).toEqual([[wall.boulder, true, 3]]);

    // The offline client's page of the same circuit.
    await page.goto(`/v/walls/${wall.id}/boulders/${wall.boulder}`);
    await expect(page.locator('.title-row .grade-badge')).toHaveText('5–6B', { timeout: 30000 });
});
