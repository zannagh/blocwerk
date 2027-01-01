// The landing page on a phone: eight full screens, which snap one at a time under a finger, then ordinary scrolling
// (landing-phone.css).
// Every text is whole and on its screen, the cookie notice covers nothing that can be pressed, and every part can be
// reached, also without a script, with reduced motion and with large text. A wide window keeps the page it had.
import fs from 'node:fs';
import { test, expect } from '../harness/fixtures.mjs';
import { stateFile } from '../harness/environment.mjs';
import { pictures } from '../harness/pictures.mjs';
import { box, inside, open, goTo, coveredByNotice, PHONES, SCREENS, withNotice, flick } from '../harness/landing-phone.mjs';

const official = () => JSON.parse(fs.readFileSync(stateFile, 'utf8')).officialURL;

for (const [width, height] of PHONES) {
    test(`at ${width}x${height} every screen is whole and the notice covers nothing`, async ({ page }) => {
        await open(page, official(), width, height);
        await withNotice(page);
        await expect(page.locator('.lp-scene')).toHaveCount(SCREENS);
        for (let n = 1; n <= SCREENS; n++) {
            await goTo(page, n);
            for (const part of await page.locator(`#s${n} :is(h1, h2, h3, .lp-words p, .lp-dot, .lp-next, .lp-cta a)`).all()) {
                if (await part.isVisible()) {
                    await inside(page, part, `screen ${n}`);
                }
            }

            expect(await coveredByNotice(page, `#s${n}`), `the notice on screen ${n}`).toEqual([]);
        }

        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
    });
}

test('the holds say where one is and lead there, the arrow goes one on, and after the screens the page goes on', async ({ page }) => {
    await open(page, official(), 390, 844);
    await withNotice(page);
    await page.locator('.bw-consent-accept').click();
    for (let n = 1; n < SCREENS; n++) {
        await expect(page.locator(`#s${n} .lp-dot[aria-current="step"]`)).toHaveAttribute('aria-label', new RegExp(`^Screen ${n}:`));
        await page.locator(`#s${n} .lp-next`).click();
        await expect.poll(() => page.locator(`#s${n + 1}`).evaluate(e => Math.round(e.getBoundingClientRect().top))).toBe(0);
    }

    await page.locator(`#s${SCREENS} .lp-dot`).nth(3).click();
    await expect.poll(() => page.locator('#s4').evaluate(e => Math.round(e.getBoundingClientRect().top))).toBe(0);
    expect(new URL(page.url()).pathname).toBe('/');

    await goTo(page, SCREENS);
    await page.locator(`#s${SCREENS} .lp-next`).click();
    for (const name of ['Open source. Host it yourself.', 'For gym owners', 'Documentation', 'Roadmap']) {
        const heading = page.locator('.lp-tail').getByRole('heading', { name, exact: true });
        await heading.scrollIntoViewIfNeeded();
        await expect(heading).toBeInViewport();
    }

    // To the very end, and it stays there.
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
    await page.waitForTimeout(800);
    await expect(page.locator('.lp-foot a').last()).toBeInViewport();
});

test('on its side, a notch at either side: the notice covers neither the name nor the menu', async ({ page }) => {
    await open(page, official(), 844, 390);
    await withNotice(page);
    for (const inset of ['47px', '59px']) {
        await page.evaluate(value => {
            document.documentElement.style.setProperty('--lp-safe-l', value);
            document.documentElement.style.setProperty('--lp-safe-r', value);
        }, inset);
        expect(await coveredByNotice(page, '#s1'), `with insets of ${inset}`).toEqual([]);
        expect((await box(page.locator('.lp-mark'))).x).toBeGreaterThanOrEqual(Number.parseInt(inset, 10));
    }
});

for (const [width, height] of PHONES) {
    test(`at ${width}x${height} the open menu is not under the notice`, async ({ page }) => {
        await open(page, official(), width, height);
        await withNotice(page);
        await page.locator('.lp-menu summary').click();
        await expect(page.locator('.lp-menu nav a').first()).toBeVisible();
        expect(await coveredByNotice(page, '.lp-menu')).toEqual([]);
    });
}

test('the holds keep the query of the address, and a tap stays on the page', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(official() + '/?utm_source=x');
    await withNotice(page);
    await page.evaluate(() => { window.stayed = true; });
    await page.locator('#s1 .lp-dot').nth(1).click();
    await expect(page).toHaveURL(/\?utm_source=x#s2$/);
    expect(await page.evaluate(() => window.stayed), 'the page was not loaded anew').toBe(true);
});

