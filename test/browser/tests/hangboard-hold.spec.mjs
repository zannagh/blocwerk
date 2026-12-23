// A hangboard session that is not saved holds the deploy gate and the page's own reload (HangboardHold.cs): somebody who
// hangs or rests does not touch the page. Every way out lets both go again.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const gate = async page => (await (await page.request.get('/health/ready-to-deploy')).text()).trim();
const held = page => page.evaluate(() => window.bwEditGuard.isEditing());

async function hang(page, world) {
    await signIn(page, world.users.alice, '/training/hangboard');
    await expect(page.getByRole('button', { name: 'Start' })).toBeEnabled();
    expect(await held(page)).toBe(false);
    await page.getByRole('button', { name: 'Start' }).click();
    await expect.poll(() => held(page), { message: 'a running stopwatch holds' }).toBe(true);
    await expect.poll(() => gate(page), { timeout: 10000 }).not.toBe('idle');
    await page.getByRole('button', { name: 'Stop' }).click();
    await expect(page.locator('.set-chip')).toHaveCount(1);
    expect(await held(page), 'so does a finished set').toBe(true);
}

const ways = {
    saved: async page => {
        await page.getByRole('button', { name: /^Finish/ }).click();
        await expect(page.getByText('Session Complete')).toBeVisible();
    },
    'thrown away': page => page.getByRole('button', { name: 'Discard' }).click(),
    'left inside the app': async page => {
        await page.locator('.back-link').click();
        await page.waitForURL(/\/activity/);
    },
    'left by a full load': page => page.goto('/walls')
};

for (const [way, go] of Object.entries(ways)) {
    test(`a hangboard session holds until it is ${way}`, async ({ page, world }) => {
        await hang(page, world);
        await go(page);
        await expect.poll(() => held(page), { timeout: 10000 }).toBe(false);
        if (way !== 'left by a full load') { // its beacon can be lost in Chromium: leaveEditors sends it again and waits
            await expect.poll(() => gate(page), { timeout: 10000 }).toBe('idle');
        }
    });
}
