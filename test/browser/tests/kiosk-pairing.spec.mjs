// A tablet is paired by its code, and a member picks themselves on it with their PIN. Five wrong PINs pause the pick: then
// the right one is refused too. That the pause ends is held by the unit tests (KioskThrottleTests, KioskPinCountingTests).
import { test, expect, signIn } from '../harness/fixtures.mjs';

const WRONG_TRIES = 5;

async function approve(browser, baseURL, world, code) {
    const context = await browser.newContext({ baseURL, viewport: { width: 390, height: 844 } });
    try {
        const phone = await context.newPage();
        await signIn(phone, world.users.kit);
        await phone.goto(`/kiosk/approve/${code}`);
        await phone.locator('#kiosk-approve-wall').selectOption(world.tablet.wallId);
        await phone.getByRole('button', { name: 'Approve this tablet' }).click();
        await expect(phone.getByRole('heading', { name: 'Tablet approved' })).toBeVisible();
    } finally {
        await context.close();
    }
}

// Types on the tablet's own keys; the last digit sends the PIN.
async function enterPin(page, member, pin) {
    await page.goto(`/kiosk/users/${member.id}`);
    await expect(page.getByRole('heading', { name: 'Enter PIN' })).toBeVisible();
    const answer = page.waitForResponse(r => r.url().endsWith('/kiosk/act-as'));
    for (const digit of pin) {
        await page.locator(`[data-bw-pin-key="${digit}"]`).click();
    }
    expect((await answer).status()).toBe(302);
}

const refused = page => expect(page.locator('.kiosk-banner-error')).toContainText('even the right PIN is refused for a while');

test('a tablet paired by its code takes a PIN, and after five wrong ones refuses the right one too', async ({ page, browser, baseURL, world }, info) => {
    const { pin, members } = world.tablet;
    const member = members[(info.project.name === 'webkit' ? 2 : 0) + info.retry];

    await page.goto('/kiosk/pair');
    const shown = page.locator('.kiosk-pair-code');
    await expect(shown).toHaveText(/\d/);
    const code = (await shown.innerText()).replace(/\D/g, '');
    expect(code).toHaveLength(6);
    await approve(browser, baseURL, world, code);
    await page.waitForURL(`**/walls/${world.tablet.wallId}`);

    // The PIN is the right one, so what refuses it below is the pause.
    await enterPin(page, member, pin);
    await expect(page.locator('body')).toHaveAttribute('data-bw-user', member.id);
    await page.goto('/kiosk/users');
    await page.getByRole('button', { name: 'Log out' }).click();
    await expect(page.locator('body')).not.toHaveAttribute('data-bw-user', member.id);

    for (let i = 0; i < WRONG_TRIES; i++) {
        await enterPin(page, member, '0000');
        await refused(page);
    }
    await enterPin(page, member, pin);
    await refused(page);
    await expect(page.locator('body')).not.toHaveAttribute('data-bw-user', member.id);
});
