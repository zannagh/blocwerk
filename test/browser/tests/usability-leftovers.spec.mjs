// Three small usability leftovers, looked at in both themes and at phone and desktop width:
// a pressed tool of the wall editor shows its focus ring (the accent ring vanished on the accent fill), the browse hero's
// white text passes WCAG AA over its whole gradient, and the Boulder score card of a climber without sends does not
// show a bare "rating". Screenshots go to .out/leftovers-*.png.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { forgetFilter } from '../harness/gym-filter.mjs';
import { openPhoneEditor, tool } from '../harness/wall-phone.mjs';

const SIZES = { phone: { width: 390, height: 844 }, desktop: { width: 1440, height: 900 } };
const SCHEMES = ['light', 'dark'];

test.afterEach(({ page }) => leaveEditors(page));

const outline = locator => locator.evaluate(el => {
    const style = getComputedStyle(el);
    return { colour: style.outlineColor, width: parseFloat(style.outlineWidth), fill: style.backgroundColor };
});

for (const [name, size] of Object.entries(SIZES)) {
    test(`a pressed editor tool shows its focus ring (${name})`, async ({ page, world }) => {
        await openPhoneEditor(page, world, size);
        const select = tool(page, 'Select');
        for (const scheme of SCHEMES) {
            await page.emulateMedia({ colorScheme: scheme });
            // Focus by keyboard, so :focus-visible applies.
            await page.locator('.wall-top-save').focus();
            for (let i = 0; i < 40 && !(await select.evaluate(el => el === document.activeElement)); i++) {
                await page.keyboard.press('Tab');
            }

            await expect(select).toBeFocused();
            await expect(select).toHaveAttribute('aria-pressed', 'true');
            const ring = await outline(select);
            expect(ring.width).toBeGreaterThanOrEqual(2);
            expect(ring.colour, `ring on the pressed tool (${scheme})`).not.toBe(ring.fill);
            expect(ring.colour).toBe('rgb(255, 255, 255)');
            await page.locator('.wall-tools').screenshot({ path: `../../.out/leftovers-tool-${name}-${scheme}.png` });
        }
    });
}

test('a tool that is not pressed keeps the accent ring', async ({ page, world }) => {
    await openPhoneEditor(page, world, SIZES.phone);
    const other = page.locator('.wall-tool[aria-pressed="false"]').first();
    await page.locator('.wall-top-save').focus();
    for (let i = 0; i < 40 && !(await other.evaluate(el => el === document.activeElement)); i++) {
        await page.keyboard.press('Tab');
    }

    await expect(other).toBeFocused();
    const ring = await outline(other);
    expect(ring.colour).not.toBe('rgb(255, 255, 255)');
});

/** The worst contrast of white text over the hero's pixels, text itself left out of the picture. */
async function worstContrast(page, hero) {
    await hero.evaluate(el => el.classList.add('probe'));
    const style = await page.addStyleTag({ content: '.probe .style-card-label, .probe .style-card-count { color: transparent !important; } .probe .style-card-icon > * { visibility: hidden; }' });
    const png = await hero.screenshot();
    await hero.evaluate(el => el.classList.remove('probe'));
    await style.evaluate(el => el.remove());
    return page.evaluate(async b64 => {
        const img = new Image();
        img.src = `data:image/png;base64,${b64}`;
        await img.decode();
        const canvas = document.createElement('canvas');
        canvas.width = img.width;
        canvas.height = img.height;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(img, 0, 0);
        const lin = v => (v /= 255) <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
        let worst = 21;
        const data = ctx.getImageData(0, 0, canvas.width, canvas.height).data;
        for (let i = 0; i < data.length; i += 4) {
            // The rounded corners show the page, not the hero.
            const [x, y] = [(i / 4) % canvas.width, Math.floor(i / 4 / canvas.width)];
            if (x < 14 || y < 14 || x >= canvas.width - 14 || y >= canvas.height - 14) {
                continue;
            }

            const l = 0.2126 * lin(data[i]) + 0.7152 * lin(data[i + 1]) + 0.0722 * lin(data[i + 2]);
            worst = Math.min(worst, 1.05 / (l + 0.05));
        }

        return worst;
    }, png.toString('base64'));
}

