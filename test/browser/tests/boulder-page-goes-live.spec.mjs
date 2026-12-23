// A boulder page first arrives as finished HTML, then the live page takes over. Nothing may be taken away in between; but
// from one boulder to the next, the old one must not stand under the new address.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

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
            comments: document.querySelectorAll('.comments-section .comment-row').length,
            clips: document.querySelectorAll('.beta-section[open] .beta-tile-wrap').length,
            variants: document.querySelectorAll('.variants-card .variants-row').length,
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

test('the finished page stays until the live one is complete, votes and comments included', async ({ page, world }) => {
    const alpha = world.walls.alpha;
    const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
    await signIn(page, world.users.carol, boulder);
    await expect(page.locator('.vote-ask, .vote-said').first()).toBeVisible();
    const text = `There from the first picture on ${Date.now()}`;
    await page.locator('.comment-input').fill(text);
    await page.locator('.comment-submit').click();
    await expect(page.locator('.comments-section')).toContainText(text);
    await watch(page);
    await page.goto(boulder);

    await expect.poll(async () => (await states(page)).some(s => s.live)).toBe(true);
    const seen = await states(page);
    expect(seen.filter(s => s.loading || s.name === null)).toEqual([]);
    expect(seen.slice(seen.findIndex(s => s.card)).filter(s => !s.card)).toEqual([]);
    // While the first HTML comes in, its comments appear one by one: from the last of them on, all stay.
    const all = seen.at(-1).comments;
    expect(all).toBeGreaterThan(0);
    expect(seen.slice(seen.findIndex(s => s.comments === all)).filter(s => s.comments !== all)).toEqual([]);
});

