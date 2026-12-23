// The magnifier stands straight above the finger at the photo's edges too. The screen's edge cuts it off, and it lies over
// the page and the bar at the top. The photo can be pulled down until a hold at its very top shows in a whole magnifier.
// BW_PICTURES names a folder that gets the pictures, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { UPRIGHT, SIDEWAYS, VIEW, onScreen, touch, drag, press, expectAbove, zoomIn, open, openStage } from '../harness/lens.mjs';

test.use({ phone: 'iPhone 13' });

// The wall editor left open would keep the app busy for the next spec.
test.afterEach(({ page }) => leaveEditors(page));

const TABLET = { width: 820, height: 1180 };
const EDGES = { top: [0.5, 0.02], left: [0.01, 0.5], right: [0.99, 0.5] };

async function picture(page, name) {
    if (!process.env.BW_PICTURES) {
        return;
    }

    for (const colorScheme of ['dark', 'light']) {
        await page.emulateMedia({ colorScheme });
        await page.waitForTimeout(400);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-${test.info().project.name}-${colorScheme}.png`) });
    }
}

/** The free spot nearest to the wanted one, along the edge: a hold may lie on it. */
async function freeSpot(page, layer, [fx, fy]) {
    for (const step of [0, 0.03, -0.03, 0.06, -0.06, 0.1, -0.1, 0.15, -0.15, 0.2, -0.2]) {
        const spot = fy === 0.5 ? [fx, fy + step] : [fx + step, fy];
        const at = await onScreen(page, layer, spot);
        if (at.free) {
            return { spot, at };
        }
    }

    throw new Error(`no free spot at ${fx}, ${fy}`);
}

/** Whether the magnifier is the topmost thing at a point of the screen; it takes no pointer, so it is asked with one. */
const magnifierOnTopAt = (page, x, y) => page.evaluate(({ x, y }) => {
    const el = [...document.querySelectorAll('.bw-zoom-lens')].find(e => e.style.display !== 'none');
    el.style.pointerEvents = 'auto';
    const top = document.elementFromPoint(x, y);
    el.style.pointerEvents = 'none';
    return el.contains(top);
}, { x, y });

for (const [device, size] of [['phone', UPRIGHT], ['phone-sideways', SIDEWAYS], ['tablet', TABLET]]) {
    for (const what of ['wall', 'boulder']) {
        test(`${what} page, ${device}: above the finger at the photo's edges`, async ({ page, world }) => {
            await open(page, world, what, size);
            for (const [edge, wanted] of Object.entries(EDGES)) {
                const { spot, at } = await freeSpot(page, '.photo-editor', wanted);
                const shown = await press(page, at, `the magnifier at the ${edge} edge`);
                expectAbove(shown, at);
                expect(Math.abs(shown.fx - spot[0]) + Math.abs(shown.fy - spot[1]), `${edge}: the spot`).toBeLessThan(0.02);
                await picture(page, `${what}-${device}-${edge}`);
                await touch(page, 'touchend', at);
            }
        });

        test(`${what} page, ${device}: a hold at the photo's top is brought into the magnifier`, async ({ page, world }) => {
            await open(page, world, what, size);
            await zoomIn(page, VIEW);
            const before = await page.locator(VIEW).first().boundingBox();
            const { at: grip } = await freeSpot(page, '.photo-editor', [0.5, 0.5]);
            await drag(page, grip, { x: grip.x, y: grip.y + 600 });
            expect(await page.locator(VIEW).first().boundingBox(), 'the box keeps its size').toEqual(before);
            const { spot, at } = await freeSpot(page, '.photo-editor', EDGES.top);
            expect(at.y, "the photo's top is in the middle of its box").toBeGreaterThan(before.y + (before.height * 0.4));
            const shown = await press(page, at, 'the magnifier at the top');
            expectAbove(shown, at);
            expect(Math.abs(shown.fy - spot[1])).toBeLessThan(0.01);
            await picture(page, `${what}-${device}-pulled`);
            await touch(page, 'touchend', at);
        });
    }
}

test('it lies over the bar at the top', async ({ page, world }) => {
    await open(page, world, 'wall', UPRIGHT);
    const { at } = await freeSpot(page, '.photo-editor', EDGES.top);
    const shown = await press(page, at, 'the magnifier');
    const bar = await page.locator('.bw-topbar').first().boundingBox();
    const y = bar.y + (bar.height / 2);
    expect(shown.y + 60, 'the magnifier reaches the bar').toBeGreaterThan(y);
    expect(await magnifierOnTopAt(page, shown.x, y)).toBe(true);
    await touch(page, 'touchend', at);
});

