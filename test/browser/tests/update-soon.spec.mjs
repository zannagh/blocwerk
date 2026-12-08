// "Blocwerk is updating soon, save your work" (update-soon.js): the notice the deploy raises while it waits for the
// busy gate, the save of open edits three minutes after it, and the "Blocwerk is updating" page while the app is down.
// The notice and the update are faked on /alive by the proxy (the deploy's API key is not part of the seed); the save
// itself is the real one, through the circuit.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';

const LABEL = 'Blocwerk is updating soon, save your work';

test.afterEach(({ page }) => leaveEditors(page));

// The three minutes themselves run on a test clock in test/js/update-soon.test.mjs and UpdateSoonNoticeTests: a fake
// clock in the browser would also fire SignalR's 30 s server timeout and drop the circuit, so here the server says
// "save in 20 s" and the real save goes through the real circuit.
test('the notice shows at once, and at its save time an open boulder create saves itself as a draft', async ({ page, world, server }) => {
    const wall = world.walls.alpha.id;
    await server.faults([{ path: '^/alive$', rewrite: [['"updateSoon":false', '"updateSoon":true'], ['"saveInSeconds":null', '"saveInSeconds":20']] }]);
    await signIn(page, world.users.alice, `/walls/${wall}/boulders/create`);

    await expect(page.getByText(LABEL)).toBeVisible();
    await expect.poll(() => page.evaluate(() => window.bwEditGuard.isEditing())).toBe(true);
    const name = page.locator('#bw-boulder-name');
    await name.fill('Saved before the update');
    await name.press('Tab');
    await page.screenshot({ path: test.info().outputPath('update-soon-notice.png') });
    await expect(page).toHaveURL(new RegExp(`/walls/${wall}/boulders/create`));

    await expect(page).toHaveURL(new RegExp(`/walls/${wall}/boulders/[0-9a-f-]{36}$`), { timeout: 40000 });
    // The URL changes before the draft's page has loaded over enhanced navigation; on a busy runner that takes a while.
    await expect(page.getByRole('heading', { name: 'Saved before the update' })).toBeVisible({ timeout: 30000 });
    await expect.poll(() => page.evaluate(() => window.bwUpdateSoon.report())).toEqual({ saved: 1, keptOnDevice: 0, notSaved: 0 });
    await page.screenshot({ path: test.info().outputPath('update-soon-saved.png') });
});

test('while the update runs the page says Blocwerk is updating, and comes back by itself', async ({ page, world, server }) => {
    const wall = `/walls/${world.walls.alpha.id}`;
    await signIn(page, world.users.alice, wall);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.status())).toBe('connected');

    // The announcement, as MaintenanceWatcher pushes it seconds before the container goes; /alive agrees.
    await server.faults([{ path: '^/alive$', rewrite: ['"maintenance":false', '"maintenance":true'] }]);
    await page.evaluate(() => { window.__beforeUpdate = true; window.bwMaintenance.begin({ message: null }); });

    await server.unreachable();
    const updating = page.locator('#bw-updating-page');
    await expect(updating).toBeVisible({ timeout: 30000 });
    await expect(updating).toContainText('Blocwerk is updating');
    await page.screenshot({ path: test.info().outputPath('updating-page.png') });

    // Back, as a new build: the page reloads onto it by itself.
    await server.faults([{ path: '^/alive$', rewrite: ['"instanceId":"', '"instanceId":"next-'] }]);
    await expect.poll(() => page.evaluate(() => window.__beforeUpdate === true).catch(() => true), { timeout: 30000 }).toBe(false);
    await expect(page).toHaveURL(new RegExp(`${wall}$`));
    await expect(updating).toHaveCount(0);
});
