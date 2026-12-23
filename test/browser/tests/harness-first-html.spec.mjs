// openFirstHtml (harness/going-live.mjs) waits for a slow server. The app itself hands such a page to the offline client,
// which never goes live: a test on a busy machine then waited until its time was up.
import { test, expect } from '../harness/fixtures.mjs';
import { precacheAsAlice, expectClient } from '../harness/client.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

test('the first HTML of a slow page is waited for, and the app hands over as before afterwards', async ({ page, world, server }) => {
    const { id, boulder } = world.walls.alpha;
    const path = `/walls/${id}/boulders/${boulder}`;
    expect(await precacheAsAlice(page, world, server)).toBe('complete');

    await server.faults([{ path: `^${path}$`, delay: 5500 }]);
    await openFirstHtml(page, path);
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', /^u-/);
    await goLive(page);

    await expectClient(page, path);
});
