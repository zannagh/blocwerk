// A slide of the wall page's track that the main thread stalls in must still end on the page it was going to: the idle
// timer that stands in for `scrollend` must not take an overdue period for a track at rest.
// WebKit is where the first test failed without that; Chromium passed it either way.
import { test, expect, signIn } from '../harness/fixtures.mjs';

async function openWall(page, world) {
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible({ timeout: 60000 });
    await page.waitForFunction(() => !!document.querySelector('.wall-carousel')?._bwCarousel);
    await page.waitForLoadState('networkidle');
    return page.locator('.wall-carousel');
}

/** The page the track rests on, or -1 while it is between two. */
const restingOn = track => track.evaluate(el => {
    const page = window.wallCarousel.currentPage(el);
    return Math.abs(el.scrollLeft - window.wallCarousel.targetOffset(el, page)) <= 1 ? page : -1;
});

test('a smooth slide that stalls on the way ends on its target', async ({ page, world }) => {
    const track = await openWall(page, world);
    const target = await track.evaluate(el => {
        const to = window.wallCarousel.currentPage(el) === 0 ? 2 : 0;
        el.addEventListener('scroll', () => {
            const until = performance.now() + 1100;
            while (performance.now() < until) {
                // Nothing else runs, as on a page that renders something heavy.
            }
            window.__bwStalled = true;
        }, { once: true });
        window.wallCarousel.scrollToPage(el, to, true);
        return to;
    });
    await page.waitForFunction(() => window.__bwStalled);
    // Well past the slide and two idle periods: a track sent back has arrived where it came from.
    await page.waitForTimeout(2000);
    expect(await restingOn(track)).toBe(target);
});

test('a track left between two pages is still put on one', async ({ page, world }) => {
    const track = await openWall(page, world);
    await track.evaluate(el => {
        el.style.scrollSnapType = 'none';
        el.scrollTo({ left: el.scrollLeft + 0.3 * el.clientWidth, behavior: 'instant' });
    });
    await expect.poll(() => restingOn(track)).toBeGreaterThanOrEqual(0);
});
