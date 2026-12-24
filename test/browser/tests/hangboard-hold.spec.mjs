// A running hang holds the deploy gate and the page's own reload (HangboardHold.cs): somebody who hangs does not touch the
// page. A stopped set is saved at once and holds nothing. Every way out lets both go again.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { button, chips, gate, held, sessionKey, start } from '../harness/hangboard.mjs';

test.afterEach(({ page }) => leaveEditors(page));

async function hanging(page, world) {
    await signIn(page, world.users.alice, '/training/hangboard');
    await expect(button(page, 'Start')).toBeEnabled();
    expect(await held(page)).toBe(false);
    await start(page);
    await expect.poll(() => held(page), { message: 'a running stopwatch holds' }).toBe(true);
    await expect.poll(() => gate(page), { timeout: 10000 }).not.toBe('idle');
}

const ways = {
    'stopped and saved': async page => {
        await page.waitForTimeout(1200);
        await button(page, 'Stop').click();
        await expect(page.getByText('Saved. Discard removes it.')).toBeVisible();
        await expect(chips(page)).toHaveCount(1);
    },
    'stopped at once, a tap by mistake': async page => {
        await page.evaluate(() => [...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Stop').click());
        await expect(page.getByText('Under a second')).toBeVisible();
        await expect(chips(page)).toHaveCount(0);
    },
    'left inside the app': async page => {
        await page.locator('.back-link').click();
        await page.waitForURL(/\/activity/);
    },
    'left by a full load': page => page.goto('/walls')
};

for (const [way, go] of Object.entries(ways)) {
    test(`a hang holds until it is ${way}`, async ({ page, world }) => {
        await hanging(page, world);
        await go(page);
        await expect.poll(() => held(page), { timeout: 10000 }).toBe(false);
        if (way !== 'left by a full load') { // its beacon can be lost in Chromium: leaveEditors sends it again and waits
            await expect.poll(() => gate(page), { timeout: 10000 }).toBe('idle');
        }
    });
}

// An update that waits reloads the page the moment the hold goes. By then the address has to name the session.
test('when the hold goes after a set, the address already names the session', async ({ page, world }) => {
    await hanging(page, world);
    await page.evaluate(() => {
        const letGo = window.bwEditGuard.letGo;
        window.bwEditGuard.letGo = key => {
            letGo(key);
            location.reload();
        };
    });
    await page.waitForTimeout(1200);
    const reloaded = page.waitForEvent('load');
    await button(page, 'Stop').click();
    await reloaded;

    expect(sessionKey(page)).toMatch(/^[0-9a-f-]{36}$/);
    await expect(chips(page)).toHaveText([/^1 set: \d+\.\ds$/]);
    await expect(button(page, 'Finish (1 set)')).toBeEnabled();
});
