// A visitor's boulder page has a member's buttons: each tap brings the pill, sends nothing and queues nothing.
// BW_PICTURES names a folder that gets pictures of it.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const WORDS = {
    log: 'to log this climb.', vote: 'to vote on the grade.', rate: 'to rate this boulder.', comment: 'to comment.',
    video: 'to add a beta video.', save: 'to save this boulder.', add: 'to add a boulder.', filter: 'to use your own filters.',
};

const pill = page => page.locator('.visitor-pill.open');

/** What waits in the offline queue; the database is not made where there is none. */
const queued = page => page.evaluate(async () => {
    if (!(await indexedDB.databases()).some(d => d.name === 'blocwerk-offline')) {
        return 0;
    }
    const db = await new Promise(done => { indexedDB.open('blocwerk-offline').onsuccess = e => done(e.target.result); });
    const count = db.objectStoreNames.contains('actions')
        ? await new Promise(done => { db.transaction('actions').objectStore('actions').count().onsuccess = e => done(e.target.result); })
        : 0;
    db.close();
    return count;
});

async function pressAll(page) {
    const sent = [];
    const watch = request => { if (request.method() !== 'GET') { sent.push(`${request.method()} ${request.url()}`); } };
    page.on('request', watch);
    const marked = page.locator('[data-visitor]:visible');
    const kinds = new Set();
    for (let i = 0; i < await marked.count(); i++) {
        const button = marked.nth(i);
        const kind = await button.getAttribute('data-visitor');
        kinds.add(kind);
        await button.click();
        await expect(pill(page)).toContainText(WORDS[kind]);
        await page.keyboard.press('Escape');
        await expect(pill(page)).toHaveCount(0);
    }
    page.off('request', watch);
    expect(sent).toEqual([]);
    expect(await queued(page)).toBe(0);
    return [...kinds].sort();
}

async function clearOfTheBar(page) {
    await page.locator('[data-visitor="log"]').first().click();
    await expect(pill(page)).toBeVisible();
    await page.waitForTimeout(300);
    const [box, bar] = [await pill(page).boundingBox(), await page.locator('.bw-tabbar').boundingBox()];
    expect(box.y + box.height).toBeLessThanOrEqual(bar.y);
    await page.keyboard.press('Escape');
}

async function signInLeadsBack(page, back) {
    await page.locator('[data-visitor="log"]').first().click();
    await pill(page).getByRole('link', { name: 'Sign in' }).click();
    await expect(page).toHaveURL(new RegExp(`returnUrl=${encodeURIComponent(back)}`));
}

/** The wall of its own, made public by its owner for the time of a test. */
async function setPublic(browser, world, open) {
    const context = await browser.newContext();
    const page = await context.newPage();
    await signIn(page, world.users.pella, `/walls/${world.walls.open.id}?view=settings`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    const make = page.getByRole('button', { name: 'Make this wall public…' });
    const unmake = page.getByRole('button', { name: 'Make this wall private' });
    await expect(make.or(unmake)).toBeVisible();
    if (open && await make.isVisible()) {
        const card = page.locator('.public-wall-card');
        await clickUntil(make, () => expect(card.getByRole('checkbox').first()).toBeVisible({ timeout: 1000 }));
        for (const box of await card.getByRole('checkbox').all()) {
            await box.check();
        }
        await page.getByRole('button', { name: 'Make this wall public', exact: true }).click();
        await expect(unmake).toBeVisible();
    } else if (!open && await unmake.isVisible()) {
        await clickUntil(unmake, () => expect(make).toBeVisible({ timeout: 1000 }));
    }
    await context.close();
}

const shoot = async (page, name, width, scheme) => {
    if (process.env.BW_PICTURES) {
        await page.emulateMedia({ colorScheme: scheme });
        await page.waitForTimeout(600);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${scheme}.png`) });
    }
};

async function pictureWithPill(page, url, name) {
    for (const [width, height, scheme] of [[390, 844, 'light'], [390, 844, 'dark'], [1280, 800, 'light']]) {
        await page.setViewportSize({ width, height });
        await page.goto(url);
        const log = page.locator('[data-visitor="log"]').first();
        await clickUntil(log, () => expect(pill(page)).toBeVisible({ timeout: 1000 }));
        await shoot(page, name, width, scheme);
    }
}

async function gymBoulder(page, world) {
    const gym = world.mapGyms.floors;
    await page.goto(`/public/gyms/${gym.id}/sections/${gym.sections.Mushroom}`);
    const href = await page.locator('.public-boulder-row').first().getAttribute('href');
    await page.goto(href);
    return href;
}

test('a gym\'s boulder, signed out: every button brings the pill and sends nothing', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const href = await gymBoulder(page, world);
    await page.waitForLoadState('networkidle');
    expect(await pressAll(page)).toEqual(['comment', 'log', 'rate', 'video', 'vote']);
    for (const width of [320, 390]) {
        await page.setViewportSize({ width, height: 700 });
        await clearOfTheBar(page);
    }
    await pictureWithPill(page, href, 'gym-boulder');
    await signInLeadsBack(page, href.replace('/public', ''));
});

test('a public wall\'s boulder and list, signed out: every button brings the pill and sends nothing', async ({ page, browser, world }) => {
    test.setTimeout(120000);
    await setPublic(browser, world, true);
    try {
        const wall = world.walls.open.id;
        await page.setViewportSize({ width: 390, height: 844 });
        const all = `/walls/${wall}?view=boulders&style=all`;
        // The set of public walls is shared and read again every few seconds.
        await expect.poll(async () => (await page.request.get(`/public/walls/${wall}`)).status(), { timeout: 30000 }).toBe(200);
        await page.goto(`/public/walls/${wall}`);
        const still = await page.locator(`a[href^="/public/walls/${wall}/boulders/"]`).first().getAttribute('href');
        const live = still.replace('/public', '');
        const kinds = ['comment', 'log', 'rate', 'save', 'video', 'vote'];

        for (const url of [still, live]) {
            await page.goto(url);
            await page.waitForLoadState('networkidle');
            expect(await pressAll(page)).toEqual(kinds);
            await expect(page.locator('.visitor-pill-text')).toBeEmpty();
        }
        for (const width of [320, 390]) {
            await page.setViewportSize({ width, height: 700 });
            await page.goto(still);
            await clearOfTheBar(page);
        }

        await page.setViewportSize({ width: 390, height: 844 });
        await page.goto(all);
        await page.waitForLoadState('networkidle');
        const add = page.locator('[data-visitor="add"]:visible').first();
        await clickUntil(add, () => expect(pill(page)).toContainText(`${WORDS.add} The wall's admins then let you in.`, { timeout: 1000 }));
        await shoot(page, 'wall-page', 390, 'light');
        // The list is one page of a carousel whose other pages are inert: the pill must still take a tap here.
        await pill(page).getByRole('link', { name: 'Sign in' }).click();
        await expect(page).toHaveURL(new RegExp(`returnUrl=${encodeURIComponent(`/walls/${wall}`)}`));
        await page.goto(all);
        await page.waitForLoadState('networkidle');
        await page.locator('[aria-controls="boulder-filter-panel"]').click();
        const mine = page.getByRole('checkbox', { name: 'Done by me', exact: true });
        await mine.click();
        await expect(pill(page)).toContainText(WORDS.filter);
        await expect(mine).not.toBeChecked();

        await pictureWithPill(page, live, 'wall-boulder');
        await signInLeadsBack(page, live);
    } finally {
        await setPublic(browser, world, false);
    }
});
