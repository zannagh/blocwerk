// A finger or a mouse button that goes down on the finished HTML and comes up on the live page.
import { goLive } from './going-live.mjs';

// From the switch on, this element of the live page lies under the finger.
export const putUnderFinger = (page, selector, at) => page.evaluate(([css, x, y]) => {
    const place = () => {
        const found = Array.from(document.querySelectorAll(css)).find(e => !window.__old.has(e));
        if (found) {
            found.style.cssText = `position:fixed;left:${x - 40}px;top:${y - 20}px;width:80px;height:40px;z-index:99999;margin:0;transform:none`;
        }
    };
    window.__old = new Set(document.querySelectorAll(css));
    new MutationObserver(place).observe(document.documentElement, { childList: true, subtree: true });
}, [selector, at.x, at.y]);

export async function middleOf(page, selector) {
    const target = page.locator(selector).filter({ visible: true }).first();
    await target.evaluate(e => e.scrollIntoView({ block: 'center' }));
    // A touch right after a scroll may only have stopped it, and is no tap.
    await page.waitForTimeout(300);
    const box = await target.boundingBox();
    return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

export async function finger(page, how) {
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
export async function tapAcross(page, how, pressed, under = pressed, between = async () => {}) {
    const at = await middleOf(page, pressed);
    const hand = await finger(page, how);
    await putUnderFinger(page, under, at);
    await hand.down(at);
    await goLive(page);
    await between(hand, at);
    await hand.up();
    await page.waitForTimeout(500);
}

export const waysFor = browserName => browserName === 'chromium' ? ['mouse', 'touch'] : ['mouse'];
