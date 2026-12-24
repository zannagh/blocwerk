// The wall editor's speed on Wes's Large wall (800 holds) on a phone profile: opening, tap to selected, the frames of a
// pinch, and what a zoom and a highlight send. It prints numbers and checks none. Today's editor for comparison:
// BW_NEW_EDITOR_WALLS= (empty) switches the new one off, BW_KEEP_PUBLISH=1 spares the second publish.
// `BW_GATE_PROFILES=android-mid npx playwright test -c playwright.gate.config.mjs wall-editor`.
import { signIn, leaveEditors } from '../harness/fixtures.mjs';
import { test, expect, newGateContext, throttle } from './gate-fixtures.mjs';

const RUNS = 5;
/** Each way, so 100 ms for a question and its answer. */
const DELAY = 50;
const middle = a => [...a].sort((x, y) => x - y)[Math.floor(a.length / 2)];
const overlay = '.editing svg.hold-overlay';

/**
 * Slows the page's connection to the server and counts its bytes each way, without its own pings. Not by the browser's
 * network emulation: that one leaves an open WebSocket as fast as it is.
 */
const slowConnection = async page => {
    const bytes = { sent: 0, received: 0 };
    await page.routeWebSocket(/_blazor/, ws => {
        const server = ws.connectToServer();
        const pass = (way, to) => message => {
            bytes[way] += message.length > 3 ? message.length : 0;
            setTimeout(() => to.send(message), DELAY);
        };
        ws.onMessage(pass('sent', server));
        server.onMessage(pass('received', ws));
    });
    return async act => {
        await page.waitForTimeout(800);
        const before = { ...bytes };
        await act();
        await page.waitForTimeout(800);
        return `${bytes.sent - before.sent} sent, ${bytes.received - before.received} received`;
    };
};

/** One second of pinching between fit and 12x around the wall's middle: 95 of 100 frames, and the slowest, in ms. */
const pinch = page => page.locator('.editing .photo-viewport').evaluate(v => new Promise(done => {
    const model = v._bwModel, times = [];
    let start = 0, last = 0;
    const step = t => {
        start ||= t;
        times.push(t - (last || t));
        last = t;
        if (t - start > 1000) {
            times.sort((a, b) => a - b);
            done({ p95: times[Math.floor(times.length * 0.95)], max: times.at(-1) });
            return;
        }

        model.centerOn(0.5, 0.5, 1 + (11 * Math.abs(Math.sin((t - start) / 1000 * Math.PI))));
        requestAnimationFrame(step);
    };
    requestAnimationFrame(step);
}));

const frames = async page => {
    const runs = [];
    for (let i = 0; i < RUNS; i++) {
        runs.push(await pinch(page));
        await page.waitForTimeout(700);        // today's editor renders after a zoom; that is not the pinch's time
    }

    return `${middle(runs.map(r => r.p95)).toFixed(0)} / ${Math.max(...runs.map(r => r.max)).toFixed(0)} ms`;
};

/** From the press to the first frame in which the hold is drawn as the selected one (a white outline). */
const tapToSelected = async (page, id) => {
    const shape = page.locator(`${overlay} [data-hold="${id}"]`).first();
    const waited = shape.evaluate(e => new Promise(done => {
        let from = 0;
        document.addEventListener('pointerdown', () => { from = performance.now(); }, { capture: true, once: true });
        const look = () => {
            if (from && e.getAttribute('stroke') === '#ffffff') {
                done(performance.now() - from);
            } else {
                requestAnimationFrame(look);
            }
        };
        look();
    }));
    const box = await shape.boundingBox();
    await page.touchscreen.tap(box.x + (box.width / 2), box.y + (box.height / 2));
    return Promise.race([waited, page.waitForTimeout(5000).then(() => NaN)]);
};

const openEditor = async (page, wall) => {
    await expect(page.getByTitle('Edit wall')).toBeVisible();
    await page.waitForTimeout(2500);        // the page is live
    const from = Date.now();
    await page.getByTitle('Edit wall').click();
    await expect(page.locator(`${overlay} [data-hold-on]`).first()).toBeAttached({ timeout: 10000 });
    return Date.now() - from;
};

test('the wall editor on 800 holds', async ({ browser, baseURL, world, profile }) => {
    test.setTimeout(180000);
    const context = await newGateContext(browser, baseURL, profile);
    const page = await context.newPage();
    const traffic = await slowConnection(page);
    await throttle(page, profile, null);
    const say = (what, value) => console.log(`${profile.name}  ${what.padEnd(34)}${value}`);
    const path = `/walls/${world.walls.large.id}`;

    await signIn(page, world.users.wes, path);
    const opened = [await openEditor(page)];
    while (opened.length < 3) {
        await leaveEditors(page);
        await page.goto(path);
        opened.push(await openEditor(page));
    }

    const canvas = page.locator('.editing .wall-dark'), viewport = page.locator('.editing .photo-viewport');
    const isNew = await canvas.count() > 0;
    await expect.poll(() => viewport.evaluate(v => !!v._bwModel)).toBe(true);
    say('editor', isNew ? 'new' : 'today');
    say('opening', `${middle(opened)} ms, slowest ${Math.max(...opened)}`);
    say('pinch, marks as they are', await frames(page));
    say('a zoom to 12x', await traffic(() => viewport.evaluate(v => v._bwModel.centerOn(0.5, 0.5, 12))));
    if (isNew) {
        say('a highlight', await traffic(() => canvas.evaluate(c => c.setAttribute('data-highlight', 'new moved changed lost'))));
        say('pinch, with a highlight', await frames(page));
        await canvas.evaluate(c => c.removeAttribute('data-highlight'));
        // Every hold is painted by itself, and its holds come from the server.
        const lit = () => canvas.evaluate(c => !!c.getAttribute('data-highlight'));
        say('usage on', await traffic(async () => {
            await page.keyboard.press('u');
            await expect.poll(lit).toBe(true);
        }));
        say('pinch, with the usage', await frames(page));
        await page.keyboard.press('u');
        await expect.poll(lit).toBe(false);
    }

    // By its key: on a phone the new editor has the tool behind another one.
    await page.keyboard.press('w');
    await expect(page.locator('.editing .hold-pull-dot').first()).toBeAttached();
    say('pinch, Pull tool', await frames(page));

    await page.keyboard.press('m');
    await expect(page.locator('.editing .photo-editor[data-hold-drag]')).toBeVisible();
    await viewport.evaluate(v => v._bwModel.centerOn(0.5, 0.5, 5));
    await page.waitForTimeout(800);
    const ids = await page.locator(overlay).evaluate(s => [...new Set([...s.querySelectorAll('polygon[data-hold]')]
        .filter(e => { const b = e.getBBox(); return b.x > 45 && b.x < 55 && b.y > 45 && b.y < 55; })
        .map(e => e.dataset.hold))].slice(0, 6));
    const taps = [];
    for (const id of ids) {
        taps.push(await tapToSelected(page, id));
        await page.waitForTimeout(800);
    }

    say('tap to selected, 100 ms network', `${middle(taps).toFixed(0)} ms, slowest ${Math.max(...taps).toFixed(0)}`);
    await leaveEditors(page);
    await context.close();
});
