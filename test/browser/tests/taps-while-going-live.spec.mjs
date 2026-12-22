// A page first arrives as finished HTML, then the live page takes its place. A tap that is under way in that moment must do
// what the pressed button said, once, or nothing at all; what the browser clicks afterwards depends on the browser.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive, sent } from '../harness/going-live.mjs';

test.use({ hasTouch: true });

const ATTEMPT = '.attempt-section .attempt-btn.try';
const SEND = '.attempt-section .attempt-btn.send';
const POST = '.comment-submit';
const boulderOf = wall => `/walls/${wall.id}/boulders/${wall.boulder}`;

async function openBoulder(page, user, url) {
    await signIn(page, user, '/walls');
    await openFirstHtml(page, url);
}

// From the switch on, this element of the live page lies under the finger.
const putUnderFinger = (page, selector, at) => page.evaluate(([css, x, y]) => {
    const place = () => {
        const found = Array.from(document.querySelectorAll(css)).find(e => !window.__old.has(e));
        if (found) {
            found.style.cssText = `position:fixed;left:${x - 40}px;top:${y - 20}px;width:80px;height:40px;z-index:99999;margin:0;transform:none`;
        }
    };
    window.__old = new Set(document.querySelectorAll(css));
    new MutationObserver(place).observe(document.documentElement, { childList: true, subtree: true });
}, [selector, at.x, at.y]);

async function middleOf(page, selector) {
    const target = page.locator(selector).filter({ visible: true }).first();
    await target.evaluate(e => e.scrollIntoView({ block: 'center' }));
    const box = await target.boundingBox();
    return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

async function finger(page, how) {
    if (how === 'mouse') {
        return {
            down: at => page.mouse.move(at.x, at.y).then(() => page.mouse.down()),
            move: at => page.mouse.move(at.x, at.y),
            up: () => page.mouse.up()
        };
    }
    const cdp = await page.context().newCDPSession(page);
    const touch = (type, ...points) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: points.map((p, id) => ({ ...p, id })) });
    return {
        down: at => touch('touchStart', at), move: at => touch('touchMove', at), up: () => touch('touchEnd'),
        second: (at, other) => touch('touchStart', at, other), cancel: () => touch('touchCancel')
    };
}

// Press, the page goes live, release; and long enough for any late click.
async function tapAcross(page, how, pressed, under = pressed, between = async () => {}) {
    const at = await middleOf(page, pressed);
    const hand = await finger(page, how);
    await putUnderFinger(page, under, at);
    await hand.down(at);
    await goLive(page);
    await between(hand, at);
    await hand.up();
    await page.waitForTimeout(500);
}

const waysFor = browserName => browserName === 'chromium' ? ['mouse', 'touch'] : ['mouse'];

test('each button pressed while the page goes live does what it said, once', async ({ page, world, browserName }) => {
    test.setTimeout(120000);
    const buttons = {
        [ATTEMPT]: { kind: 'attempt', type: 'Attempt' }, '.attempt-section .attempt-btn.flash': { kind: 'attempt', type: 'Flash' },
        '[data-bw-stars="4"]': { kind: 'rating', stars: 4 }, '[data-bw-action="project"]': { kind: 'project' },
        '[data-bw-action="favorite"]': { kind: 'favorite' }
    };
    for (const how of waysFor(browserName)) {
        for (const [button, said] of Object.entries(buttons)) {
            await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
            await tapAcross(page, how, button);
            const actions = await sent(page);
            expect(actions, `${how} ${button}`).toHaveLength(1);
            expect(actions[0]).toMatchObject({ ...said, boulderId: world.walls.alpha.boulder });
        }
    }
});

test('what lies under the finger afterwards is not tapped', async ({ page, world, browserName }) => {
    test.setTimeout(120000);
    for (const how of waysFor(browserName)) {
        await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
        await tapAcross(page, how, ATTEMPT, SEND);
        expect((await sent(page)).map(a => a.type), how).toEqual(['Attempt']);

        await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
        const text = `Across ${how} ${Date.now()}`;
        await page.locator('.comment-input').fill(text);
        await tapAcross(page, how, POST, ATTEMPT);
        expect((await sent(page)).map(a => [a.kind, a.text]), how).toEqual([['comment', text]]);

        // A press that did not begin on a button.
        await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
        await tapAcross(page, how, '.comments-section h2, .comments-section h3', ATTEMPT);
        expect(await sent(page), how).toEqual([]);
        expect(await page.evaluate(() => window.__clicked), how).toEqual([]);
    }
});

