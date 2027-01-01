// Asking to join a public wall: the form says what the wall's admins will see, and their card shows it.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 1280, height: 900 }];
const SHOTS = process.env.BW_SHOTS || '.out/shots';

async function shots(page, name, engine) {
    for (const size of SIZES) {
        await page.setViewportSize(size);
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.screenshot({ path: `${SHOTS}/${name}-${engine}-${size.width}-${colorScheme}.png`, animations: 'disabled' });
            expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
                `${name} at ${size.width}`).toBeLessThanOrEqual(0);
        }
    }
}

// The wall's owner, on its settings, with the cookie note gone.
async function asOwner(browser, world) {
    const context = await browser.newContext();
    const page = await context.newPage();
    await signIn(page, world.users.pella, `/walls/${world.walls.open.id}?view=settings`);
    await page.goto(`/walls/${world.walls.open.id}?view=settings`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    return { context, page };
}

async function setOpen(page, open) {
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
}

// Pages that name people: neither a shared cache nor the browser's disk cache may keep them.
async function notStored(page, path) {
    const response = await page.goto(path);
    expect(response.headers()['cache-control'], path).toContain('no-store');
}

test('who asks is told what the admins see, and the admins see it', async ({ browser, page, world, browserName }) => {
    const who = world.users[browserName === 'chromium' ? 'noor' : 'vera'];
    const address = `${who.name.toLowerCase()}@browser.test`;
    const owner = await asOwner(browser, world);
    try {
        await setOpen(owner.page, true);
        const form = `/walls/${world.walls.open.id}/request-access`;
        await page.setViewportSize(SIZES[0]);
        await signIn(page, who, form);
        await notStored(page, form);
        await expect(page.getByText("The wall's admins will see your name and e-mail address.")).toBeVisible();
        await expect(page.locator('.request-account')).toContainText(who.name);
        await expect(page.locator('.request-account')).toContainText(address);
        await expect(page.getByLabel('Name to show')).toHaveCount(0);
        const ask = page.getByRole('button', { name: 'Request access' });
        await expect(ask).toBeEnabled();
        await shots(page, 'form', browserName);
        await ask.click();
        await expect(page.locator('.request-access-page').getByRole('status')).toContainText('Request sent');

        await owner.page.reload();
        const card = owner.page.locator('#access-requests');
        await clickUntil(card.locator('summary'), () => expect(card.locator('.request-email')).toBeVisible({ timeout: 1000 }));
        const row = card.locator('.request-row', { hasText: address });
        await expect(row.locator('.request-name')).toHaveText(who.name);
        await row.scrollIntoViewIfNeeded();
        await shots(owner.page, 'queue', browserName);
        await notStored(owner.page, '/attention');
        await expect(owner.page.locator('.attention-entry', { hasText: address })).toContainText(who.name);
        await shots(owner.page, 'attention', browserName);
        await notStored(owner.page, `/walls/${world.walls.open.id}?view=settings`);
        await clickUntil(card.locator('summary'), () => expect(row).toBeVisible({ timeout: 1000 }));
        await clickUntil(row.getByRole('button', { name: 'Decline', exact: true }), () => expect(row).toHaveCount(0, { timeout: 2000 }));
    } finally {
        await setOpen(owner.page, false);
        await owner.context.close();
    }
});
