// The click a browser makes of a tap can come late, long after the live page took over, and some clicks have no tap at all
// (a screen reader, voice control). The first must not hit what lies there now, the second must get through.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive, sent } from '../harness/going-live.mjs';
import { finger, middleOf, putUnderFinger, tapAcross } from '../harness/finger.mjs';

test.use({ hasTouch: true });

const ATTEMPT = '.attempt-section .attempt-btn.try';
const SEND = '.attempt-section .attempt-btn.send';

async function openBoulder(page, world) {
    await signIn(page, world.users.carol, '/walls');
    // Before the page's own scripts: a click that nothing on the page saw a press for.
    await page.addInitScript(() => ['pointerdown', 'pointerup'].forEach(type => window.addEventListener(type, event => {
        window.__pointer = event.pointerId;
        if (window.__withoutPress) {
            event.stopImmediatePropagation();
        }
        if (window.__scrolling && type === 'pointerdown') {
            window.dispatchEvent(new Event('scroll'));
        }
    }, true)));
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`);
}

async function clickWithoutPress(page) {
    await page.evaluate(() => { window.__withoutPress = true; });
    await page.locator('.bw-tabbar a', { hasText: 'Activity' }).click();
    await expect(page).toHaveURL(/\/activity/);
}

for (const stamped of ['by the finger', 'when the page gets to it']) {
    test(`a click that the busy page handles late is not let through, its time set ${stamped}`, async ({ page, world, browserName }) => {
        test.skip(browserName !== 'chromium', 'only a touch makes a click once the button is gone');
        await openBoulder(page, world);
        const at = await middleOf(page, ATTEMPT);
        const hand = await finger(page, 'touch');
        await putUnderFinger(page, SEND, at);
        await hand.down(at);
        await goLive(page);
        await page.evaluate(late => {
            if (late) {
                Object.defineProperty(MouseEvent.prototype, 'timeStamp', { get: () => performance.now() });
            }
            window.addEventListener('pointerup', () => {
                const until = performance.now() + 1500;
                while (performance.now() < until) { /* the page is busy */ }
            });
        }, stamped !== 'by the finger');
        await hand.up();
        await page.waitForTimeout(2500);
        expect((await sent(page)).map(a => a.type)).toEqual(['Attempt']);
    });
}

test('after a cancelled press a click without one gets through', async ({ page, world }) => {
    await openBoulder(page, world);
    const at = await middleOf(page, '.comments-section h2, .comments-section h3');
    await page.mouse.move(at.x, at.y);
    await page.mouse.down();
    await page.evaluate(() => {
        document.body.dispatchEvent(new PointerEvent('pointercancel', { pointerId: window.__pointer, bubbles: true }));
        window.__withoutPress = true;
    });
    await goLive(page);
    await page.mouse.up();
    await page.waitForTimeout(300);
    await clickWithoutPress(page);
});

test('after the late click was stopped, a click without a press gets through at once', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'only a touch makes a click once the button is gone');
    await openBoulder(page, world);
    const at = await middleOf(page, ATTEMPT);
    const hand = await finger(page, 'touch');
    await putUnderFinger(page, SEND, at);
    await hand.down(at);
    await goLive(page);
    await hand.up();
    await page.waitForTimeout(200);
    await clickWithoutPress(page);
});

test('a press on the empty page does not end on a button that came after it', async ({ page, world, browserName }) => {
    for (const how of browserName === 'chromium' ? ['mouse', 'touch'] : ['mouse']) {
        await openBoulder(page, world);
        await page.evaluate(() => {
            const frame = document.body.appendChild(document.createElement('div'));
            frame.id = 'frame';
            frame.style.cssText = 'position:fixed;left:100px;top:300px;width:120px;height:80px;z-index:9999';
        });
        await tapAcross(page, how, '#frame', ATTEMPT);
        expect(await sent(page), how).toEqual([]);
    }
});

test('a touch that only stops the page from scrolling sends nothing', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'needs a touch');
    await openBoulder(page, world);
    const at = await middleOf(page, ATTEMPT);
    const hand = await finger(page, 'touch');
    await page.evaluate(() => { window.__scrolling = true; });
    await hand.down(at);
    await goLive(page);
    await hand.up();
    await page.waitForTimeout(500);
    expect(await sent(page)).toEqual([]);
});

// As a browser may do it: the rest of the touch goes to the element it began on, which has left the page by then.
for (const release of ['only the pressed button hears', 'nobody hears']) {
    test(`a release that ${release}`, async ({ page, world }) => {
        await openBoulder(page, world);
        const at = await middleOf(page, ATTEMPT);
        const pressed = await page.locator(ATTEMPT).elementHandle();
        await page.mouse.move(at.x, at.y);
        await page.mouse.down();
        await goLive(page);
        await page.evaluate(() => { window.__withoutPress = true; });
        await page.mouse.up();
        const heard = release === 'only the pressed button hears';
        if (heard) {
            await pressed.evaluate((button, { x, y }) => button.dispatchEvent(new PointerEvent('pointerup',
                { pointerId: window.__pointer, isPrimary: true, bubbles: true, clientX: x, clientY: y })), at);
        }

        await page.locator(SEND).click();
        await page.waitForTimeout(300);
        expect((await sent(page)).map(a => a.type)).toEqual(heard ? ['Attempt'] : []);

        // Only the click of that press is stopped.
        await page.locator(SEND).click();
        await expect.poll(async () => (await sent(page)).map(a => a.type)).toEqual(heard ? ['Attempt', 'Send'] : ['Send']);
    });
}
