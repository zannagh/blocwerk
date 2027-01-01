// The landing page on a phone: eight full screens that snap one at a time, then ordinary scrolling (landing-phone.css).
// Every text is whole and on its screen, the cookie notice covers nothing that can be pressed, and every part can be
// reached, also without a script, with reduced motion and with large text. A wide window keeps the page it had.
import fs from 'node:fs';
import { test, expect } from '../harness/fixtures.mjs';
import { stateFile } from '../harness/environment.mjs';
import { pictures } from '../harness/pictures.mjs';
import { box, inside, open, goTo, coveredByNotice, PHONES, SCREENS, withNotice } from '../harness/landing-phone.mjs';

const official = () => JSON.parse(fs.readFileSync(stateFile, 'utf8')).officialURL;

for (const [width, height] of PHONES) {
    test(`at ${width}x${height} every screen is whole and the notice covers nothing`, async ({ page }) => {
        await open(page, official(), width, height);
        await withNotice(page);
        await expect(page.locator('.bw-consent-accept')).toBeVisible();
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

    // To the very end, and it stays there: the snapping does not pull back.
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
    await page.waitForTimeout(800);
    await expect(page.locator('.lp-foot a').last()).toBeInViewport();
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

test('with reduced motion nothing snaps, and headings and pictures read in order', async ({ page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await open(page, official(), 390, 844);
    expect(await page.evaluate(() => getComputedStyle(document.documentElement).scrollSnapType)).toBe('none');
    const levels = await page.locator('.lp main :is(h1, h2, h3)').evaluateAll(all => all.filter(h => h.offsetParent).map(h => Number(h.tagName[1])));
    expect(levels[0]).toBe(1);
    expect(levels.every((level, i) => i === 0 || level <= levels[i - 1] + 1), levels.join(' ')).toBe(true);
    const alts = await page.locator('.lp main img:visible').evaluateAll(all => all.map(i => ({ alt: i.getAttribute('alt'), stage: !!i.closest('.lp-stage') })));
    expect(alts.filter(i => !i.stage).every(i => i.alt?.length > 10), JSON.stringify(alts)).toBe(true);
});

test('with text at 200 % nothing is cut off', async ({ page }) => {
    await open(page, official(), 390, 844);
    await page.addStyleTag({ content: 'html { font-size: 200% !important; }' });
    for (let n = 1; n <= SCREENS; n++) {
        const cut = await page.locator(`#s${n}`).evaluate(scene => {
            const room = scene.getBoundingClientRect();
            return [...scene.querySelectorAll('h1, h2, h3, .lp-words p, .lp-dot, .lp-next, .lp-cta a')]
                .filter(part => part.offsetParent)
                .filter(part => {
                    const r = part.getBoundingClientRect();
                    return r.top < room.top - 1 || r.bottom > room.bottom + 1 || r.left < -1 || r.right > room.right + 1;
                })
                .map(part => part.textContent.trim() || part.getAttribute('aria-label'));
        });
        expect(cut, `screen ${n}`).toEqual([]);
    }

    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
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
