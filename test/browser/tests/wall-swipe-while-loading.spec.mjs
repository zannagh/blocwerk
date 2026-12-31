// A wall's pages show as soon as they arrive, while the server still waits to hear that they did: only then does it put
// them on the page the address names. A swipe made in between stays.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const DELAY = 1500;

/** What the page sends arrives late, in order: every answer the server waits for costs it `delay` more. */
async function slowConnection(page, delay) {
    await page.routeWebSocket(/\/_blazor\?/, ws => {
        const server = ws.connectToServer();
        ws.onMessage(message => { setTimeout(() => server.send(message), delay); });
    });
}

const where = page => page.evaluate(() => {
    const track = document.querySelector('.wall-carousel');
    const dots = [...document.querySelectorAll('.carousel-dots .dot')];
    return {
        page: Math.round(track.scrollLeft / track.clientWidth),
        off: Math.round(track.scrollLeft % track.clientWidth),
        dot: dots.findIndex(dot => dot.classList.contains('active')),
        inert: track.children[Math.round(track.scrollLeft / track.clientWidth)].inert
    };
});

/** The page the track has stopped on. */
async function restingPage(page) {
    let last = -1;
    await expect.poll(async () => {
        const at = await page.evaluate(() => document.querySelector('.wall-carousel').scrollLeft);
        const still = at === last;
        last = at;
        return still;
    }, { intervals: [300] }).toBe(true);
    return (await where(page)).page;
}

test('a swipe made before the server has heard of the pages stays', async ({ page, world }) => {
    const wall = world.walls.alpha;
    await signIn(page, world.users.alice, '/walls');
    await slowConnection(page, DELAY);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/walls/${wall.id}`);
    const track = page.locator('.wall-carousel:not(.carousel-pending)');
    await expect(track).toBeVisible({ timeout: 30000 });
    expect((await where(page)).page, 'the wall opens on its third page').toBe(2);

    await track.hover();
    await page.mouse.wheel(390, 0);
    // Where the push comes to rest: WebKit carries one of this length a page further than Chromium.
    const rest = await restingPage(page);
    expect(rest).toBeGreaterThan(2);

    // Long enough for every call the server makes on the way to a live carousel.
    await page.waitForTimeout(DELAY * 8);
    expect(await where(page)).toEqual({ page: rest, off: 0, dot: rest, inert: false });
    await expect.poll(() => page.evaluate(() => [...document.querySelector('.wall-carousel').dataset.views.split('|')]
        .indexOf(new URLSearchParams(location.search).get('view') ?? ''))).toBe(rest);
});
