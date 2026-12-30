// A tap on a dot opens the boulder in the gym map's sheet with Send, Flash and Attempt; dragging the sheet up opens the page.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { forgetFilter } from '../harness/gym-filter.mjs';
import { salmon } from '../harness/gym-map-canvas.mjs';

async function open(page, world, width) {
    await page.setViewportSize({ width, height: 844 });
    await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await page.waitForSelector('.gym-map-sheet[data-at]');
    await forgetFilter(page);
}

// The map has settled once its scale and what it leaves free stop changing (they are written on every draw).
async function settled(page) {
    const stage = page.locator('.gym-map-stage');
    let last;
    await expect.poll(async () => {
        const now = `${await stage.getAttribute('data-scale')} ${await stage.getAttribute('data-free')}`;
        const same = now === last;
        last = now;
        return same;
    }).toBe(true);
}

// Salmon only, its dot tapped: the sheet shows the boulder.
async function tapSalmon(page, width) {
    const button = name => page.getByRole('button', { name, exact: true });
    await clickUntil(button('Filter'), () => expect(page.locator('.gym-map-title h2')).toHaveText('Filter', { timeout: 1000 }));
    await button('Salmon').click();
    await button('Show 1 boulder').click();
    await settled(page);
    await page.mouse.click(...await onPage(page, width, [12, 18]));
    await expect(page.locator('.gym-map-boulder .attempt-btn.try')).toBeVisible();
}

// Where a point of the ground floor lies on the page, fitted as gym-map.js does (see gym-map.spec.mjs).
async function onPage(page, width, [px, py]) {
    const canvas = await page.locator('.gym-map canvas').boundingBox();
    const [top, right, bottom, left] = (await page.locator('.gym-map-stage').getAttribute('data-free')).split(' ').map(Number);
    const w = canvas.width - left - right;
    const h = canvas.height - top - bottom;
    const s = Math.min(w / 24, h / 32, 60);
    return [canvas.x + left + (w - 24 * s) / 2 + (px - 1) * s, canvas.y + top + (h - 32 * s) / 2 + (py - 1) * s];
}

