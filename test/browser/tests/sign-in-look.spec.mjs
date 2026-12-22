// The sign-in card's pages (sign in, sign up, forgot and reset password, two-factor code): links in the app's accent
// colour, no focus ring drawn around the heading that takes the focus on arrival, and the dark background from the top.
import { test, expect } from '../harness/fixtures.mjs';

const PAGES = ['/oauth-select', '/signup', '/forgot-password', '/reset-password', '/account/totp'];

for (const width of [390, 1280]) {
    test(`the sign-in pages look like the app at ${width}`, async ({ page }) => {
        await page.setViewportSize({ width, height: 844 });
        for (const path of PAGES) {
            await page.goto(path);
            await expect(page.locator('.oauth-container'), path).toBeVisible();

            // In one step, so a page that becomes interactive meanwhile cannot take the focus away in between.
            const look = await page.evaluate(() => {
                const heading = document.querySelector('.oauth-container h1');
                heading.setAttribute('tabindex', '-1');
                heading.focus({ focusVisible: true });
                const focused = document.activeElement === heading;
                const ring = getComputedStyle(heading).outlineStyle;
                const probe = document.body.appendChild(document.createElement('span'));
                probe.style.color = 'var(--accent)';
                const accent = getComputedStyle(probe).color;
                probe.remove();
                const links = [...document.querySelectorAll('.oauth-container a:not(.provider-button, .btn)')];
                return { focused, ring, accent, links: links.map(a => getComputedStyle(a).color), top: document.body.getBoundingClientRect().top };
            });
            expect(look.focused, path).toBe(true);
            expect(look.ring, path).toBe('none');
            expect(look.top, path).toBe(0);
            expect(look.links.filter(c => c !== look.accent), path).toEqual([]);
        }
    });
}
