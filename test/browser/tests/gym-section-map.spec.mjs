// A section's piece of the gym's map, and the boulders around one that is placed. BW_PICTURES names a folder that gets
// pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { finger } from '../harness/finger.mjs';

/** Opens the page, past the cookie bar. */
async function open(page, user, url) {
    await signIn(page, user, url);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
}

const picture = page => page.locator('.section-canvas canvas');
const sectionUrl = (gym, name) => `/gyms/${gym.id}/sections/${gym.sections[name]}`;

/** The middle of the salmon dot, the one boulder of that colour (Mushroom), in the canvas's CSS pixels; null without one. */
const SALMON = [240, 138, 112];
const salmonAt = (canvas, colour = SALMON) => canvas.evaluate((c, [red, green, blue]) => {
    const { data, width } = c.getContext('2d').getImageData(0, 0, c.width, c.height);
    const found = [];
    for (let i = 0; i < data.length; i += 4) {
        if (Math.abs(data[i] - red) < 6 && Math.abs(data[i + 1] - green) < 6 && Math.abs(data[i + 2] - blue) < 6) {
            found.push([(i / 4) % width, Math.floor(i / 4 / width)]);
        }
    }
    const middle = n => (Math.min(...found.map(p => p[n])) + Math.max(...found.map(p => p[n]))) / 2;
    const k = c.width / c.clientWidth;
    return found.length ? { x: middle(0) / k, y: middle(1) / k } : null;
}, colour);

async function drawnSalmon(page) {
    await expect.poll(() => salmonAt(picture(page))).not.toBeNull();
    return salmonAt(picture(page));
}

test('a tap on a dot opens its boulder, and back leads to the section where one was', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 500 });
    await open(page, world.users.hugo, sectionUrl(world.mapGyms.floors, 'Mushroom'));
    const canvas = picture(page);
    const href = await page.locator('a.section-boulder', { hasText: 'Salmon' }).first().getAttribute('href');
    await drawnSalmon(page);
    await page.mouse.wheel(0, 60);
    await expect.poll(() => page.evaluate(() => window.scrollY)).toBeGreaterThan(0);
    const before = (await canvas.boundingBox()).y;

    await canvas.click({ position: await drawnSalmon(page) });
    await expect(page).toHaveURL(new RegExp(`${href}$`));

    await page.goBack();
    await expect(page).toHaveURL(new RegExp(`/sections/${world.mapGyms.floors.sections.Mushroom}$`));
    // Null while the page goes live. It stays there: neither the list nor the picture may move it once more.
    const off = async () => Math.abs(((await canvas.boundingBox())?.y ?? 9999) - before);
    await drawnSalmon(page);
    await expect.poll(off).toBeLessThan(3);
    await page.waitForTimeout(700);
    expect(await off()).toBeLessThan(3);
});

test('back returns to the place also where the browser does not put it back', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 500 });
    await open(page, world.users.hugo, sectionUrl(world.mapGyms.floors, 'Mushroom'));
    await drawnSalmon(page);
    // The browser's one try can fall on the page being left: here it never tries.
    await page.evaluate(() => { history.scrollRestoration = 'manual'; });
    await page.mouse.wheel(0, 60);
    await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(60);
    await picture(page).click({ position: await drawnSalmon(page) });
    // The address changes first: the boulder's page is there when the section's is gone.
    await expect(picture(page)).toHaveCount(0);
    await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(0);

    await page.goBack();
    await drawnSalmon(page);
    await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(60);
});

