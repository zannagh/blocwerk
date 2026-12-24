// An iPhone's Safari tab that holds saved walls: no banner says that Safari may clear them. The walls list still offers to
// install the app and says how, also to somebody who closed the banner of earlier versions. So does the profile's
// "Offline storage".
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { installWorker } from '../harness/worker.mjs';

test.use({ phone: 'iPhone 13' });

/** How many walls this browser keeps for the person signed in. */
const savedWalls = page => page.evaluate(async () => {
    await window.bwAssetCache.ready;
    const state = window.bwAssetCache.state();
    return state.env ? (await state.env.ledger.wallsOf(state.active)).length : 0;
});

const openWithSavedWalls = async (page, world) => {
    await signIn(page, world.users.alice, '/walls');
    await installWorker(page, `/walls/${world.walls.alpha.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await expect.poll(() => savedWalls(page), { timeout: 30000 }).toBeGreaterThan(0);
};

test('no banner says that saved walls may be cleared', async ({ page, world }) => {
    await openWithSavedWalls(page, world);
    // The list's own offer is put off: earlier versions showed the banner only then.
    await page.evaluate(() => window.bwInstall.snooze());
    await page.goto(`/walls/${world.walls.alpha.id}`);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.circuitOpened())).toBe(true);
    await expect.poll(() => savedWalls(page)).toBeGreaterThan(0);
    expect(await page.evaluate(() => window.bwAssetNotice.current())).toBeNull();
    await page.waitForTimeout(1500);
    await expect(page.locator('.bw-storage-notice')).toHaveCount(0);
    await expect(page.locator('body')).not.toContainText('Safari may clear');
});

test('the walls list still says how to install the app, also after the old banner was closed', async ({ page, world }) => {
    await openWithSavedWalls(page, world);
    const old = await page.evaluate(() => {
        const key = `blocwerk-cache-notice:install-ios:${window.bwAssetCache.state().active}`;
        localStorage.setItem(key, '1');
        return key;
    });
    await page.goto('/walls');
    const offer = page.getByRole('region', { name: 'Install Blocwerk' });
    await expect(offer).toBeVisible();
    await clickUntil(offer.getByRole('button', { name: 'Install', exact: true }),
        () => expect(offer).toContainText('tap Share, then "Add to Home Screen"', { timeout: 1500 }));
    await expect.poll(() => page.evaluate(key => localStorage.getItem(key), old), { message: 'the old answer is cleared' }).toBeNull();
});

test('the profile offers the app for offline use, and says nothing of Safari clearing walls', async ({ page, world }) => {
    await openWithSavedWalls(page, world);
    await page.goto('/profile?tab=account');
    const card = page.locator('#offline-storage');
    await expect(card.locator('.offline-storage-nudge'))
        .toHaveText('Install Blocwerk as an app for the best offline use. In Safari: tap Share, then "Add to Home Screen".');
    await expect(card).toContainText("Storage isn't persistent in a Safari tab.");
    await expect(card).not.toContainText('Safari may clear');
});