for (const [way, size] of [['upright', UPRIGHT], ['sideways', SIDEWAYS]]) {
    test(`full screen, phone ${way}: the photo is pulled down at fit, and stands as before after zooming`, async ({ page, world }) => {
        const turned = way === 'upright';
        await open(page, world, 'boulder', size);
        await openStage(page, turned);
        const place = () => page.locator('.bw-stage-world').evaluate(e => e.style.transform);
        const atRest = await place();
        const { at: grip } = await freeSpot(page, '.bw-stage-world', [0.5, 0.5]);
        const down = by => turned ? { x: grip.x - by, y: grip.y } : { x: grip.x, y: grip.y + by };
        await drag(page, grip, down(-600));
        expect(await place(), 'it does not go up').toBe(atRest);
        await drag(page, grip, down(600));

        const { spot, at } = await freeSpot(page, '.bw-stage-world', EDGES.top);
        const shown = await press(page, at, 'the magnifier at the top');
        expectAbove(shown, at, turned);
        expect(Math.abs(shown.fy - spot[1])).toBeLessThan(0.01);
        expect(shown.inside, 'the whole magnifier is on the screen').toBe(true);
        await picture(page, `stage-${way}-pulled`);
        await touch(page, 'touchend', at);

        // Zoomed in and out again it is back in the middle.
        const pinch = async (from, to) => {
            const two = apart => [{ x: at.x, y: at.y - apart }, { x: at.x, y: at.y + apart }];
            await touch(page, 'touchstart', ...two(from));
            await touch(page, 'touchmove', ...two(to));
            await touch(page, 'touchend', at);
        };
        await pinch(20, 60);
        expect(await place()).not.toBe(atRest);
        await pinch(80, 10);
        expect(await place()).toBe(atRest);
    });
}

test('zooming alone keeps the spot under the fingers and opens no room above the photo', async ({ page, world }) => {
    await open(page, world, 'wall', UPRIGHT);
    const photoTop = () => page.evaluate(v => {
        const box = document.querySelector(v).getBoundingClientRect();
        return document.querySelector(`${v} img.wall-photo`).getBoundingClientRect().top - box.top;
    }, VIEW);
    const box = await page.locator(VIEW).first().boundingBox();
    const centre = { x: box.x + (box.width * 0.4), y: box.y + (box.height * 0.4) };
    const two = apart => [{ x: centre.x - apart, y: centre.y }, { x: centre.x + apart, y: centre.y }];
    const share = () => page.evaluate(({ v, y }) => {
        const r = document.querySelector(`${v} img.wall-photo`).getBoundingClientRect();
        return (y - r.top) / r.height;
    }, { v: VIEW, y: centre.y });
    const under = await share();
    await touch(page, 'touchstart', ...two(20));
    for (const apart of [30, 45, 60]) {
        await touch(page, 'touchmove', ...two(apart));
        expect(Math.abs(await share() - under), 'the spot stays under the fingers').toBeLessThan(0.01);
        expect(await photoTop()).toBeLessThanOrEqual(1);
    }

    for (const apart of [45, 30, 15]) {
        await touch(page, 'touchmove', ...two(apart));
        expect(await photoTop(), 'no gap above the photo').toBeLessThanOrEqual(1);
    }

    await touch(page, 'touchend', centre);
    expect(Math.abs(await photoTop()), 'at fit nothing is left of the room').toBeLessThanOrEqual(1);

    // Turned while pulled down: at fit again, without room.
    await zoomIn(page, VIEW);
    await drag(page, centre, { x: centre.x, y: centre.y + 400 });
    expect(await photoTop()).toBeGreaterThan(20);
    await page.setViewportSize(SIDEWAYS);
    await expect.poll(async () => Math.abs(await photoTop()), { message: 'after turning the phone' }).toBeLessThanOrEqual(1);
});

// Boxes that are as tall as their photo: room above the photo would make them taller, and it would stand open.
/** The box's height, the photo's, and where the photo's top is in the box. */
const boxOf = (page, view) => page.locator(view).first().evaluate(box => {
    const photo = box.querySelector('img.wall-photo').getBoundingClientRect();
    return { box: box.clientHeight, photo: photo.height, top: photo.top - box.getBoundingClientRect().top };
});

