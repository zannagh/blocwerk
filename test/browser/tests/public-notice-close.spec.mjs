// The card 'The Attic is open to visitors' (PublicWallNoticeCard): one tap on 'Got it' takes it away, also on a phone on a slow
// connection and a tap straight after the page is up.
import fs from 'node:fs';
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { outDir } from '../harness/environment.mjs';

async function setPublic(browser, world, open) {
    const context = await browser.newContext();
    const page = await context.newPage();
    await signIn(page, world.users.pella, `/walls/${world.walls.open.id}?view=settings`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    const make = page.getByRole('button', { name: 'Make this wall public…' });
    const unmake = page.getByRole('button', { name: 'Make this wall private' });
    await expect(make.or(unmake)).toBeVisible();
    if (open && await make.isVisible()) {
        const card = page.locator('.public-wall-card');
        await clickUntil(make, () => expect(card.getByRole('checkbox').first()).toBeVisible({ timeout: 1000 }));
        for (const box of await card.getByRole('checkbox').all()) {
            await box.check();
        }
        await page.getByRole('button', { name: 'Make this wall public', exact: true }).click();
        await expect(unmake).toBeVisible();
    } else if (!open && await unmake.isVisible()) {
        await clickUntil(unmake, () => expect(make).toBeVisible({ timeout: 1000 }));
    }
    await context.close();
}

const failures = () => {
    try {
        return (fs.readFileSync(path.join(outDir, 'app.log'), 'utf8').match(/Closing the public wall notice failed/g) ?? []).length;
    } catch {
        return 0;
    }
};

for (const latency of [0, 600]) {
    test(`one tap on Got it takes the notice away on a phone, latency ${latency} ms`, async ({ browser, world }) => {
        test.setTimeout(120000);
        await setPublic(browser, world, true);
        const context = await browser.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true });
        const page = await context.newPage();
        const before = failures();
        try {
            await signIn(page, world.users.pella, '/walls');
            const cookies = page.getByRole('button', { name: 'OK', exact: true });
            await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
            await page.goto('/walls');
            if (latency && test.info().project.name === 'chromium') {
                const cdp = await context.newCDPSession(page);
                await cdp.send('Network.enable');
                await cdp.send('Network.emulateNetworkConditions', { offline: false, latency, downloadThroughput: 60 * 1024, uploadThroughput: 30 * 1024 });
            }
            const card = page.locator('.public-wall-notice');
            const got = card.getByRole('button', { name: 'Got it' });
            await expect(got).toBeVisible({ timeout: 60000 });
            await got.tap();
            await expect(card).toHaveCount(0, { timeout: 20000 });
            expect(failures() - before, 'the server logged no failed close').toBe(0);
        } finally {
            await context.close();
            await setPublic(browser, world, false);
        }
    });
}

test('the card is hidden in the browser at the tap, before the server has rendered anything', async ({ browser, world }) => {
    test.setTimeout(120000);
    await setPublic(browser, world, true);
    const context = await browser.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true });
    const page = await context.newPage();
    try {
        await signIn(page, world.users.pella, '/walls');
        const cookies = page.getByRole('button', { name: 'OK', exact: true });
        await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
        await page.goto('/walls');
        const got = page.locator('.public-wall-notice').getByRole('button', { name: 'Got it' });
        await expect(got).toBeVisible({ timeout: 60000 });
        // In the same task as the click: no render of the server can have arrived.
        const display = await got.evaluate(button => {
            const card = button.closest('.public-wall-notice');
            button.click();
            return getComputedStyle(card).display;
        });
        expect(display).toBe('none');
        await expect(page.locator('.public-wall-notice')).toHaveCount(0, { timeout: 20000 });
    } finally {
        await context.close();
        await setPublic(browser, world, false);
    }
});

test('a card that is still in the page 5 s after the tap is shown again', async ({ page }) => {
    await page.goto('/');
    // No server behind this one: the click goes nowhere, as one lost on the way.
    await page.evaluate(() => {
        document.body.insertAdjacentHTML('beforeend', '<aside class="public-wall-notice"><button type="button" data-notice-close>Got it</button></aside>');
    });
    const card = page.locator('.public-wall-notice');
    await card.getByRole('button').click();
    await expect(card).toBeHidden();
    await expect(card).toBeVisible({ timeout: 8000 });
});