const snapping = page => page.evaluate(() => getComputedStyle(document.documentElement).scrollSnapType);

/** The number of the screen that stands at the top of the window, 0 for none. */
const atTop = page => page.evaluate(() => [...document.querySelectorAll('.lp-scene')].findIndex(e => Math.abs(e.getBoundingClientRect().top) < 2) + 1);

// A mouse is also what somebody has who zooms a computer's window in far enough to get this layout.
for (const [text, size] of [['normal text', '100%'], ['text at 200 %', '200%']]) {
    test(`with a mouse and ${text}, small wheel steps get from the first screen to the footer`, async ({ page }) => {
        await open(page, official(), 375, 667);
        await withNotice(page);
        await page.addStyleTag({ content: `html { font-size: ${size} !important; }` });
        await page.mouse.move(187, 400);
        const down = () => page.evaluate(() => Math.round(scrollY));
        const end = await page.evaluate(() => document.documentElement.scrollHeight - innerHeight);
        const foot = page.locator('.lp-foot a').last();
        for (let step = 0, last = await down(); last < end - 1; step++) {
            await page.mouse.wheel(0, 120);
            await expect.poll(down, { message: `wheel step ${step + 1} moves on from ${last}`, timeout: 2000 }).toBeGreaterThan(last);
            // A snapping page would pull back after the step.
            await page.waitForTimeout(150);
            const now = await down();
            expect(now, `wheel step ${step + 1} stays beyond ${last}`).toBeGreaterThan(last);
            last = now;
        }

        await expect(foot).toBeInViewport();
    });
}

test.describe('with a finger', () => {
    test.use({ hasTouch: true, isMobile: true });

    test('the screens snap: a flick each, through all of them and on to the footer', async ({ page, browserName }) => {
        await open(page, official(), 390, 844);
        await withNotice(page);
        expect(await snapping(page)).toBe('y mandatory');
        for (let n = 2; n <= SCREENS; n++) {
            await flick(page, browserName);
            await expect.poll(() => atTop(page), `screen ${n}`).toBe(n);
            await page.waitForTimeout(400);
        }

        const foot = page.locator('.lp-foot a').last();
        await expect(async () => {
            await flick(page, browserName);
            await expect(foot).toBeInViewport({ timeout: 900 });
        }).toPass();
    });

    test('with text at 200 % a screen taller than the window can be read to its end and left', async ({ page, browserName }) => {
        await open(page, official(), 375, 667);
        await withNotice(page);
        await page.addStyleTag({ content: 'html { font-size: 200% !important; }' });
        const tall = await page.evaluate(() => [...document.querySelectorAll('.lp-scene')]
            .findIndex((e, i, all) => i < all.length - 1 && e.getBoundingClientRect().height > innerHeight + 40) + 1);
        expect(tall, 'a screen taller than the window').toBeGreaterThan(0);
        await goTo(page, tall);
        const end = await page.locator(`#s${tall}`).evaluate(e => e.offsetTop + e.offsetHeight - innerHeight);
        await page.evaluate(top => window.scrollTo({ top, behavior: 'instant' }), end);
        await page.waitForTimeout(800);
        expect(await page.evaluate(() => Math.round(scrollY)), 'its end can be stayed at').toBeGreaterThanOrEqual(end - 2);
        await flick(page, browserName);
        await expect.poll(() => atTop(page)).toBe(tall + 1);
    });

    test('with reduced motion nothing snaps', async ({ page }) => {
        await page.emulateMedia({ reducedMotion: 'reduce' });
        await open(page, official(), 390, 844);
        expect(await snapping(page)).toBe('none');
    });
});

test('the faults the page had on a phone are gone', async ({ page }) => {
    await open(page, official(), 390, 844);
    await withNotice(page);
    await page.locator('.bw-consent-accept').click();
    expect(await page.locator('.lp-hero .photo').evaluate(e => Number(getComputedStyle(e).opacity))).toBe(1);
    await expect(page.locator('.lp-values')).toBeHidden();
    await goTo(page, 2);
    expect((await box(page.locator('#s2 img').first())).width, 'the labels in the pictures can be read').toBeGreaterThan(600);

    // The gym's map is between the bar and the words, not behind them.
    await page.setViewportSize({ width: 375, height: 667 });
    await goTo(page, 6);
    const picture = await box(page.locator('#s6 img:visible'));
    const [from, to] = (await page.locator('#s6').getAttribute('data-focus')).split(' ').map(Number);
    const scale = picture.width / 1206;
    expect(picture.y + from * scale).toBeGreaterThanOrEqual((await box(page.locator('.lp-bar'))).bottom - 1);
    expect(picture.y + to * scale).toBeLessThanOrEqual((await box(page.locator('#s6 h3'))).y);
});