test('the filter takes dots away with the rows', async ({ page, world }) => {
    await open(page, world.users.hugo, sectionUrl(world.mapGyms.floors, 'Mushroom'));
    await drawnSalmon(page);
    const other = page.locator('.section-filter-color:not([aria-label="Salmon"])').first();
    await clickUntil(other, () => expect(other).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
    await expect.poll(() => salmonAt(picture(page))).toBeNull();
    await expect(picture(page)).toBeVisible();
});

test('a flashed boulder is dimmed for whoever flashed it, on both maps, and only for them', async ({ page, world, browser, baseURL }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.emulateMedia({ colorScheme: 'light' });
    await open(page, world.users.tilda, sectionUrl(gym, 'Mushroom'));
    // Seven tenths of it, the rest the floor's #fbfaf7.
    const pale = SALMON.map((c, i) => Math.round(c * 0.7 + [251, 250, 247][i] * 0.3));
    await expect.poll(() => salmonAt(picture(page), pale)).not.toBeNull();
    expect(await salmonAt(picture(page))).toBeNull();
    await expect(page.locator('a.section-boulder', { hasText: 'Salmon' }).getByRole('img', { name: 'Flashed' })).toBeVisible();
    const shoot = async name => {
        if (process.env.BW_PICTURES) {
            await page.waitForTimeout(700);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}.png`) });
        }
    };
    await shoot('done-section');

    await page.goto(`/gyms/${gym.id}?section=${gym.sections.Mushroom}`);
    await page.waitForSelector('.gym-map-sheet[data-at]');
    const map = page.locator('.gym-map canvas');
    await expect.poll(() => salmonAt(map, pale)).not.toBeNull();
    await shoot('done-gym');
    await page.emulateMedia({ colorScheme: 'dark' });
    await shoot('done-gym-dark');

    const other = await browser.newContext({ baseURL });
    const theirs = await other.newPage();
    await open(theirs, world.users.hugo, sectionUrl(gym, 'Mushroom'));
    await drawnSalmon(theirs);
    expect(await salmonAt(picture(theirs), pale)).toBeNull();
    await other.close();
});

test('one finger over the picture scrolls the page', async ({ page, world, browserName }) => {
    await page.setViewportSize({ width: 390, height: 500 });
    await open(page, world.users.hugo, sectionUrl(world.mapGyms.floors, 'Mushroom'));
    await drawnSalmon(page);
    const canvas = picture(page);
    await expect(canvas).toHaveCSS('touch-action', 'pan-y');
    const kept = await canvas.evaluate(c => !c.dispatchEvent(new Event('touchmove', { bubbles: true, cancelable: true })));
    expect(kept, 'the move is left to the page').toBe(false);

    // Only Chromium can be made to scroll by a touch.
    if (browserName === 'chromium') {
        const box = await canvas.boundingBox();
        const [x, y] = [box.x + box.width / 2, box.y + box.height / 2];
        const hand = await finger(page, 'touch');
        await hand.down({ x, y });
        for (let up = 12; up <= 120; up += 12) {
            await hand.move({ x, y: y - up });
        }
        await hand.up();
        await expect.poll(() => page.evaluate(() => window.scrollY)).toBeGreaterThan(50);
    }
});

// Two fingers go apart on the canvas: Chromium's own touches, in WebKit events that look like them.
async function spread(page, canvas, browserName) {
    const box = await canvas.boundingBox();
    const [x, y] = [box.x + box.width / 2, box.y + box.height / 2];
    const steps = [30, 45, 60, 75].map(d => [{ x: x - d, y, id: 0 }, { x: x + d, y, id: 1 }]);
    if (browserName === 'chromium') {
        const cdp = await page.context().newCDPSession(page);
        const send = (type, touchPoints) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints });
        await send('touchStart', steps[0]);
        for (const step of steps.slice(1)) {
            await send('touchMove', step);
        }
        await send('touchEnd', []);
        return;
    }
    await canvas.evaluate((c, all) => all.forEach((step, i) => {
        const targetTouches = step.map(p => ({ clientX: p.x, clientY: p.y }));
        c.dispatchEvent(Object.assign(new Event(i ? 'touchmove' : 'touchstart', { bubbles: true, cancelable: true }), { touches: targetTouches, targetTouches }));
    }), steps);
}

test('two fingers zoom the map and not the page, and "Whole section" shows all of it again', async ({ page, world, browserName }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await open(page, world.users.hugo, sectionUrl(world.mapGyms.floors, 'Mushroom'));
    const before = await drawnSalmon(page);
    const whole = page.getByRole('button', { name: 'Whole section' });
    await expect(whole).toBeHidden();

    await spread(page, picture(page), browserName);
    await expect(whole).toBeVisible();
    expect(await page.evaluate(() => [window.visualViewport.scale, window.scrollY])).toEqual([1, 0]);
    await expect(page).toHaveURL(/\/sections\/[^/]*$/);

    await whole.click();
    await expect(whole).toBeHidden();
    await expect.poll(async () => {
        const now = await salmonAt(picture(page));
        return now ? Math.hypot(now.x - before.x, now.y - before.y) : 99;
    }).toBeLessThan(2);
});

test('a visitor sees the section\'s piece of the map, and a dot leads to the boulder', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/public/gyms/${gym.id}/sections/${gym.sections.Mushroom}`);
    await expect(page.locator('.gym-plan-crop .gym-plan-stage > svg')).toBeVisible();
    await expect(page.locator('.gym-plan-floors')).toHaveCount(0);
    const href = await page.locator('.public-boulder-row', { hasText: 'Salmon' }).first().getAttribute('href');

    await page.locator(`.gym-plan-crop a[href="${href}"]`).click();

    await expect(page).toHaveURL(new RegExp(`${href}$`));
});

// How red a spot of the canvas is, given from its middle in CSS pixels: a red dot also where it is drawn pale.
const redness = (canvas, spot) => canvas.evaluate((c, [x, y]) => {
    if (!c.clientWidth) {
        return 0; // not laid out yet
    }
    const k = c.width / c.clientWidth;
    const [r, g] = c.getContext('2d').getImageData(c.width / 2 + x * k, c.height / 2 + y * k, 1, 1).data;
    return r - g;
}, spot);

test('while adding, the others show, a tap beside one places, and the next add has it too', async ({ page, world, browserName }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const url = `${sectionUrl(world.mapGyms.one, 'Slab')}/add`;
    await open(page, world.users.hugo, url);
    const canvas = page.locator('.boulder-spot canvas');
    const takeOff = page.getByRole('button', { name: 'Take it off the map' });
    const red = page.getByRole('button', { name: 'Red', exact: true });
    const add = page.getByRole('button', { name: /Add boulder|It's another one, add it/ });
    // The two engines may share one world: each places its own, above or below the middle.
    const dy = browserName === 'chromium' ? -55 : 55;
    // Beside the grade's letters, inside the dot.
    const spot = [0, dy - 8];

    await clickUntil(red, () => expect(red).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
    await page.getByRole('button', { name: '6A', exact: true }).click();
    const size = await canvas.boundingBox();
    const position = { x: size.width / 2, y: size.height / 2 + dy };
    await expect(async () => {
        await canvas.click({ position });
        await expect(takeOff).toBeVisible({ timeout: 1000 });
    }).toPass();
    await add.click();
    await expect(page.locator('.add-list a.section-boulder')).toHaveCount(1);
    await expect(takeOff).toHaveCount(0);
    await expect.poll(() => redness(canvas, spot)).toBeGreaterThan(60);

    await canvas.click({ position: { x: position.x + 6, y: position.y } });
    await expect(takeOff).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`${url}$`));

    await page.goto(url);
    await expect.poll(() => redness(canvas, spot)).toBeGreaterThan(60);
});

for (const [width, height] of [[390, 844], [1280, 800]]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of a section's map at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height });
            await page.emulateMedia({ colorScheme });
            const shoot = async name => {
                await page.waitForTimeout(500);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${colorScheme}.png`) });
            };
            // A canvas its script has not sized yet is 300 wide.
            const drawn = canvas => expect.poll(() => canvas.evaluate(c => c.width)).not.toBe(300);
            await open(page, world.users.hugo, sectionUrl(world.mapGyms.floors, 'Comp wall'));
            await drawn(picture(page));
            await shoot('section-map');
            if (width === 390) {
                await page.goto(`${sectionUrl(world.mapGyms.floors, 'Comp wall')}/add`);
                const canvas = page.locator('.boulder-spot canvas');
                await drawn(canvas);
                await canvas.evaluate(c => c.scrollIntoView({ block: 'center' }));
                await shoot('section-map-add');
            }
        });
    }
}
