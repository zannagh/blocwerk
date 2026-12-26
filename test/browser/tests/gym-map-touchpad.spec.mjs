// The builder's canvas with a touchpad: two fingers move the map, a pinch zooms it. Nothing here is saved.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const state = page => page.locator('.gym-build-state');

// The builder of the seeded gym with floors; "Saved" is written by its script, which by then listens on the canvas.
async function open(page, world) {
    await page.setViewportSize({ width: 1280, height: 844 });
    await signIn(page, world.users.hugo, `/gyms/${world.mapGyms.floors.id}/map`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await expect(state(page)).toHaveText('Saved');
    const canvas = page.locator('.gym-build-stage canvas');
    await expect.poll(async () => (await floorOf(canvas)).width).toBeGreaterThan(100);
    const box = await canvas.boundingBox();
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    return { canvas, box };
}

// Where the floor is drawn, in the canvas's pixels on the page: outside of it the canvas is clear. Read along its middle row
// and column, which always cross the floor.
const floorOf = canvas => canvas.evaluate(c => {
    const k = c.width / c.clientWidth;
    const span = (x, y, w, h) => {
        const data = c.getContext('2d').getImageData(x, y, w, h).data;
        const drawn = Array.from({ length: data.length / 4 }, (_, i) => data[i * 4 + 3] > 0);
        return [drawn.indexOf(true) / k, (drawn.lastIndexOf(true) + 1) / k];
    };
    const [left, right] = span(0, c.height >> 1, c.width, 1);
    const [top] = span(c.width >> 1, 0, 1, c.height);
    return { left, top, width: right - left };
});

// A spot of the canvas in parts of the floor's width, and back.
const onFloor = (floor, [x, y]) => [(x - floor.left) / floor.width, (y - floor.top) / floor.width];
const onCanvas = (floor, [u, v]) => [floor.left + u * floor.width, floor.top + v * floor.width];

async function ctrlWheel(page, deltaY) {
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, deltaY);
    await page.keyboard.up('Control');
}

// Zoomed out, so that all four edges of the floor stay on the canvas; resolves with where it then is.
async function zoomedOut(page, canvas) {
    const before = await floorOf(canvas);
    await ctrlWheel(page, 30);
    await expect.poll(async () => (await floorOf(canvas)).width / before.width).toBeCloseTo(Math.exp(-0.36), 1);
    return floorOf(canvas);
}

test('a plain wheel moves the map and keeps the scale', async ({ page, world }) => {
    const { canvas } = await open(page, world);
    const before = await zoomedOut(page, canvas);
    await page.mouse.wheel(60, 40);
    await expect.poll(async () => Math.round((await floorOf(canvas)).left - before.left)).toBeLessThan(-57);
    const after = await floorOf(canvas);
    expect(after.left - before.left).toBeCloseTo(-60, -0.5);
    expect(after.top - before.top).toBeCloseTo(-40, -0.5);
    expect(Math.abs(after.width - before.width)).toBeLessThanOrEqual(2);
});

test('ctrl with the wheel zooms and keeps the point under the pointer', async ({ page, world }) => {
    const { canvas, box } = await open(page, world);
    const before = await zoomedOut(page, canvas);
    const pointer = [box.width / 2 + 90, box.height / 2 - 60];
    await page.mouse.move(box.x + pointer[0], box.y + pointer[1]);
    await ctrlWheel(page, -15);
    await expect.poll(async () => (await floorOf(canvas)).width / before.width).toBeCloseTo(Math.exp(0.18), 1);
    const [was, now] = [onFloor(before, pointer), onFloor(await floorOf(canvas), pointer)];
    expect(now[0]).toBeCloseTo(was[0], 2);
    expect(now[1]).toBeCloseTo(was[1], 2);
});

// What Safari sends for a pinch; a browser has no way to make it happen.
const gesture = (canvas, type, scale) => canvas.evaluate((c, [name, value]) => {
    const box = c.getBoundingClientRect();
    const event = new Event(name, { bubbles: true, cancelable: true });
    Object.defineProperties(event, {
        scale: { value }, clientX: { value: box.left + box.width / 2 }, clientY: { value: box.top + box.height / 2 },
    });
    c.dispatchEvent(event);
}, [type, scale]);

test('a gesture of Safari zooms the map', async ({ page, world }) => {
    const { canvas } = await open(page, world);
    const before = await floorOf(canvas);
    await gesture(canvas, 'gesturestart', 1);
    await gesture(canvas, 'gesturechange', 0.85);
    await gesture(canvas, 'gesturechange', 0.7);
    await gesture(canvas, 'gestureend', 0.7);
    await expect.poll(async () => (await floorOf(canvas)).width / before.width).toBeCloseTo(0.7, 1);
});