for (const [name, size] of Object.entries(SIZES)) {
    test(`the browse hero is readable in light and dark (${name})`, async ({ page, world }) => {
        await page.setViewportSize(size);
        const wall = world.walls.landing;
        await signIn(page, world.users.lena, `/walls/${wall.id}?view=boulders`);
        await page.goto(`/walls/${wall.id}?view=boulders`);
        await page.locator('.bw-consent-accept').click({ timeout: 2000 }).catch(() => {});
        const hero = page.locator('.browse-landing .browse-hero');
        await expect(hero).toBeVisible();
        for (const scheme of SCHEMES) {
            await page.emulateMedia({ colorScheme: scheme });
            await page.screenshot({ path: `../../.out/leftovers-hero-${name}-${scheme}.png` });
            expect(await worstContrast(page, hero), `hero, ${scheme}`).toBeGreaterThanOrEqual(4.5);
        }
    });
}

test('a climber without sends sees no bare rating on the Boulder score card', async ({ page, world }) => {
    await page.setViewportSize(SIZES.phone);
    await signIn(page, world.users.bob, '/activity');
    await page.locator('.bw-consent-accept').click({ timeout: 2000 }).catch(() => {});
    const card = page.locator('.score-card', { hasText: 'Boulder' });
    await expect(card).toBeVisible();
    await expect(card).not.toHaveText(/\brating\b/i);
    await expect(card).toContainText('No sends yet');
    for (const scheme of SCHEMES) {
        await page.emulateMedia({ colorScheme: scheme });
        await page.locator('.score-cards').screenshot({ path: `../../.out/leftovers-score-${scheme}.png` });
    }
});

// The gym map: a boulder the climber sent is drawn at about 70 % with a green check; the others as before (the drawing's
// numbers are in test/js/gym-map-dots.test.mjs). Here only the pictures, before and after the send.
for (const [name, size] of Object.entries(SIZES)) {
    test(`gym map: a sent boulder's dot, before and after (${name})`, async ({ page, world }) => {
        await page.setViewportSize(size);
        await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
        const cookies = page.getByRole('button', { name: 'OK', exact: true });
        await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
        await page.waitForSelector('.gym-map-sheet[data-at]');
        await forgetFilter(page);
        const button = label => page.getByRole('button', { name: label, exact: true });
        await clickUntil(button('Filter'), () => expect(page.locator('.gym-map-title h2')).toHaveText('Filter', { timeout: 1000 }));
        await button('Salmon').click();
        await button('Show 1 boulder').click();
        await page.waitForTimeout(800);
        const canvas = await page.locator('.gym-map canvas').boundingBox();
        const [top, right, bottom, left] = (await page.locator('.gym-map-stage').getAttribute('data-free')).split(' ').map(Number);
        const [w, h] = [canvas.width - left - right, canvas.height - top - bottom];
        const s = Math.min(w / 24, h / 32, 60);
        await page.mouse.click(canvas.x + left + (w - 24 * s) / 2 + 11 * s, canvas.y + top + (h - 32 * s) / 2 + 17 * s);
        await expect(page.locator('.gym-map-boulder .attempt-btn.try')).toBeVisible();
        for (const scheme of SCHEMES) {
            await page.emulateMedia({ colorScheme: scheme });
            await page.screenshot({ path: `../../.out/leftovers-map-before-${name}-${scheme}.png` });
        }

        await page.getByRole('button', { name: 'Send', exact: true }).click();
        await page.waitForTimeout(1200);
        for (const scheme of SCHEMES) {
            await page.emulateMedia({ colorScheme: scheme });
            await page.screenshot({ path: `../../.out/leftovers-map-after-${name}-${scheme}.png` });
        }

        await page.goto(`/gyms/${world.mapGyms.floors.id}`);
        await page.waitForSelector('.gym-map-sheet[data-at]');
        await forgetFilter(page);
    });
}
