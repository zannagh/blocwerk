// Tapping a row in a carousel's list (a boulder on the wall page, an activity on the activity page) must go straight to
// that page: no frame in which the carousel has moved to another of its pages (the boulder list used to jump to the
// wall overview, the "wall home" flash, before the boulder showed).
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone SE (3rd gen)' });

// What is on screen in every animation frame, and every carousel page the track ever reaches (a scroll event catches a
// move that is replaced before the next frame).
function installSampler() {
    window.__bwSeen = [];
    const note = () => {
        const el = document.querySelector('.wall-carousel');
        window.__bwSeen.push(el && el.clientWidth > 0 ? Math.round(el.scrollLeft / el.clientWidth) : null);
    };
    const tick = () => { note(); requestAnimationFrame(tick); };
    document.addEventListener('scroll', note, { capture: true, passive: true });
    requestAnimationFrame(tick);
}

async function tapRow(page, server, user, { list, listPage, row, arrived }) {
    await signIn(page, user, list);
    await page.addInitScript(installSampler);
    await page.goto(list);
    const link = page.locator('.wall-carousel:not(.carousel-pending) > .wall-page').nth(listPage).locator(row).first();
    await expect(link).toBeInViewport();
    const href = await link.getAttribute('href');
    // A next page that takes a moment, as on a phone network: whatever the list does meanwhile gets painted.
    await server.faults([{ path: href.split('?')[0], delay: 700 }]);

    await page.evaluate(() => { window.__bwSeen = []; });
    await link.tap();
    await expect(page.locator(arrived)).toBeVisible();
    await page.waitForTimeout(500);

    const seen = await page.evaluate(() => window.__bwSeen);
    expect(seen.filter(p => p !== null && p !== listPage), 'carousel pages shown other than the list').toEqual([]);
}

test('a boulder tapped in the list opens with no frame of another wall page in between', async ({ page, world, server }) => {
    await tapRow(page, server, world.users.alice, {
        list: `/walls/${world.walls.alpha.id}?view=boulders&style=all`, listPage: 3, row: '.boulder-card',
        arrived: '.boulder-detail h1'
    });
});

test('an activity tapped in the list opens with no frame of the activity graph in between', async ({ page, world, server }) => {
    await tapRow(page, server, world.users.alice, {
        list: '/activity?view=list', listPage: 1, row: 'a.activity-row', arrived: '.activity-detail'
    });
});
