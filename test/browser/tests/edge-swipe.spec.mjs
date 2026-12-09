// Back and forward by swiping from a screen edge (edge-swipe.js), while swipes further in stay with the carousels, and
// the back arrows that go on a touch screen. The swipes are real touch input, which only Chromium's protocol offers.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';

// The arrow test opens the boulder editor, whose lease would otherwise keep later specs' deploy gate busy.
test.afterEach(({ page }) => leaveEditors(page));

const carouselPage = page => page.evaluate(() => {
    const el = document.querySelector('.wall-carousel:not(.carousel-pending)');
    return el && Math.abs(el.scrollLeft / el.clientWidth - Math.round(el.scrollLeft / el.clientWidth)) < 0.01
        ? Math.round(el.scrollLeft / el.clientWidth) : null;
});

// At rest on `index` and live: `_bwCarousel` is attached by the circuit's first render. Before that the prerendered
// carousel already shows the right page, but a swipe on it is lost when the interactive render takes over.
async function settledOn(page, index) {
    await page.waitForFunction(() => !!document.querySelector('.wall-carousel')?._bwCarousel);
    await expect.poll(() => carouselPage(page)).toBe(index);
    await page.waitForTimeout(800);
}

// A finger from (fromX, y) to (toX, y); `held` runs before it lifts, `rest` ms are spent still halfway there.
async function swipe(page, fromX, toX, { held, rest = 0, y = 420 } = {}) {
    const cdp = await page.context().newCDPSession(page);
    const touch = (type, x) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: x === null ? [] : [{ x, y }] });
    await touch('touchStart', fromX);
    for (let step = 1; step <= 12; step++) {
        await touch('touchMove', fromX + (toX - fromX) * step / 12);
        await page.waitForTimeout(step === 6 ? 16 + rest : 16);
    }
    await held?.();
    await touch('touchEnd', null);
    await cdp.detach();
}

async function openBoulderFromList(page, world) {
    const list = `/walls/${world.walls.alpha.id}?view=boulders&style=all`;
    await signIn(page, world.users.alice, '/walls');
    await page.goto(list);
    await expect.poll(() => carouselPage(page)).toBe(3);
    await page.locator('.wall-page .boulder-card').first().click();
    await expect(page.locator('.boulder-detail h1')).toBeVisible();
    await page.waitForLoadState('networkidle');
}

test.describe('on a touch phone', () => {
    test.use({ phone: 'Pixel 7', viewport: { width: 375, height: 812 } });
    test.beforeEach(async ({ page }) => page.setViewportSize({ width: 375, height: 812 }));

    test('a swipe from the left edge goes back with the page under the finger, one from the right edge forward', async ({ page, world, browserName }) => {
        test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
        await openBoulderFromList(page, world);

        await swipe(page, 5, 260, { held: async () => {
            const left = await page.locator('main.content').evaluate(el => parseFloat(el.style.left));
            expect(left, 'the page follows the finger').toBeGreaterThan(200);
        } });
        await expect(page).toHaveURL(/\?view=boulders&style=all$/);
        await expect.poll(() => carouselPage(page)).toBe(3);
        await expect(page.locator('main.content.bw-swiping')).toHaveCount(0);
        await page.waitForLoadState('networkidle');

        await swipe(page, 370, 110);
        await expect(page).toHaveURL(/\/boulders\//);
        await expect(page.locator('.boulder-detail h1')).toBeVisible();
        await expect(page.locator('main.content.bw-swiping')).toHaveCount(0);
    });

    test('a swipe from the middle moves the wall carousel and leaves the history alone', async ({ page, world, browserName }) => {
        test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
        test.slow(); // two page loads and two swipes
        await signIn(page, world.users.alice, '/walls');
        // Both from the boulder list: the overview's photo and the details' chart take swipes of their own.
        // The first finger rests halfway: the track once took that for a lift and scrolled back under it.
        for (const [from, to, landsOn, rest] of [[300, 60, 4, 900], [60, 300, 2, 0]]) {
            await page.goto(`/walls/${world.walls.alpha.id}?view=boulders`);
            await settledOn(page, 3);
            const length = await page.evaluate(() => history.length);
            await swipe(page, from, to, { rest });
            await settledOn(page, landsOn);
            expect(await page.evaluate(() => history.length)).toBe(length);
            await expect(page).toHaveURL(new RegExp(`/walls/${world.walls.alpha.id}`));
        }
    });

    test('the activity carousel moves from the middle and goes back from the edge', async ({ page, world, browserName }) => {
        test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
        await signIn(page, world.users.alice, '/walls');
        await page.goto('/walls');
        await page.goto('/activity');
        await settledOn(page, 0);

        await swipe(page, 300, 60);
        await settledOn(page, 1);
        await expect(page).toHaveURL(/\/activity/);
        await swipe(page, 5, 280);
        await expect(page).toHaveURL(/\/walls$/);
    });

    test('the boulder page has no back link, an editor keeps its own', async ({ page, world }) => {
        await openBoulderFromList(page, world);
        await expect(page.locator('.boulder-detail a.back-link')).toHaveCount(0);
        await page.goto(`/walls/${world.walls.alpha.id}/boulders/create`);
        await expect(page.locator('a.back-link')).toBeVisible();
    });
});

test('a desktop boulder page has no back link either', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await openBoulderFromList(page, world);
    await expect(page.locator('.boulder-detail a.back-link')).toHaveCount(0);
});
