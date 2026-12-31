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

// Swiped before the page is live, then left: the next visit opens where its address says.
test('a page swiped to on one gym does not follow to the next visit', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.finn, '/gyms');
    await openFirstHtml(page, `/gyms/${world.gym.id}`);
    const track = page.locator('.gym-pages .wall-carousel:not(.carousel-pending)');
    await expect(track).toBeVisible();
    await track.hover();
    await page.mouse.wheel(-390, 0);
    await expect.poll(() => track.evaluate(el => el.scrollLeft)).toBe(0);

    await page.evaluate(() => window.Blazor.navigateTo('/gyms'));
    await expect(page.locator('.gym-pages')).toHaveCount(0);
    await page.evaluate(id => window.Blazor.navigateTo(`/gyms/${id}?view=list`), world.gym.id);
    await expect(track).toBeVisible();
    await page.waitForTimeout(500);
    expect((await where(page)).page).toBe(1);
    await expect(page).toHaveURL(/\?view=list$/);
});

test('a phone turned after the swipe does not change the page that was chosen', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.finn, '/gyms');
    // With a map: three pages, so that the wider window's own snap lands on another one.
    await openFirstHtml(page, `/gyms/${world.mapGyms.floors.id}`);
    const track = page.locator('.gym-pages .wall-carousel:not(.carousel-pending)');
    await expect(track).toBeVisible();
    await track.locator('.wall-page').nth(1).hover({ position: { x: 20, y: 20 } });
    await page.mouse.wheel(390, 0);
    await expect.poll(() => track.evaluate(el => Math.round(el.scrollLeft / el.clientWidth))).toBe(2);
    // The browser reports a scroll a frame later: turned before that, nobody has heard of the swipe.
    await expect.poll(() => page.evaluate(() => window.wallCarousel.held?.page)).toBe(2);
    await page.setViewportSize({ width: 600, height: 844 });
    await page.waitForTimeout(500);

    await goLive(page);
    await page.waitForFunction(() => !!document.querySelector('.gym-pages .wall-carousel')?._bwCarousel);
    await page.waitForLoadState('networkidle');
    await expect.poll(() => where(page)).toEqual({ page: 2, name: 2, inert: false });
});

// A visitor's pages have no circuit, and an enhanced navigation can keep their elements.
test('a visitor who swiped sees the next gym page, not a hidden one', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const gym = `/public/gyms/${world.mapGyms.floors.id}`;
    await page.goto(gym);
    await page.addStyleTag({ content: '.bw-consent { display: none !important; }' });
    const track = page.locator('.gym-pages .wall-carousel');
    await page.waitForFunction(() => !!document.querySelector('.gym-pages .wall-carousel')?._bwCarousel);
    await track.locator('.wall-page').nth(1).hover({ position: { x: 20, y: 20 } });
    await page.mouse.wheel(390, 0);
    await page.waitForTimeout(500);

    await page.evaluate(url => window.Blazor.navigateTo(url), `${gym}?view=info`);
    await expect(page).toHaveURL(/view=info/);
    await page.waitForTimeout(1000);
    await expect(track).not.toHaveClass(/carousel-pending/);
    await expect(track).toBeVisible();
});
