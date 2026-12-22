// The cookie bar floats over the bottom of the sign-in card's pages. On the smallest phone, scrolled to the end, it must
// leave every link and button of the card free.
import { test, expect } from '../harness/fixtures.mjs';

const PAGES = ['/oauth-select', '/signup', '/forgot-password', '/reset-password', '/account/totp'];

function coveredAtTheEnd(page) {
    return page.evaluate(() => {
        scrollTo(0, document.documentElement.scrollHeight);
        const bar = document.querySelector('.bw-consent').getBoundingClientRect();
        // checkVisibility leaves out what a closed <details> holds.
        return [...document.querySelectorAll('.oauth-container :is(a, button, input, summary)')].filter(e => {
            const r = e.getBoundingClientRect();
            return e.checkVisibility() && r.height > 0 && r.bottom > bar.top && r.top < bar.bottom;
        }).map(e => (e.textContent || e.name).trim());
    });
}

test('scrolled to the end, the cookie bar covers nothing on the sign-in pages of a small phone', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 568 });
    for (const path of PAGES) {
        await page.goto(path);
        await expect(page.locator('.bw-consent'), path).toBeVisible();
        // Polled: bottom-banners.js measures the bar a moment after it appears.
        await expect.poll(() => coveredAtTheEnd(page), { message: path }).toEqual([]);
    }
});