for (const width of [390, 1280]) {
    test(`a dot opens its boulder in the sheet with the log buttons, and dragging up opens the page at ${width}`, async ({ page, world }) => {
        await open(page, world, width);
        await tapSalmon(page, width);
        for (const name of ['Attempt', 'Send', 'Flash']) {
            await expect(page.locator('.gym-map-boulder .attempt-btn', { hasText: name })).toBeVisible();
        }
        await expect(page).not.toHaveURL(/\/boulders\//);

        // The map and list buttons and the floors float over the map, and the page has no address line.
        await expect(page.locator('.gym-map-box .gym-map-seg')).toBeVisible();
        // The floors are a slim column, and the floor is fitted beside the buttons, not under them.
        const floors = await page.locator('.gym-map-float .gym-map-floors').boundingBox();
        expect(floors.width).toBeLessThan(60);
        const canvas = await page.locator('.gym-map canvas').boundingBox();
        const [, right, , left] = (await page.locator('.gym-map-stage').getAttribute('data-free')).split(' ').map(Number);
        expect(left).toBeGreaterThanOrEqual(floors.x + floors.width - canvas.x);
        for (const name of ['.gym-map-seg', '.gym-map-filter']) {
            const box = await page.locator(`.gym-map-float ${name}`).boundingBox();
            expect(right, name).toBeGreaterThanOrEqual(canvas.x + canvas.width - box.x);
        }
        await expect(page.locator('.gym-address')).toHaveCount(0);

        // An attempt, not a send: a sent dot is dimmed, and the other specs find it by its colour.
        const boulderId = await page.locator('.gym-map-sheet').getAttribute('data-boulder');
        const sent = [];
        page.on('request', r => r.url().includes('/api/offline/attempts') && sent.push(r.postDataJSON()));
        await page.locator('.gym-map-boulder .attempt-btn.try').click();
        await expect.poll(() => sent.length).toBe(1);
        expect(sent[0]).toMatchObject({ boulderId, type: 'Attempt' });
        await settled(page);
        expect(sent).toHaveLength(1);
        // The dot is still drawn (an attempt does not dim it).
        expect(await salmon(page)).not.toBeNull();
        const grip = await page.locator('.gym-map-grip').boundingBox();
        if (width < 900) {
            await page.mouse.move(grip.x + grip.width / 2, grip.y + grip.height / 2);
            await page.mouse.down();
            await page.mouse.move(grip.x + grip.width / 2, grip.y - 400, { steps: 8 });
            await page.mouse.up();
            await expect(page).toHaveURL(/\/boulders\//);
        } else {
            await page.locator('.gym-map-title').getByRole('link').click();
            await expect(page).toHaveURL(/\/boulders\//);
        }
        // Leave nothing remembered for the next test: the map afresh, its filter cleared.
        await page.goto(`/gyms/${world.mapGyms.floors.id}`);
        await page.waitForSelector('.gym-map-sheet[data-at]');
        await expect(page.locator('.gym-map-clear')).toBeVisible();
        await forgetFilter(page);
    });
}

test('the hint stands right under the grip, and tells when letting go opens the page', async ({ page, world }) => {
    await open(page, world, 390);
    await tapSalmon(page, 390);
    const [up, go] = ['Drag up to open', 'Let go to open'].map(text => page.locator('.gym-map-drag').getByText(text));
    await expect(up).toBeVisible();
    await expect(go).toBeHidden();
    const sheet = await page.locator('.gym-map-sheet').boundingBox();
    const hint = await up.boundingBox();
    expect(hint.y - sheet.y).toBeLessThan(20);
    const last = await page.locator('.gym-map-boulder .attempt-buttons').boundingBox();
    const stage = await page.locator('.gym-map-stage').boundingBox();
    expect(stage.y + stage.height - last.y - last.height, 'the card is as high as what it shows').toBeLessThan(40);

    // A drag that starts on the name is no tap on it, whichever way it goes.
    const name = await page.locator('.gym-map-title a').boundingBox();
    const [x, y] = [name.x + name.width / 2, name.y + name.height / 2];
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x, y - 90, { steps: 6 });
    await expect(go).toBeVisible();
    await page.mouse.move(x, y - 10, { steps: 6 });
    await expect(up).toBeVisible();
    await page.mouse.up();
    await page.waitForTimeout(400);
    await expect(page).not.toHaveURL(/\/boulders\//);
    await page.getByRole('button', { name: 'Close Salmon' }).click();
    await forgetFilter(page);
});

for (const width of [390, 1280]) {
    test(`the name is a link that the keyboard opens, and Back shows the map again, at ${width}`, async ({ page, world }) => {
        await open(page, world, width);
        await tapSalmon(page, width);
        await expect(page.locator('.gym-map-drag')).toBeVisible({ visible: width < 900 });
        const link = page.getByRole('link', { name: 'Salmon', exact: true });
        // The heading cuts long names, so the ring stands round it and not round the link inside.
        await page.keyboard.press('Shift');
        await link.focus();
        await expect(page.locator('.gym-map-title h2')).toHaveCSS('outline-style', 'solid');
        await page.keyboard.press('Enter');
        await expect(page).toHaveURL(/\/boulders\//);
        await expect(page.getByRole('heading', { level: 1, name: 'Salmon' })).toBeVisible();

        // What it is like stands right under the buttons that log it, away from the grade and the comments.
        const style = await page.locator('.boulder-styles-card').boundingBox();
        const log = await page.locator('.attempt-buttons').boundingBox();
        expect(style.y - log.y - log.height).toBeLessThan(40);
        await page.goBack();
        await page.waitForSelector('.gym-map-sheet[data-at]');
        await forgetFilter(page);
    });
}

test('a tap or Enter on the grip steps the sheet and never opens the boulder page', async ({ page, world }) => {
    await open(page, world, 390);
    await tapSalmon(page, 390);
    const sheet = page.locator('.gym-map-sheet');
    const grip = page.locator('.gym-map-grip');
    await expect(sheet).toHaveAttribute('data-at', 'half');
    await grip.click();
    await expect(sheet).toHaveAttribute('data-at', 'full');
    await grip.focus();
    await page.keyboard.press('Enter');
    await expect(sheet).toHaveAttribute('data-at', 'low');
    // Low shows the whole head: the hint, the name and the line under it.
    await settled(page);
    await expect.poll(async () => {
        const words = await page.locator('.gym-map-title p').boundingBox();
        const low = await page.locator('.gym-map-stage').boundingBox();
        return low.y + low.height - words.y - words.height;
    }).toBeGreaterThanOrEqual(0);
    await page.keyboard.press('Enter');
    await expect(sheet).toHaveAttribute('data-at', 'half');
    await settled(page);
    await expect(page).not.toHaveURL(/\/boulders\//);
    await page.getByRole('button', { name: 'Close Salmon' }).click();
    await forgetFilter(page);
});

test('an attempt without a connection waits in the queue and reaches the server once, for this boulder', async ({ page, context, world }) => {
    await open(page, world, 390);
    await tapSalmon(page, 390);
    const boulderId = await page.locator('.gym-map-sheet').getAttribute('data-boulder');
    const sent = [];
    page.on('request', r => r.url().includes('/api/offline/attempts') && sent.push(r.postDataJSON()));
    await context.setOffline(true);
    await page.locator('.gym-map-boulder .attempt-btn.try').click();
    await expect(page.locator('.gym-map-boulder .bw-queued-pip')).toBeVisible();
    await context.setOffline(false);
    await expect.poll(() => sent.filter(a => a.boulderId === boulderId).length, { timeout: 20000 }).toBe(1);
    await expect(page.locator('.gym-map-boulder .bw-queued-pip')).toHaveCount(0);
    await page.getByRole('button', { name: 'Close Salmon' }).click();
    await forgetFilter(page);
});

// BW_PICTURES names a folder that gets pictures of the map with its floating buttons and of a tapped boulder's sheet.
for (const width of [390, 1280]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of the sheet with a boulder, at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.emulateMedia({ colorScheme });
            await open(page, world, width);
            const shoot = async name => {
                await page.waitForTimeout(700);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${colorScheme}.png`) });
            };
            await shoot('map');
            const button = name => page.getByRole('button', { name, exact: true });
            await clickUntil(button('Filter'), () => expect(page.locator('.gym-map-title h2')).toHaveText('Filter', { timeout: 1000 }));
            await button('Salmon').click();
            await button('Show 1 boulder').click();
            await settled(page);
            await page.mouse.click(...await onPage(page, width, [12, 18]));
            await expect(page.locator('.gym-map-boulder .attempt-btn.send')).toBeVisible();
            await shoot('boulder');
            await page.getByRole('button', { name: 'Close Salmon' }).click();
            await forgetFilter(page);
        });
    }
}