test('the clips and the variants stay when the page goes live', async ({ page, world }) => {
    const wall = world.walls.variants.id;
    await signIn(page, world.users.vera, `/walls/${wall}?view=boulders&style=all`);
    await page.locator('.boulder-card', { hasText: 'Family parent' }).first().click();
    await expect(page).toHaveURL(/\/boulders\//);
    const boulder = page.url();
    await watch(page);
    await page.goto(boulder);

    await expect.poll(async () => (await states(page)).some(s => s.live && s.clips > 0 && s.variants > 0)).toBe(true);
    const seen = await states(page);
    for (const part of ['clips', 'variants']) {
        const all = seen.at(-1)[part];
        expect(all).toBeGreaterThan(0);
        expect(seen.slice(seen.findIndex(s => s[part] === all)).filter(s => s[part] !== all), part).toEqual([]);
    }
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

test('a tap that is saved while the live page still reads reaches it once it listens', async ({ page, world }) => {
    await signIn(page, world.users.carol, '/walls');
    const calls = await page.evaluate(async () => {
        const seen = [];
        const listener = name => ({ invokeMethodAsync: async method => { seen.push(`${name} ${method}`); } });
        const wait = ms => new Promise(done => setTimeout(done, ms));
        const actions = window.blocwerkOfflineActions;
        document.dispatchEvent(new CustomEvent('bw:offline-flushed'));
        await wait(3000);
        actions.registerRefresh(listener('read before the tap'), 3500);
        actions.registerRefresh(listener('read after the tap'), 100);
        actions.registerRefresh(listener('need not be told'));
        return seen;
    });

    expect(calls).toEqual(['read before the tap OnOfflineQueueFlushed']);
});

// Holds the live page back until open() is called, so that the finished HTML can be used first.
async function holdLive(page) {
    let open;
    const opened = new Promise(done => { open = done; });
    await page.route('**/_blazor/negotiate**', async route => {
        await opened;
        await route.continue();
    });
    return open;
}

for (const sent of [false, true]) {
    test(`a comment ${sent ? 'sent' : 'typed'} before the page is live is there afterwards`, async ({ page, world }) => {
        const alpha = world.walls.alpha;
        const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
        await signIn(page, world.users.carol, '/walls');
        await watch(page);
        const open = await holdLive(page);
        await page.goto(boulder);
        const box = page.locator('.comment-input');
        const text = `Early comment ${Date.now()}`;
        await box.pressSequentially(text);
        if (sent) {
            await page.locator('.comment-submit').click();
            await expect(box).toHaveValue('');
        }

        open();
        await expect.poll(async () => (await states(page)).some(s => s.live)).toBe(true);

        if (sent) {
            await expect(page.locator('.comments-section')).toContainText(text);
            await expect(box).toHaveValue('');
        } else {
            await expect(box).toHaveValue(text);
            await expect(box).toBeFocused();
        }
    });
}

test('somebody who has just tapped into the comment box is still in it once the page is live', async ({ page, world }) => {
    const alpha = world.walls.alpha;
    await signIn(page, world.users.carol, '/walls');
    await watch(page);
    const open = await holdLive(page);
    await page.goto(`/walls/${alpha.id}/boulders/${alpha.boulder}`);
    await page.locator('.comment-input').click();

    open();
    await expect.poll(async () => (await states(page)).some(s => s.live)).toBe(true);

    await expect(page.locator('.comment-input')).toBeFocused();
    await page.keyboard.type('Now');
    await expect(page.locator('.comment-input')).toHaveValue('Now');
});

// Every size the photo's box has while the page is drawn, from the first HTML until the script has measured the photo.
const watchBox = page => page.addInitScript(() => {
    const seen = window.__boxes = [];
    const look = () => {
        const box = document.querySelector('.boulder-detail .photo-viewport.photo-section');
        if (box && getComputedStyle(box).overflowY === 'auto') {
            const { width, height } = box.getBoundingClientRect();
            const size = `${Math.round(width)}x${Math.round(height)}`;
            if (seen.at(-1) !== size) {
                seen.push(size);
            }
        }
        requestAnimationFrame(look);
    };
    requestAnimationFrame(look);
});

for (const [width, shared] of [[390, false], [1280, false], [1280, true]]) {
    test(`the photo has its final size in the first HTML, ${width} wide${shared ? ', by a share link' : ''}`, async ({ page, world }) => {
        const alpha = world.walls.alpha;
        const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}${shared ? `/shared/${world.shareToken}` : ''}`;
        await page.setViewportSize({ width, height: 800 });
        // With a link nobody signs in: no panels then, the one photo of the wall.
        await (shared ? page.goto(boulder) : signIn(page, world.users.carol, boulder));
        // While the cookie notice shows, the photo makes room for it in a low window.
        await page.locator('.bw-consent button').click();
        await expect(page.locator('.bw-consent')).toBeHidden();
        await watchBox(page);
        await page.goto(boulder);

        const box = page.locator('.boulder-detail .photo-viewport.photo-section');
        await expect.poll(() => box.evaluate(b => b.style.getPropertyValue('--fit-aspect'))).not.toBe('');
        await page.waitForTimeout(500);
        expect(await page.evaluate(() => window.__boxes)).toHaveLength(1);
    });
}

for (const width of [390, 1280]) {
    test(`the box takes the shape of the photo somebody steps to, ${width} wide`, async ({ page, world }) => {
        const { id, boulder } = world.walls.shapes;
        await page.setViewportSize({ width, height: 800 });
        await signIn(page, world.users.hana, `/walls/${id}/boulders/${boulder}`);
        const box = page.locator('.boulder-detail .photo-viewport.photo-section');
        const shape = () => box.evaluate(b => {
            const { width: w, height: h } = b.getBoundingClientRect();
            return Math.round((w / h) * 10) / 10;
        });
        // The wide photo (2048 x 1024) holds more of the boulder and is on the left, the upright one (2048 x 2560) on the right.
        const right = page.locator('.boulder-detail .panel-arrow.right');
        const left = page.locator('.boulder-detail .panel-arrow.left');
        const onWide = async () => {
            await expect(right).toBeVisible();
            await expect(left).toHaveCount(0);
            await expect.poll(shape).toBe(2);
        };
        await onWide();
        // A tap before the page is live is lost.
        await clickUntil(right, () => expect(left).toBeVisible({ timeout: 1000 }));
        await expect(right).toHaveCount(0);
        await expect.poll(shape).toBe(0.8);
        await clickUntil(left, () => expect(right).toBeVisible({ timeout: 1000 }));
        await onWide();
    });
}

// A notice at the bottom takes its room from the photo. A move to another page keeps that room from the first picture on:
// without it the photo shrinks a moment later, and what stands below it moves away under the finger.
// The second boulder has no holds: its viewer asks for them first, and keeps the photo's place meanwhile.
// On a phone the styles stand below the comments, the clips and the variants, so they also tell whether those stay.
for (const [wall, user, name, width, height] of [
    ['shapes', 'hana', null, 1280, 720],
    ['styled', 'stella', 'Styled boulder 7', 1280, 720],
    ['styled', 'stella', 'Styled boulder 7', 390, 844],
    ['styled', 'stella', 'Styled boulder 7', 844, 390],
    ['variants', 'vera', 'Family parent', 1280, 720],
    ['variants', 'vera', 'Family parent', 390, 844]
]) {
    test(`with the cookie notice showing, nothing on a boulder moves after the step from the list (${wall}, ${width} x ${height})`, async ({ page, world }) => {
        const list = `/walls/${world.walls[wall].id}?view=boulders&style=all`;
        await page.setViewportSize({ width, height });
        await signIn(page, world.users[user], list);
        await expect(page.locator('.bw-consent')).toBeVisible();
        const room = () => page.evaluate(() => document.documentElement.style.getPropertyValue('--bw-banner-h'));
        await expect.poll(async () => parseInt(await room(), 10)).toBeGreaterThan(8);
        const before = await room();
        await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
        await page.evaluate(() => {
            const seen = window.__places = [];
            window.__looks = 0;
            const top = e => Math.round(e.getBoundingClientRect().top + scrollY);
            const look = () => {
                const send = document.querySelector('.boulder-detail .attempt-section .attempt-btn.send');
                const style = document.querySelector('.boulder-styles .style-pick[data-style="funky"]');
                if (send && style) {
                    const box = document.querySelector('.boulder-detail .photo-viewport.photo-section')?.getBoundingClientRect();
                    const photo = box ? `${Math.round(box.width)}x${Math.round(box.height)}` : 'none';
                    const place = `photo ${photo}, Send at ${top(send)}, style at ${top(style)}`;
                    window.__looks++;
                    if (seen.at(-1) !== place) {
                        seen.push(place);
                    }
                }
                requestAnimationFrame(look);
            };
            requestAnimationFrame(look);
        });

        await page.locator('.boulder-card', name ? { hasText: name } : {}).first().click();

        // Only the live page measures the photo.
        const photo = page.locator('.boulder-detail .photo-viewport.photo-section');
        await expect.poll(() => photo.evaluate(b => b.style.getPropertyValue('--fit-aspect'))).not.toBe('');
        // Half a second, and pictures in it: a busy machine can draw none for that long, and then nothing was looked at.
        const looks = () => page.evaluate(() => window.__looks);
        const live = await looks();
        await page.waitForTimeout(500);
        await expect.poll(looks).toBeGreaterThan(live + 5);
        expect(await page.evaluate(() => window.__places)).toHaveLength(1);
        await expect(page.locator('.bw-consent')).toBeVisible();
        expect(await room()).toBe(before);
    });
}