test.describe('without a script', () => {
    test.use({ javaScriptEnabled: false });

    test('the screens are there and the links lead from one to the next', async ({ page }) => {
        await open(page, official(), 390, 844);
        await expect(page.locator('.lp-scene')).toHaveCount(SCREENS);
        await page.locator('#s1 .lp-next').click();
        await expect(page).toHaveURL(/#s2$/);
        await expect(page.locator('#s2 h2')).toBeInViewport();
        await page.locator('.lp-menu summary').click();
        await expect(page.locator('.lp-menu').getByRole('link', { name: 'For gym owners' })).toBeVisible();
    });
});

test('headings and pictures read in order', async ({ page }) => {
    await open(page, official(), 390, 844);
    // The page may be exchanged under a look, so the whole look is taken again until it holds.
    await expect(async () => {
        const levels = await page.locator('.lp main :is(h1, h2, h3)').evaluateAll(all => all.filter(h => h.offsetParent).map(h => Number(h.tagName[1])));
        expect(levels[0]).toBe(1);
        expect(levels.every((level, i) => i === 0 || level <= levels[i - 1] + 1), levels.join(' ')).toBe(true);
        const alts = await page.locator('.lp main img:visible').evaluateAll(all => all.map(i => ({ alt: i.getAttribute('alt'), stage: !!i.closest('.lp-stage') })));
        expect(alts.length, 'pictures are shown').toBeGreaterThan(0);
        expect(alts.filter(i => !i.stage).every(i => i.alt?.length > 10), JSON.stringify(alts)).toBe(true);
    }).toPass({ timeout: 15000 });
});

test('with text at 200 % nothing is cut off', async ({ page }) => {
    await open(page, official(), 390, 844);
    await page.addStyleTag({ content: 'html { font-size: 200% !important; }' });
    for (let n = 1; n <= SCREENS; n++) {
        // A screen that is being exchanged has nothing on it, so the look says what it saw too.
        await expect.poll(() => page.locator(`#s${n}`).evaluate(scene => {
            const room = scene.getBoundingClientRect();
            const parts = [...scene.querySelectorAll('h1, h2, h3, .lp-words p, .lp-dot, .lp-next, .lp-cta a')]
                .filter(part => part.offsetParent);
            const cut = parts
                .filter(part => {
                    const r = part.getBoundingClientRect();
                    return r.top < room.top - 1 || r.bottom > room.bottom + 1 || r.left < -1 || r.right > room.right + 1;
                })
                .map(part => part.textContent.trim() || part.getAttribute('aria-label'));
            return { seen: parts.length > 0, cut };
        }), { message: `screen ${n}` }).toEqual({ seen: true, cut: [] });
    }

    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
});

test('from 701 px on the top bar shows all five links whole', async ({ page }) => {
    for (const width of [701, 768, 1000]) {
        await open(page, official(), width, 900);
        await expect.poll(() => page.locator('.lp-tabs').evaluate(tabs => {
            const room = tabs.getBoundingClientRect();
            const links = [...tabs.querySelectorAll('a')];
            const cut = links
                .filter(a => a.getBoundingClientRect().left < room.left - 1 || a.getBoundingClientRect().right > room.right + 1)
                .map(a => a.textContent.trim());
            return { links: links.length, cut };
        }), { message: `at ${width} px` }).toEqual({ links: 5, cut: [] });
    }
});

test('a wide window keeps its page: no screens, the statements side by side, the tabs', async ({ page }) => {
    await open(page, official(), 1440, 900);
    // The first photo was hardly there on a wide window too.
    await expect.poll(() => page.locator('.lp-hero .photo').evaluate(e => Number(getComputedStyle(e).opacity))).toBeGreaterThanOrEqual(0.6);
    await expect(page.locator('.lp-where').first()).toBeHidden();
    await expect(page.locator('.lp-menu')).toBeHidden();
    await expect(page.locator('.lp-tabs')).toBeVisible();
    await expect(page.locator('.lp-values div').first()).toBeVisible();
    expect(await page.evaluate(() => getComputedStyle(document.documentElement).scrollSnapType)).toBe('none');
    await pictures(page, 1440)('landing-wide');
});
