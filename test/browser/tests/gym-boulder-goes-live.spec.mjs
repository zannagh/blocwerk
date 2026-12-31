// A gym section's boulder page arrives as finished HTML, then the live page takes its place. Nobody's name may change then,
// and what is below the comments stays where it is.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

const names = page => page.locator('.comment-author').allTextContents();

/** Notes each new place where the clips below the comments begin, with the parts of the page, until `stop`. */
const watchPlace = page => page.evaluate(() => {
    window.__places = [];
    const step = () => {
        const below = document.querySelector('.beta-section');
        const at = below ? Math.round(below.getBoundingClientRect().top + window.scrollY) : null;
        if (window.__places.at(-1)?.at !== at) {
            const parts = [...document.querySelectorAll('.gym-page > *')]
                .map(part => part.className.split(' ')[0] + ':' + Math.round(part.getBoundingClientRect().height)).join(' ');
            window.__places.push({ at, parts });
        }
        window.__watch = requestAnimationFrame(step);
    };
    step();
});

/** Somebody else votes against the grade and writes why, so that the page has a discussion card. Answers how to undo it. */
async function disputeTheGrade(browser, baseURL, world, address) {
    const context = await browser.newContext({ baseURL, viewport: { width: 390, height: 844 } });
    const page = await context.newPage();
    await signIn(page, world.users.finn, address);
    const talk = page.locator('.grade-talk');
    await clickUntil(page.locator('.vote-ask button.vote-choice').first(), () => expect(talk).toBeVisible({ timeout: 2000 }));
    await talk.getByPlaceholder('Say why you think so…').fill('Further than it looks');
    await talk.getByRole('button', { name: 'Post' }).click();
    await expect(talk.getByText('Further than it looks')).toBeVisible();
    return async () => {
        await page.getByRole('button', { name: 'Change', exact: true }).click();
        await page.getByRole('button', { name: 'Take my vote back' }).click();
        await expect(talk).toHaveCount(0);
        await context.close();
    };
}

// Also after a failure: the specs that follow share the world.
let settle;
test.afterEach(async () => {
    await settle?.();
    settle = undefined;
});

test('the names under the comments are the same before and after the page is live', async ({ page, world, browser, baseURL }) => {
    const { gym } = world;
    const address = `/gyms/${gym.id}/boulders/${gym.boulders.climbed}`;
    settle = await disputeTheGrade(browser, baseURL, world, address);
    await signIn(page, world.users.hugo, '/gyms');
    await openFirstHtml(page, address);
    const first = await names(page);
    expect(first.length, 'the first picture has comments').toBeGreaterThan(0);
    await watchPlace(page);

    await goLive(page);
    // The buttons of a live page: its comments are read by now.
    await expect(page.locator('.comment-row .delete-btn, .comment-row summary').first()).toBeVisible();
    await page.waitForLoadState('networkidle');

    expect.soft(await names(page)).toEqual(first);
    const places = await page.evaluate(() => (cancelAnimationFrame(window.__watch), window.__places));
    expect(places.map(place => place.at), `what is below the comments keeps its place: ${JSON.stringify(places)}`).toHaveLength(1);
});

// A tap inside the app draws the finished page first too: its names are the ones that stay.
test('the names stay when the boulder is reached from inside the app', async ({ page, world }) => {
    const { gym } = world;
    await signIn(page, world.users.hugo, `/gyms/${gym.id}/sections/${gym.sections.Cave}`);
    await page.waitForLoadState('networkidle');
    await page.evaluate(() => {
        window.__names = [];
        const note = () => {
            const now = JSON.stringify([...document.querySelectorAll('.comment-author')].map(a => a.textContent));
            if (now !== '[]' && window.__names.at(-1) !== now) {
                window.__names.push(now);
            }
        };
        new MutationObserver(note).observe(document, { subtree: true, childList: true, characterData: true });
    });

    await page.locator(`a[href$="/boulders/${gym.boulders.climbed}"]`).first().click();
    await expect(page.locator('.comment-row .delete-btn, .comment-row summary').first()).toBeVisible();
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(1000);

    expect(await page.evaluate(() => window.__names)).toHaveLength(1);
});
