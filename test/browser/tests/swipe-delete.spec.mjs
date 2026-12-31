// Deleting an activity at 375 px with the shared swipe row (SwipeToDelete): dragging a row left shows the red bin, which
// asks before anything goes; the drag neither opens the activity nor turns the page. The keyboard reaches the same bin.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

test.use({ phone: 'Pixel 7', viewport: { width: 375, height: 812 } });
test.beforeEach(async ({ page }) => page.setViewportSize({ width: 375, height: 812 }));

// A pull-up set logged now: today's activity of the user, made if there is none.
async function logPullups(page, user) {
    await signIn(page, user, '/training/pullups');
    const finishSet = page.locator('.btn-next-set');
    await clickUntil(page.locator('.btn-add-rep'), () => expect(finishSet).toBeVisible({ timeout: 1000 }));
    await finishSet.click();
    await page.locator('.btn-finish').click();
    await expect(page.locator('.finish-card')).toBeVisible();
}

// The row hears the finger only once its page is connected and the gesture's module is loaded. From then on it also
// refuses the browser's own dragging, which can be asked without moving anything.
const hearsTheFinger = row => expect.poll(
    () => row.locator('.swipe-delete-content').evaluate(el => !el.dispatchEvent(new Event('dragstart', { cancelable: true }))),
    { timeout: 15000 }).toBe(true);

async function openList(page) {
    await page.goto('/activity?view=list');
    await page.waitForFunction(() => !!document.querySelector('.wall-carousel:not(.carousel-pending)')?._bwCarousel);
    const row = page.locator('.wall-carousel > .wall-page').nth(1).locator('.swipe-delete').first();
    await expect(row).toBeVisible();
    await hearsTheFinger(row);
    return row;
}

// A finger can only take what is on top: the cookie bar and the status pill lie over the foot of the screen, and
// scrolling "if needed" counts a row under them as in view. So the row is brought to the middle first.
async function bringUnderTheFinger(row) {
    await row.evaluate(el => el.scrollIntoView({ block: 'center', inline: 'nearest' }));
    await expect.poll(() => row.evaluate(el => {
        const box = el.getBoundingClientRect();
        return el.contains(document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2));
    }), { message: 'nothing lies over the row' }).toBe(true);
}

/** Scrolls the row's page until the row lies under the cookie bar, where the drag once began (CI, 27 December). */
const putUnderTheCookieBar = row => row.evaluate(el => {
    const bar = document.querySelector('.bw-consent').getBoundingClientRect();
    const box = el.getBoundingClientRect();
    el.closest('.wall-page').scrollTop += box.y + box.height / 2 - (bar.y + bar.height / 2);
});

async function dragLeft(page, row) {
    await bringUnderTheFinger(row);
    const box = await row.boundingBox();
    const y = box.y + box.height / 2;
    const cdp = await page.context().newCDPSession(page);
    const touch = (type, x) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: x === null ? [] : [{ x, y }] });
    await touch('touchStart', 300);
    for (let step = 1; step <= 10; step++) {
        await touch('touchMove', 300 - 14 * step);
        await page.waitForTimeout(16);
    }
    await touch('touchEnd', null);
    await cdp.detach();
    await expect(row).toHaveAttribute('data-open', '');
    // A tap in the same instant as the drag's end is taken as stopping it, and clicks nothing.
    await page.waitForTimeout(500);
}

async function confirmAndExpectGone(page, href) {
    await page.locator('.confirm-action').getByRole('button', { name: 'Delete', exact: true }).click();
    await expect(page.locator(`a.activity-row[href="${href}"]`)).toHaveCount(0);
    await page.reload();
    await expect(page.locator('.activity-page .contribution-grid')).toBeVisible();
    await expect(page.locator(`a.activity-row[href="${href}"]`)).toHaveCount(0);
}

test('a swipe shows the bin, which asks and then deletes the activity', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await logPullups(page, world.users.carol);
    const row = await openList(page);
    const href = await row.locator('a.activity-row').getAttribute('href');

    await dragLeft(page, row);
    await expect(row).toHaveAttribute('data-open', '');
    await expect(page).toHaveURL(/\/activity\?view=list$/);
    await page.screenshot({ path: '.out/shots/swipe-delete-open.png' });

    await row.locator('.swipe-delete-bin').tap();
    await expect(page.locator('.confirm-action')).toContainText('Everything logged in it is removed');
    await page.locator('.confirm-action').getByRole('button', { name: 'Cancel' }).click();
    await expect(row).not.toHaveAttribute('data-open', '');
    await expect(page.locator(`a.activity-row[href="${href}"]`).first()).toBeVisible();

    await dragLeft(page, row);
    await row.locator('.swipe-delete-bin').tap();
    await confirmAndExpectGone(page, href);
});

test('the keyboard reaches the bin, which opens the row while focused', async ({ page, world }) => {
    await logPullups(page, world.users.carol);
    const row = await openList(page);
    const link = row.locator('a.activity-row');
    const href = await link.getAttribute('href');
    const bin = row.getByRole('button', { name: /^Delete activity of / });

    await link.focus();
    await page.keyboard.press('Delete');
    await expect(page.locator('.confirm-action')).toBeVisible();
    await page.locator('.confirm-action').getByRole('button', { name: 'Cancel' }).click();
    await expect(page.locator('.confirm-action')).toHaveCount(0);

    await bin.focus();
    await page.keyboard.press('Enter');
    await confirmAndExpectGone(page, href);
});

// The recent rows sit on the first page of a carousel, which a finger moving left would otherwise turn.
test('inside a horizontal scroller a leftward drag is the row\'s, and the scroller stays', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await logPullups(page, world.users.carol);
    await page.goto('/activity');
    await page.waitForFunction(() => !!document.querySelector('.wall-carousel:not(.carousel-pending)')?._bwCarousel);
    const row = page.locator('.wall-carousel > .wall-page').first().locator('.swipe-delete').first();
    await hearsTheFinger(row);
    await expect(page.locator('.bw-consent')).toBeVisible();
    await putUnderTheCookieBar(row);
    const scrollLeft = () => page.locator('.wall-carousel').evaluate(el => el.scrollLeft);
    expect(await scrollLeft()).toBe(0);
    // Safari on iOS pans the carousel unless the row cancels the touch's moves (touch-action alone is not obeyed there),
    // so the row's own touchmove must have been cancelled by the time it reaches the document.
    await page.evaluate(() => {
        window.__bwMoves = [];
        document.addEventListener('touchmove', e => window.__bwMoves.push(e.defaultPrevented), { passive: true });
    });

    await dragLeft(page, row);

    expect(await scrollLeft()).toBe(0);
    await expect(row).toHaveAttribute('data-open', '');
    const moves = await page.evaluate(() => window.__bwMoves);
    expect(moves.length).toBeGreaterThan(0);
    expect(moves.every(Boolean), 'every sideways move of the drag is cancelled').toBe(true);
});

test('a tap on a closed row still opens the activity', async ({ page, world }) => {
    await logPullups(page, world.users.carol);
    const row = await openList(page);

    await row.locator('a.activity-row').click();
    await expect(page).toHaveURL(/\/activity\/[0-9a-f-]{36}$/);
});
