// Turning a phone to landscape and back on a carousel page (the boulder list, the wall overview) must leave the track
// on the page it was on: same slide, same dot, same ?view=. The browser re-snaps the mandatory track against the new
// page width before any resize signal arrives, and WebKit's `scrollend` for that snap used to be measured as a swipe:
// 3 x 390px is 1.95 pages of 600px, so the list "became" the overview and that was reported to the server for good.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.use({ phone: 'iPhone 13' });

test.afterEach(({ page }) => leaveEditors(page));

const PORTRAIT = { width: 390, height: 664 };
const LANDSCAPE = { width: 844, height: 390 };

function track(page) {
    return page.evaluate(() => {
        const el = document.querySelector('.wall-carousel');
        const dots = [...document.querySelectorAll('.carousel-dots .dot')];
        return {
            page: Math.round(el.scrollLeft / el.clientWidth),
            offPage: Math.abs(el.scrollLeft - Math.round(el.scrollLeft / el.clientWidth) * el.clientWidth),
            dot: dots.findIndex(d => d.classList.contains('active')),
            url: location.pathname + location.search,
            stage: !!document.querySelector('.bw-stage-overlay'),
            inert: [...el.children].map(p => p.inert)
        };
    });
}

async function expectOn(page, index, url) {
    await expect.poll(async () => {
        const t = await track(page);
        return t.offPage <= 1 ? t.page : -1;
    }, { message: 'the track resting on the page it was on' }).toBe(index);
    const t = await track(page);
    expect(t.dot).toBe(index);
    expect(t.url).toBe(url);
    // Only the page on screen is live (#214's inert pages): a rotation must not leave the wrong one tappable.
    await expect.poll(async () => (await track(page)).inert.map((x, i) => x === (i !== index)).every(Boolean)).toBe(true);
    // A rotation never brings up the landscape takeover on a carousel page: that is only ever opened by its button.
    expect(t.stage).toBe(false);
}

for (const index of [1, 2, 3]) {
    test(`rotating to landscape and back keeps carousel page ${index + 1}`, async ({ page, world }) => {
        const wall = world.walls.beta;
        await page.setViewportSize(PORTRAIT);
        await signIn(page, world.users.alice, `/walls/${wall.id}`);
        await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
        await page.getByRole('button', { name: `Page ${index + 1}`, exact: true }).click();
        await expect.poll(async () => (await track(page)).offPage <= 1 && (await track(page)).page === index).toBe(true);
        await page.waitForTimeout(600);
        const url = (await track(page)).url;

        await page.setViewportSize(LANDSCAPE);
        await page.waitForTimeout(900);
        await expectOn(page, index, url);

        await page.setViewportSize(PORTRAIT);
        await page.waitForTimeout(900);
        await expectOn(page, index, url);

        // Still a working carousel afterwards: a dot moves it, and the list's own scroll is untouched.
        await page.getByRole('button', { name: 'Page 4', exact: true }).click();
        await expect(page).toHaveURL(/\?view=boulders$/);
        await expect(page.locator('.wall-carousel > .wall-page').nth(3).locator('.style-card').first()).toBeInViewport();
    });
}

// Editing freezes the track (no snapping, no dots), so nothing but the resize itself can put the page back.
test('turning the phone while the wall is edited keeps the photo on screen', async ({ page, world }) => {
    const rest = async (width) => {
        await expect.poll(async () => {
            const t = await track(page);
            // Against the track: in landscape the track itself is centred, with a margin beside it.
            const left = await page.evaluate(() => {
                const edited = document.querySelector('.bw-toolbar').closest('.wall-page');
                return edited.getBoundingClientRect().left - edited.closest('.wall-carousel').getBoundingClientRect().left;
            });
            return { offPage: t.offPage <= 1, page: t.page, left: Math.round(left), width: await page.evaluate(() => innerWidth) };
        }, { message: 'the edited page filling the track' }).toEqual({ offPage: true, page: start.page, left: 0, width });
    };
    await page.setViewportSize(PORTRAIT);
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await page.waitForTimeout(600);
    const start = await track(page);
    expect(start.page, 'a page with others before it, or turning could not move it').toBeGreaterThan(0);

    await page.setViewportSize(LANDSCAPE);
    await page.waitForTimeout(900);
    await rest(LANDSCAPE.width);
    await page.screenshot({ path: '.out/shots/edit-turned-landscape.png' });

    await page.setViewportSize(PORTRAIT);
    await page.waitForTimeout(900);
    await rest(PORTRAIT.width);
    await page.screenshot({ path: '.out/shots/edit-turned-portrait.png' });
    expect((await track(page)).url).toBe(start.url);
});

// The pencil within half a second of a swipe: the page the swipe left is still the remembered one then.
test('editing right after a swipe, then turning the phone, stays on the edited page', async ({ page, world }) => {
    await page.setViewportSize(PORTRAIT);
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await page.waitForTimeout(600);
    const pages = await page.evaluate(() => {
        // The track itself, so that the lock falls between the swipe and its settle on every run.
        const el = document.querySelector('.wall-carousel');
        const from = Math.round(el.scrollLeft / el.clientWidth);
        el.style.scrollSnapType = 'none';
        el.scrollLeft = (from - 1) * el.clientWidth;
        window.wallCarousel.setLocked(el, true);
        return { from, remembered: el._bwCarousel.page };
    });
    expect(pages.remembered).toBe(pages.from - 1);

    await page.setViewportSize(LANDSCAPE);
    await page.waitForTimeout(900);
    const t = await track(page);
    expect({ page: t.page, offPage: t.offPage <= 1 }).toEqual({ page: pages.from - 1, offPage: true });
});

// Regression guard, not a reproduction: this passes without the fix too. It pins the recovery path (a resize re-snaps
// to the remembered page whatever the pixels say) so a later change to the settle cannot lose it.
test('guard: a track left between pages by a resize is put back on its page', async ({ page, world }) => {
    const wall = world.walls.beta;
    await page.setViewportSize(PORTRAIT);
    await signIn(page, world.users.alice, `/walls/${wall.id}?view=boulders`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await page.waitForTimeout(600);
    // Narrower and back, with the track nudged off its page in between: the remembered page wins over the pixels.
    await page.setViewportSize({ width: 360, height: 664 });
    await page.evaluate(() => { const el = document.querySelector('.wall-carousel'); el.style.scrollSnapType = 'none'; el.scrollLeft -= 140; });
    await page.evaluate(() => { document.querySelector('.wall-carousel').style.scrollSnapType = ''; });
    await page.setViewportSize(PORTRAIT);
    await page.waitForTimeout(900);
    await expectOn(page, 3, `/walls/${wall.id}?view=boulders`);
});
