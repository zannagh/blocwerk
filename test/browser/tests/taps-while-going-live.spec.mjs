// A page first arrives as finished HTML, then the live page takes its place. A tap that is under way in that moment must do
// what the pressed button said, once, or nothing at all; what the browser clicks afterwards depends on the browser.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

test.use({ hasTouch: true });

const ATTEMPT = '.attempt-section .attempt-btn.try';
const SEND = '.attempt-section .attempt-btn.send';
const POST = '.comment-submit';
const boulderOf = wall => `/walls/${wall.id}/boulders/${wall.boulder}`;

// Holds the live page back until goLive(), and notes every action that is stored to be sent.
async function openFirstHtml(page, user, url) {
    await signIn(page, user, '/walls');
    await page.addInitScript(() => {
        // Added again for every page a test opens.
        if (window.__open) {
            return;
        }
        const real = window.fetch;
        const gate = new Promise(open => { window.__open = open; });
        window.fetch = async function (...args) {
            if (String(args[0]?.url ?? args[0]).includes('_blazor/negotiate')) {
                window.__held = true;
                await gate;
            }
            return real.apply(this, args);
        };
    });
    await page.goto(url);
    await page.waitForFunction(() => window.__held === true);
    await page.addStyleTag({ content: '.bw-consent { display: none !important; }' });
    await page.evaluate(() => {
        const queue = window.blocwerkOfflineQueue;
        const enqueue = queue.enqueue;
        window.__sent = [];
        queue.enqueue = function (kind, payload) {
            window.__sent.push({ kind, ...payload });
            return enqueue.apply(this, arguments);
        };
        window.__first = document.querySelector('.content button');
        window.__clicked = [];
        document.addEventListener('click', event => window.__clicked.push(event.target.tagName), true);
    });
}

const sent = page => page.evaluate(() => window.__sent);
const goLive = async page => {
    await page.evaluate(() => window.__open());
    await page.waitForFunction(() => !window.__first.isConnected && document.querySelector('.content button') !== null);
};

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
            await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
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
        await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
        await tapAcross(page, how, ATTEMPT, SEND);
        expect((await sent(page)).map(a => a.type), how).toEqual(['Attempt']);

        await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
        const text = `Across ${how} ${Date.now()}`;
        await page.locator('.comment-input').fill(text);
        await tapAcross(page, how, POST, ATTEMPT);
        expect((await sent(page)).map(a => [a.kind, a.text]), how).toEqual([['comment', text]]);

        // A press that did not begin on a button.
        await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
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
        await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
        await tapAcross(page, how, ATTEMPT, ATTEMPT, between);
        expect(await sent(page), `${how}: ${what}`).toEqual([]);
    }
});

test('the page goes live between the release and the click', async ({ page, world }) => {
    await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
    const at = await middleOf(page, ATTEMPT);
    await page.evaluate(() => window.addEventListener('pointerup', () => document.querySelector('.boulder-detail').remove()));
    await page.mouse.move(at.x, at.y);
    await page.mouse.down();
    await page.mouse.up();
    await page.waitForTimeout(500);
    expect((await sent(page)).map(a => a.type)).toEqual(['Attempt']);
});

test('after such a tap the next click works at once', async ({ page, world }) => {
    await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
    const at = await middleOf(page, ATTEMPT);
    await page.mouse.move(at.x, at.y);
    await page.mouse.down();
    await goLive(page);
    await page.mouse.up();
    await page.locator('.bw-tabbar a', { hasText: 'Activity' }).click();
    await expect(page).toHaveURL(/\/activity/);
});

test('a comment posted while the page goes live is there once, and its box is empty', async ({ page, world }) => {
    await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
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
    await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
    const box = page.locator('.comment-input');
    await box.click();
    await goLive(page);
    await expect(box).toBeFocused();
    await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
    await box.pressSequentially('Heel hook');
    await goLive(page);
    await expect(box).toHaveValue('Heel hook');
    await expect(box).toBeFocused();
});

test('the picked laps stay, and are what is logged', async ({ page, world }) => {
    const laps = page.locator('select[id^="bw-laps-"]');
    await openFirstHtml(page, world.users.pam, boulderOf(world.walls.busy));
    await laps.selectOption('3');
    await goLive(page);
    await expect(laps).toHaveValue('3');
    await page.locator(SEND).click();
    await expect.poll(() => sent(page)).toMatchObject([{ type: 'Send', laps: 3 }]);

    await openFirstHtml(page, world.users.pam, boulderOf(world.walls.busy));
    await laps.selectOption('2');
    await tapAcross(page, 'mouse', SEND);
    expect(await sent(page)).toMatchObject([{ type: 'Send', laps: 2 }]);
});

test('without a connection the buttons of the first HTML keep what is tapped', async ({ page, context, world }) => {
    await openFirstHtml(page, world.users.carol, boulderOf(world.walls.alpha));
    await context.setOffline(true);
    await page.locator(ATTEMPT).click();
    await expect(page.locator(`${ATTEMPT} .bw-queued-pip`)).toBeVisible();
    expect(await page.evaluate(async () => (await window.blocwerkOfflineQueue.pending()).length)).toBe(1);
    await context.setOffline(false);
});

async function startByGrade(page, user) {
    await signIn(page, user, '/activity');
    const item = text => page.locator('.training-dropdown .dropdown-item', { hasText: text });
    await clickUntil(page.locator('.btn-add-training'), () => expect(item('Log by grade')).toBeVisible({ timeout: 1000 }));
    if (!await item('End session').isVisible()) {
        await item('Log by grade').click();
        await page.getByRole('button', { name: 'Climbing now', exact: true }).click();
        await expect(page).toHaveURL(/\/session$/);
    }
}

for (const place of ['session', 'gym']) {
    test(`the grade pad says it is not ready, and nothing moves when it is (${place})`, async ({ page, world }) => {
        test.setTimeout(60000);
        await startByGrade(page, world.users.hugo);
        await openFirstHtml(page, world.users.hugo, place === 'gym' ? `/gyms/${world.gym.id}` : '/session');
        const pad = page.locator('.grade-pad');
        // A gym with sections keeps the pad folded away.
        const unfold = () => page.evaluate(() => document.querySelector('.gym-log-more')?.setAttribute('open', ''));
        await unfold();
        await expect(pad).toContainText('Connecting…');
        await expect(pad.locator('button:enabled')).toHaveCount(0);
        const before = await pad.boundingBox();
        // The live page does not come: the page itself says so, and offers another try.
        await expect(page.locator('#bw-start-failed')).toBeVisible({ timeout: 20000 });

        await goLive(page);
        await expect(pad).toContainText('Which grade did you climb?');
        await expect(pad.locator('button:disabled')).toHaveCount(0);
        await unfold();
        const after = await pad.boundingBox();
        expect([after.width, after.height]).toEqual([before.width, before.height]);
        await pad.locator('.grade-pad-grade').first().click();
        await expect(pad).toContainText('How did it go?');
    });
}
