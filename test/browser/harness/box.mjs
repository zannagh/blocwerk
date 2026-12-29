import { expect } from '@playwright/test';

// A page arrives as finished HTML and the live page then replaces its elements: a single measurement can land on an
// element that is already detached, whose box is all zeros. These measure until there is a real box.

/** The element's `getBoundingClientRect()`, once it has a width and a height. */
export async function box(locator) {
    let rect;
    await expect(async () => {
        rect = await locator.evaluate(el => el.getBoundingClientRect().toJSON());
        expect(Math.min(rect.width, rect.height), 'the element has a box').toBeGreaterThan(0);
    }).toPass({ timeout: 15000 });
    return rect;
}

/** Waits until the element is laid out and nothing in it is wider than it is. */
export async function fits(locator) {
    await expect.poll(() => locator.evaluate(e => e.clientWidth > 0 && e.scrollWidth <= e.clientWidth), { timeout: 15000 }).toBe(true);
}

/**
 * Waits until the wall page is the live one: only the live page attaches the carousel's script (the `carousel-pending`
 * class goes without it). What is on the page then stays, so it can be measured, or opened by script.
 */
export async function liveWall(page) {
    await page.waitForFunction(() => Boolean(document.querySelector('.wall-carousel')?._bwCarousel), null, { timeout: 60000 });
}
