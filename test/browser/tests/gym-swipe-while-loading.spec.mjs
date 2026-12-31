// A gym's page arrives as finished HTML with its pages already there to swipe, then the live page takes its place with new
// elements. The page somebody swiped to stays.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

const where = page => page.evaluate(() => {
    const track = document.querySelector('.gym-pages .wall-carousel');
    const at = Math.round(track.scrollLeft / track.clientWidth);
    const names = [...document.querySelectorAll('.carousel-names button')];
    return {
        page: at,
        name: names.findIndex(name => name.getAttribute('aria-current') === 'page'),
        inert: track.children[at].inert
    };
});

test('a swipe made before the gym\'s page is live stays', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.finn, '/gyms');
    // Without a map: two pages, opening on the sections (the second).
    await openFirstHtml(page, `/gyms/${world.gym.id}`);
    const track = page.locator('.gym-pages .wall-carousel:not(.carousel-pending)');
    await expect(track).toBeVisible();
    expect((await where(page)).page).toBe(1);

    await track.hover();
    await page.mouse.wheel(-390, 0);
    await expect.poll(() => track.evaluate(el => el.scrollLeft)).toBe(0);

    await goLive(page);
    await page.waitForFunction(() => !!document.querySelector('.gym-pages .wall-carousel')?._bwCarousel);
    await page.waitForLoadState('networkidle');
    await expect.poll(() => where(page)).toEqual({ page: 0, name: 0, inert: false });
    await page.waitForTimeout(1000);
    expect(await where(page)).toEqual({ page: 0, name: 0, inert: false });
    await expect(page).toHaveURL(/\?view=info$/);
});

test('a page swiped to on one gym does not follow to the next visit', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.finn, `/gyms/${world.gym.id}`);
    await page.waitForFunction(() => !!document.querySelector('.gym-pages .wall-carousel')?._bwCarousel);
    const track = page.locator('.gym-pages .wall-carousel');
    await track.hover();
    await page.mouse.wheel(-390, 0);
    await expect.poll(async () => (await where(page)).page).toBe(0);

    await page.evaluate(() => window.Blazor.navigateTo('/gyms'));
    await expect(page).toHaveURL(/\/gyms$/);
    await page.evaluate(id => window.Blazor.navigateTo(`/gyms/${id}`), world.gym.id);
    await page.waitForFunction(() => !!document.querySelector('.gym-pages .wall-carousel')?._bwCarousel);
    await expect.poll(async () => (await where(page)).page, 'a fresh visit opens on the sections').toBe(1);
});
