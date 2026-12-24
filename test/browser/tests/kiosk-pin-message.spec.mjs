// A wrong PIN on the wall tablet: the red message stands above the sign-in page as wide as that page's own text, and
// touches no edge of a phone's screen.
import { test, expect, signIn } from '../harness/fixtures.mjs';

for (const [width, height] of [[390, 844], [1024, 768]]) {
    test(`the message about a wrong PIN keeps clear of the screen's edges, at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height });
        await page.goto('/oauth-select');
        await page.getByText('Register this device as a wall kiosk').click();
        await page.getByLabel('Kiosk key').fill(world.kioskToken);
        await page.getByRole('button', { name: 'Register kiosk' }).click();
        await page.waitForURL(/\/walls\/[0-9a-f-]{36}/);

        await page.goto(`/kiosk/users/${world.users.carol.id}?kiosk_pin_error=1`);
        const message = page.getByRole('alert').filter({ hasText: 'Check the PIN' });
        await expect(message).toBeVisible();
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.evaluate(() => Promise.all(document.getAnimations().filter(a => a instanceof CSSTransition).map(a => a.finished.catch(() => {}))));
            await page.screenshot({ path: `.out/shots/kiosk-pin-message-${width}-${colorScheme}.png` });
        }

        const box = await message.boundingBox();
        const row = await page.locator('.kiosk-picker .kiosk-row').first().boundingBox();
        expect(Math.abs(box.x - row.x), 'its left edge is the page\'s').toBeLessThanOrEqual(1);
        expect(Math.abs(box.width - row.width), 'and so is its width').toBeLessThanOrEqual(1);
        expect(box.x).toBeGreaterThanOrEqual(16);
        expect(box.x + box.width).toBeLessThanOrEqual(width - 16);
    });
}

// On these two pages the message stands inside a page that has its own room to the edges.
// Found and measured in one call: a page going live replaces its elements, also between two steps of the test. `text`: puts
// a box with this text in first.
async function expectTextWidth(page, container, text = null) {
    await expect(page.locator(container)).toBeVisible();
    const off = await page.evaluate(([container, text]) => {
        const outer = document.querySelector(container);
        if (text) {
            const made = document.createElement('div');
            made.className = 'kiosk-banner-error';
            made.textContent = text;
            outer.append(made);
        }
        const { paddingLeft, paddingRight } = getComputedStyle(outer);
        const { left, right } = outer.getBoundingClientRect();
        const box = outer.querySelector('.kiosk-banner-error').getBoundingClientRect();
        return { left: box.left - left - parseFloat(paddingLeft), right: right - parseFloat(paddingRight) - box.right };
    }, [container, text]);
    expect(Math.abs(off.left), 'its left edge is the text\'s').toBeLessThanOrEqual(1);
    expect(Math.abs(off.right), 'and so is its right edge').toBeLessThanOrEqual(1);
}

for (const [width, height] of [[390, 844], [1024, 768]]) {
    test(`the message on the pairing page is as wide as that page's text, at ${width}`, async ({ page }) => {
        await page.setViewportSize({ width, height });
        await page.goto('/kiosk/pair?perror=1');
        const message = page.getByRole('alert').filter({ hasText: 'Ask for a fresh code' });
        await expect(message).toBeVisible();
        await page.screenshot({ path: `.out/shots/kiosk-pair-message-${width}.png` });
        await expectTextWidth(page, '.kiosk-pair');
    });

    // The approval page shows its message only when somebody loses the wall between opening the page and approving, so the
    // box is put into the real page here: this checks the style sheet, not when the page shows it.
    test(`a message on the approval page is as wide as that page's text, at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height });
        await signIn(page, world.users.alice, '/kiosk/approve/000000');
        await expectTextWidth(page, '.kiosk-approve', 'You can\'t register a tablet to that wall.');
        await page.screenshot({ path: `.out/shots/kiosk-approve-message-${width}.png` });
    });
}