// Two touches as iOS tells them: touch events, pointer events and gesture events, all of one pinch.
const touchPinch = (canvas, scale) => canvas.evaluate((c, ratio) => {
    const box = c.getBoundingClientRect();
    const [x, y] = [box.left + box.width / 2, box.top + box.height / 2];
    c.setPointerCapture = () => {}; // made-up pointers can't be captured
    const send = (type, props) => c.dispatchEvent(Object.defineProperties(new Event(type, { bubbles: true, cancelable: true }),
        Object.fromEntries(Object.entries(props).map(([name, value]) => [name, { value }]))));
    const pointer = (type, id, at) => send(type, { pointerId: id, pointerType: 'touch', button: 0, clientX: at, clientY: y });
    send('touchstart', { touches: [{}, {}] });
    pointer('pointerdown', 101, x - 100);
    pointer('pointerdown', 102, x + 100);
    send('gesturestart', { scale: 1, clientX: x, clientY: y });
    pointer('pointermove', 101, x - 100);
    pointer('pointermove', 102, x - 100 + 200 * ratio);
    send('gesturechange', { scale: ratio, clientX: x, clientY: y });
    send('gestureend', { scale: ratio, clientX: x, clientY: y });
    pointer('pointerup', 101, x - 100);
    pointer('pointerup', 102, x - 100 + 200 * ratio);
    send('touchend', { touches: [] });
}, scale);

test('a touch pinch zooms once, not once more by its gesture events', async ({ page, world }) => {
    const { canvas } = await open(page, world);
    const before = await floorOf(canvas);
    await touchPinch(canvas, 0.7);
    await expect.poll(async () => (await floorOf(canvas)).width / before.width).toBeCloseTo(0.7, 1);
});

// Whether a point of the unfinished line is drawn within reach: a dot of one colour in a ring of the other, the first
// point accent in white, the later ones white in accent. Reach is for what a point holds on to (gym-map-snap.js).
const pointNear = (canvas, at, first, reach = 18) => canvas.evaluate((c, [[x, y], isFirst, within]) => {
    const k = c.width / c.clientWidth;
    const hex = getComputedStyle(c.closest('.gym-build')).getPropertyValue('--accent').trim();
    const accent = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16));
    const [middle, ring] = isFirst ? [accent, [255, 255, 255]] : [[255, 255, 255], accent];
    const side = Math.ceil((within + 9) * 2 * k);
    const [left, top] = [Math.round(x * k - side / 2), Math.round(y * k - side / 2)];
    const data = c.getContext('2d').getImageData(left, top, side, side).data;
    const is = (px, py, colour) => colour.every((v, i) => Math.abs(data[(Math.round(py) * side + Math.round(px)) * 4 + i] - v) < 30);
    const r = 7 * k;
    for (let py = r + 1; py < side - r - 1; py++) {
        for (let px = r + 1; px < side - r - 1; px++) {
            if (is(px, py, middle) && [[r, 0], [-r, 0], [0, r], [0, -r]].every(([u, v]) => is(px + u, py + v, ring))) {
                return true;
            }
        }
    }
    return false;
}, [at, first, reach]);

test('a wheel while an outline\'s point is held places it under the pointer, and the points before stay', async ({ page, world }) => {
    const { canvas, box } = await open(page, world);
    await zoomedOut(page, canvas);
    // The floor has its outline already: a wall line is drawn the same way.
    await page.locator('.gb-tool[data-key="wall"]:visible').click();
    const from = (dx, dy) => [box.width / 2 + dx, box.height / 2 + dy];
    const move = ([x, y]) => page.mouse.move(box.x + x, box.y + y);
    const set = [];
    for (const [i, at] of [from(-140, -60), from(-140, 60)].entries()) {
        await move(at);
        await page.mouse.down();
        await page.mouse.up();
        await expect.poll(() => pointNear(canvas, at, i === 0)).toBe(true);
        set.push(onFloor(await floorOf(canvas), at));
    }
    const pointer = from(40, 40);
    await move(pointer);
    await page.mouse.down();
    const before = await floorOf(canvas);
    await page.mouse.wheel(70, 90);
    await expect.poll(async () => Math.round((await floorOf(canvas)).top - before.top)).toBeLessThan(-80);
    await page.mouse.up();

    await expect.poll(() => pointNear(canvas, pointer, false)).toBe(true);
    const floor = await floorOf(canvas);
    expect(await pointNear(canvas, onCanvas(floor, set[0]), true), 'the first point stays on its spot').toBe(true);
    expect(await pointNear(canvas, onCanvas(floor, set[1]), false), 'the second one too').toBe(true);
    expect(await pointNear(canvas, [pointer[0] - 70, pointer[1] - 90], false), 'none where the pointer was on the floor').toBe(false);
});