async function zoomsWithoutAGap(page, view) {
    await expect.poll(() => page.locator(view).first().evaluate(box => !!box._bwModel && box.querySelector('img.wall-photo').naturalWidth > 0)).toBe(true);
    let last = await boxOf(page, view);
    for (const factor of [1.1, 1.1, 1.1, 1.25, 1.5, 1.5, 0.7, 0.7, 0.7]) {
        await page.locator(view).first().evaluate((box, factor) => window.bwViewport.zoomBy(box, factor), factor);
        const now = await boxOf(page, view);
        expect(now.top, `x${factor}: no gap above the photo`).toBeLessThanOrEqual(1);
        expect(now.box, `x${factor}: the box is no taller than the photo`).toBeLessThanOrEqual(now.photo + 1);
        expect(now.box, `x${factor}: the box does not jump`).toBeLessThanOrEqual((last.box * Math.max(1, factor)) + 2);
        last = now;
    }
}

test('the hold picker zooms without a gap above its photo', async ({ page, world }) => {
    await page.setViewportSize(UPRIGHT);
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}/boulders/create`);
    await zoomsWithoutAGap(page, '.picker-viewport');
});

test('the wall editor zooms without a gap, and its photo can be pulled down once its box is full', async ({ page, world }) => {
    await open(page, world, 'wall', UPRIGHT);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    const view = '.editing .photo-viewport';
    await zoomsWithoutAGap(page, view);
    await page.locator(view).first().evaluate(box => window.bwViewport.zoomTo(box, 6));
    const before = await boxOf(page, view);
    expect(before.photo).toBeGreaterThan(before.box + 50);
    await page.locator(view).first().evaluate(box => box._bwModel.panBy(0, 10000));
    const pulled = await boxOf(page, view);
    expect(pulled.box, 'the box keeps its size').toBe(before.box);
    expect(Math.abs(pulled.top - (pulled.box / 2)), "the photo's top is in the middle").toBeLessThan(2);
});

test('a photo put in anew while zoomed in is not taken for pulled down', async ({ page, world }) => {
    await open(page, world, 'wall', UPRIGHT);
    await zoomIn(page, VIEW);
    await page.locator(VIEW).first().evaluate(box => {
        const fresh = box.firstElementChild.cloneNode(true);
        fresh.removeAttribute('style');
        box.replaceChildren(fresh);
        window.bwViewport.zoomBy(box, 1.5);
    });
    expect((await boxOf(page, VIEW)).top).toBeLessThan(-10);
});

test('an editor shows it itself: above the brush, with the line as it is drawn', async ({ page, world }) => {
    await open(page, world, 'boulder', UPRIGHT);
    const seen = await page.evaluate(async () => {
        const img = document.querySelector('.photo-editor img.wall-photo');
        const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
        svg.setAttribute('viewBox', '0 0 100 100');
        svg.innerHTML = '<g class="live"></g>';
        document.body.appendChild(svg);
        const lens = window.bwPhotoLens.create({});
        const element = () => [...document.querySelectorAll('.bw-zoom-lens')].pop();
        const centre = () => parseFloat(element().style.top) + 70;
        lens.show(img, 200, 400, { overlay: svg, live: '.live', clearance: 30, photoWidth: shown => shown * 3 });
        const first = { y: centre(), width: parseFloat(element().style.backgroundSize), wanted: img.getBoundingClientRect().width * 3 };
        svg.querySelector('.live').innerHTML = '<path d="M0 0L9 9"/>';
        await Promise.resolve();
        const line = element().querySelectorAll('.live path').length;
        lens.move(210, 410, 10);
        const second = centre();
        lens.move(210, 410, 90);
        const wide = element().style.display;
        lens.hide();
        return { first, line, second, wide, shown: lens.shown(), left: element().querySelectorAll('svg').length };
    });
    expect(seen.first.y, 'the gap is above the brush').toBe(400 - 94 - 30);
    expect(seen.first.width).toBeCloseTo(seen.first.wanted, 0);
    expect(seen.line, 'the line being drawn').toBe(1);
    expect(seen.second).toBe(410 - 94 - 10);
    expect(seen.wide, 'a brush wider than the magnifier needs none').toBe('none');
    expect(seen.shown).toBe(false);
    expect(seen.left).toBe(0);
});
