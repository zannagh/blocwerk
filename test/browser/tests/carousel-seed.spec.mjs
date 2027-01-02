// A wall's page tells the server's page to the track only after it watches it. A scroll no hand made (a click that scrolls
// its target into view) can settle in between: the page on screen must stay usable.
import { test, expect, signIn } from '../harness/fixtures.mjs';

async function openWall(page, world, query = '') {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}${query}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible({ timeout: 60000 });
    await page.waitForFunction(() => document.querySelector('.wall-carousel')?._bwCarousel?.reported >= 0);
    await page.waitForLoadState('networkidle');
    return page.locator('.wall-carousel');
}

/** The page on screen, and whether it is inert. */
const onScreen = track => track.evaluate(el => {
    const current = window.wallCarousel.currentPage(el);
    return [current, el.children[current].inert];
});

test('a track that settled elsewhere before the server seeds its page keeps that page', async ({ page, world }) => {
    const track = await openWall(page, world);
    await track.evaluate(el => window.wallCarousel.scrollToPage(el, 0, false));
    await page.waitForFunction(() => document.querySelector('.wall-carousel')._bwCarousel.reported === 0);

    // The call as the component makes it after it watches the track, arriving late.
    const seeded = await track.evaluate(el => window.wallCarousel.seedPage(el, 2));

    expect.soft(seeded).toBe(0);
    await page.waitForTimeout(1000);
    expect(await onScreen(track)).toEqual([0, false]);
});

const addresses = [
    { query: '', at: 2, name: 'without a view' },
    { query: '?view=settings', at: 0, name: 'with ?view=settings' },
    { query: '?view=boulders', at: 3, name: 'with ?view=boulders' },
];

for (const { query, at, name } of addresses) {
    test(`a wall opened ${name} rests on that page, which is usable`, async ({ page, world }) => {
        const track = await openWall(page, world, query);

        expect(await onScreen(track)).toEqual([at, false]);
    });
}

// The other order: the scroll comes to rest before the track is watched, so no settle ever tells of it.
function scrollToSettingsBeforeWatched() {
    let carousel;
    Object.defineProperty(window, 'wallCarousel', {
        configurable: true,
        get: () => carousel,
        set(value) {
            carousel = value;
            const observe = value.observe;
            value.observe = async function (el, dotNet) {
                el.children[0].querySelector('summary').scrollIntoView({ block: 'nearest', inline: 'nearest' });
                // Its scroll events are over before anybody listens.
                await new Promise(resolve => setTimeout(resolve, 600));
                window.__bwEarlyScroll = [this.currentPage(el), Boolean(el._bwCarousel)];
                return observe.call(this, el, dotNet);
            };
        },
    });
}

test('a scroll that rested before the track was watched leaves the page on screen usable', async ({ page, world }) => {
    await page.addInitScript(scrollToSettingsBeforeWatched);
    const track = await openWall(page, world);

    expect(await page.evaluate(() => window.__bwEarlyScroll), 'it scrolled before the watch').toEqual([0, false]);
    await expect.poll(() => onScreen(track)).toEqual([2, false]);
    await expect(page.getByRole('button', { name: 'Page 3', exact: true })).toHaveClass(/active/);

    const settings = page.locator('details:has(> summary h2:text-is("Wall Settings"))');
    await settings.locator('> summary').click({ timeout: 10000 });
    await expect(settings).toHaveAttribute('open', '');
    await expect.poll(() => onScreen(track)).toEqual([0, false]);
});
