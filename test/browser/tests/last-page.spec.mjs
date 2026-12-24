// The page opened last (blocwerk-last-page) is remembered for a signed-in account only: it comes back to its wall, and the
// cookie goes when it signs out, when its session is over, for another account, and for whoever has none.
import { test, expect, signIn, signOutByNavigation, partitionOf } from '../harness/fixtures.mjs';
import { registerKiosk, actAsAt } from '../harness/kiosk.mjs';

const COOKIE = 'blocwerk-last-page';
const SESSION = { name: '.AspNetCore.Cookies' };
const stored = async page => decodeURIComponent((await page.context().cookies()).find(c => c.name === COOKIE)?.value ?? '');
const expectStored = (page, value) => expect.poll(() => stored(page)).toBe(value);
const pathOf = page => new URL(page.url()).pathname;

// Alice on her wall, remembered.
async function aliceOnBeta(page, world) {
    const beta = `/walls/${world.walls.beta.id}`;
    await signIn(page, world.users.alice, beta);
    await expectStored(page, `${await partitionOf(page)}:${beta}`);
    return beta;
}

// A value as an earlier version left it, or somebody else's.
const plant = (page, baseURL, value) =>
    page.context().addCookies([{ name: COOKIE, value: encodeURIComponent(value), url: baseURL, sameSite: 'Lax' }]);

test('a signed-in person comes back to the wall opened last', async ({ page, world }) => {
    const beta = await aliceOnBeta(page, world);
    await page.goto('/');
    await expect(page).toHaveURL(new RegExp(`${beta}$`));
});

test('signing out clears it, and the pages after it leave nothing', async ({ page, world }) => {
    await aliceOnBeta(page, world);
    await signOutByNavigation(page);
    await expectStored(page, '');
    await page.goto('/guides');
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', 'anon');
    await expectStored(page, '');
});

test('a session that is over clears it with the first page', async ({ page, world }) => {
    await aliceOnBeta(page, world);
    await page.context().clearCookies(SESSION);
    await page.goto('/');
    await expectStored(page, '');
});

test('another account never gets the page of the one before', async ({ page, world }) => {
    const beta = await aliceOnBeta(page, world);
    // Bob signs in over her session, so no page was opened signed out in between.
    const landed = [];
    page.on('framenavigated', frame => { landed.push(new URL(frame.url()).pathname); });
    await signIn(page, world.users.bob, '/');
    await expect.poll(() => pathOf(page)).not.toBe('/');
    expect(landed).not.toContain(beta);
    expect(await stored(page)).not.toContain(beta);
});

test('a value of before goes with a visitor\'s next page, and a share link leaves nothing', async ({ page, world, baseURL }) => {
    const alpha = `/walls/${world.walls.alpha.id}`;
    await plant(page, baseURL, alpha);
    await page.goto('/guides');
    await expectStored(page, '');
    await plant(page, baseURL, alpha);
    await page.goto(`${alpha}/shared/${world.shareToken}`);
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', 'anon');
    await expectStored(page, '');
});

test('a kiosk tablet leaves nothing, with and without somebody picked', async ({ page, world, baseURL }) => {
    const alpha = `/walls/${world.walls.alpha.id}`;
    await registerKiosk(page, world.kioskToken);
    await plant(page, baseURL, alpha);
    await page.goto(alpha);
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', /^k-/);
    await expectStored(page, '');
    await actAsAt(page, world.users.carol, () => page.goto(alpha));
    await expect(page.locator('body')).toHaveAttribute('data-bw-user', world.users.carol.id);
    await expectStored(page, '');
});
