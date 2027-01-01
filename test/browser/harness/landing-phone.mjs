// What the landing page's phone tests share (tests/landing-phone.spec.mjs).
import { expect } from './fixtures.mjs';

export const PHONES = [[375, 667], [390, 844], [430, 932], [844, 390]];
export const SCREENS = 8;

export const box = async locator => {
    const b = await locator.boundingBox();
    return { ...b, right: b.x + b.width, bottom: b.y + b.height };
};

export async function open(page, url, width, height) {
    await page.setViewportSize({ width, height });
    await page.goto(url + '/');
    await expect(page.locator('.lp h1')).toBeVisible();
}

/**
 * The cookie notice on the page. It comes with the page's live connection, and a test server that already holds many
 * visitors' pages refuses another; then the same markup is put there, as what is tested is where its styles put it.
 */
export async function withNotice(page) {
    await page.locator('.bw-consent').waitFor({ timeout: 8000 }).catch(() => page.evaluate(() => document.body.insertAdjacentHTML('beforeend',
        '<div class="bw-consent"><p>Only cookies the site needs, none for tracking. <a href="/privacy">Learn more</a></p>' +
        '<button class="bw-consent-accept" onclick="this.parentElement.remove()">OK</button></div>')));
}

/** Screen n at the top of the window. */
export async function goTo(page, n) {
    await page.locator(`#s${n}`).evaluate(e => e.scrollIntoView({ behavior: 'instant', block: 'start' }));
    await page.waitForTimeout(150);
}

/** The whole of `part` is on the screen and not under the bar. */
export async function inside(page, part, where) {
    const b = await box(part);
    const bar = await box(page.locator('.lp-bar'));
    const { width, height } = page.viewportSize();
    const name = `${where}: ${await part.evaluate(e => e.textContent.trim() || e.getAttribute('aria-label'))}`;
    expect(b.x, name).toBeGreaterThanOrEqual(-0.5);
    expect(b.right, name).toBeLessThanOrEqual(width + 0.5);
    expect(b.y, name).toBeGreaterThanOrEqual(bar.bottom - 0.5);
    expect(b.bottom, name).toBeLessThanOrEqual(height + 0.5);
}

/** The links and buttons of the bar and of `scope` that a tap would not reach because the cookie notice is there. */
export async function coveredByNotice(page, scope) {
    return page.evaluate(selector => [...document.querySelectorAll(`.lp-bar a, .lp-bar summary, ${selector} a`)]
        .filter(e => {
            const r = e.getBoundingClientRect();
            const notice = document.querySelector('.bw-consent')?.getBoundingClientRect();
            return e.checkVisibility() && r.width > 0 && notice && r.left < notice.right && r.right > notice.left && r.top < notice.bottom && r.bottom > notice.top;
        })
        .map(e => e.textContent.trim() || e.getAttribute('aria-label')), scope);
}