test('a press that was no clean tap sends nothing', async ({ page, world, browserName }) => {
    test.setTimeout(120000);
    const away = (hand, at) => hand.move({ x: at.x, y: at.y + 200 }).then(() => hand.move(at));
    const spoilt = [['mouse', 'left the button', away]];
    if (browserName === 'chromium') {
        spoilt.push(['touch', 'left the button', away],
            ['touch', 'second finger', (hand, at) => hand.second(at, { x: at.x + 150, y: at.y - 100 })],
            ['touch', 'cancelled', async hand => { await hand.cancel(); hand.up = async () => {}; }]);
    }
    spoilt.push(['mouse', 'another person', () => page.evaluate(() => { document.body.dataset.bwUser = 'somebody-else'; })]);
    for (const [how, what, between] of spoilt) {
        await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
        await tapAcross(page, how, ATTEMPT, ATTEMPT, between);
        expect(await sent(page), `${how}: ${what}`).toEqual([]);
    }
});

test('the page goes live between the release and the click', async ({ page, world }) => {
    await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
    const at = await middleOf(page, ATTEMPT);
    await page.evaluate(() => window.addEventListener('pointerup', () => document.querySelector('.boulder-detail').remove()));
    await page.mouse.move(at.x, at.y);
    await page.mouse.down();
    await page.mouse.up();
    await page.waitForTimeout(500);
    expect((await sent(page)).map(a => a.type)).toEqual(['Attempt']);
});

test('after such a tap the next click works at once', async ({ page, world }) => {
    await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
    const at = await middleOf(page, ATTEMPT);
    await page.mouse.move(at.x, at.y);
    await page.mouse.down();
    await goLive(page);
    await page.mouse.up();
    await page.locator('.bw-tabbar a', { hasText: 'Activity' }).click();
    await expect(page).toHaveURL(/\/activity/);
});

test('a comment posted while the page goes live is there once, and its box is empty', async ({ page, world }) => {
    await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
    const text = `Once ${Date.now()}`;
    await page.locator('.comment-input').fill(text);
    await tapAcross(page, 'mouse', POST);
    await expect(page.locator('.comment-input')).toHaveValue('');
    await page.waitForTimeout(1300);
    await page.locator(POST).click();
    await page.waitForTimeout(300);
    expect((await sent(page)).map(a => a.text)).toEqual([text]);
    await page.reload();
    await expect(page.locator('.comments-section').getByText(text)).toHaveCount(1);
});

test('a typed comment and its cursor are still there once the page is live', async ({ page, world }) => {
    await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
    const box = page.locator('.comment-input');
    await box.click();
    await goLive(page);
    await expect(box).toBeFocused();
    await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
    await box.pressSequentially('Heel hook');
    await goLive(page);
    await expect(box).toHaveValue('Heel hook');
    await expect(box).toBeFocused();
});

test('the picked laps stay, and are what is logged', async ({ page, world }) => {
    const laps = page.locator('select[id^="bw-laps-"]');
    await openBoulder(page, world.users.pam, boulderOf(world.walls.busy));
    await laps.selectOption('3');
    await goLive(page);
    await expect(laps).toHaveValue('3');
    await page.locator(SEND).click();
    await expect.poll(() => sent(page)).toMatchObject([{ type: 'Send', laps: 3 }]);

    await openBoulder(page, world.users.pam, boulderOf(world.walls.busy));
    await laps.selectOption('2');
    await tapAcross(page, 'mouse', SEND);
    expect(await sent(page)).toMatchObject([{ type: 'Send', laps: 2 }]);
});

test('without a connection the buttons of the first HTML keep what is tapped', async ({ page, context, world }) => {
    await openBoulder(page, world.users.carol, boulderOf(world.walls.alpha));
    await context.setOffline(true);
    await page.locator(ATTEMPT).click();
    await expect(page.locator(`${ATTEMPT} .bw-queued-pip`)).toBeVisible();
    expect(await page.evaluate(async () => (await window.blocwerkOfflineQueue.pending()).length)).toBe(1);
    await context.setOffline(false);
});

test('the page of a boulder in a gym finishes such a tap too', async ({ page, world }) => {
    const boulder = world.gym.boulders.fresh;
    for (const [button, said] of [[ATTEMPT, { kind: 'attempt', type: 'Attempt' }], ['[data-bw-stars="4"]', { kind: 'rating', stars: 4 }]]) {
        await openBoulder(page, world.users.finn, `/gyms/${world.gym.id}/boulders/${boulder}`);
        await tapAcross(page, 'mouse', button);
        expect(await sent(page), button).toMatchObject([{ ...said, boulderId: boulder }]);
    }
});
