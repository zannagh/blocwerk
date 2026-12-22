// A boulder page first arrives as finished HTML, then the live page takes over. Nothing may be taken away in between; but
// from one boulder to the next, the old one must not stand under the new address.
import { test, expect, signIn } from '../harness/fixtures.mjs';

// Every state of the page a visitor could see, from the first HTML on.
const watch = page => page.addInitScript(() => {
    let first = null;
    let last = '';
    const look = () => {
        const shown = document.querySelector('.boulder-detail');
        first ??= shown;
        const state = {
            live: shown !== null && shown !== first,
            loading: document.querySelector('p.loading') !== null,
            card: document.querySelector('.vote-ask, .vote-said') !== null,
            name: shown?.querySelector('h1')?.textContent.trim() ?? null
        };
        if (first && JSON.stringify(state) !== last) {
            last = JSON.stringify(state);
            (window.__states ??= []).push(state);
        }
    };
    new MutationObserver(look).observe(document, { childList: true, subtree: true });
});
const states = page => page.evaluate(() => window.__states ?? []);

test('the finished page stays until the live one is complete, votes included', async ({ page, world }) => {
    const alpha = world.walls.alpha;
    const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
    await signIn(page, world.users.carol, boulder);
    await expect(page.locator('.vote-ask, .vote-said').first()).toBeVisible();
    await watch(page);
    await page.goto(boulder);

    await expect.poll(async () => (await states(page)).some(s => s.live)).toBe(true);
    const seen = await states(page);
    expect(seen.filter(s => s.loading || s.name === null)).toEqual([]);
    expect(seen.slice(seen.findIndex(s => s.card)).filter(s => !s.card)).toEqual([]);
});

test('on the way to the next boulder the old one goes at once', async ({ page, world }) => {
    const wall = world.walls.variants.id;
    await signIn(page, world.users.vera, `/walls/${wall}?view=boulders&style=all`);
    await watch(page);
    await page.goto(`/walls/${wall}?view=boulders&style=all`);
    await page.locator('.boulder-card', { hasText: 'Family parent' }).first().click();
    await expect.poll(async () => (await states(page)).some(s => s.live && s.name === 'Family parent')).toBe(true);
    await page.evaluate(() => { window.__states = []; });

    await page.locator('.boulder-detail a', { hasText: 'Family easy' }).first().click();

    await expect.poll(async () => (await states(page)).some(s => s.name === 'Family easy')).toBe(true);
    expect((await states(page)).some(s => s.loading)).toBe(true);
});
