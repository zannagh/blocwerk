// A tap on a dot opens the boulder in the gym map's sheet with Send, Flash and Attempt; dragging the sheet up opens the page.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { filterButton, forgetFilter, onlySalmon } from '../harness/gym-filter.mjs';
import { mapReady } from '../harness/gym-pages.mjs';
import { salmon } from '../harness/gym-map-canvas.mjs';

async function open(page, world, width) {
    await page.setViewportSize({ width, height: 844 });
    await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await mapReady(page);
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
    await onlySalmon(page);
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
        await mapReady(page);
        await expect(filterButton(page)).toHaveAttribute('aria-pressed', 'true');
        await forgetFilter(page);
    });
}

for (const width of [390, 1280]) {
    test(`the floor is fitted clear of the buttons that float over the map at ${width}`, async ({ page, world }) => {
        await open(page, world, width);
        await settled(page);
        const floors = await page.locator('.gym-map-float .gym-map-floors').boundingBox();
        const filter = await filterButton(page).boundingBox();
        const canvas = await page.locator('.gym-map canvas').boundingBox();
        const [top, right, , left] = (await page.locator('.gym-map-stage').getAttribute('data-free')).split(' ').map(Number);
        if (width < 900) {
            // One row above the floor.
            expect(floors.height).toBeLessThan(60);
            expect(top).toBeGreaterThanOrEqual(Math.max(floors.y + floors.height, filter.y + filter.height) - canvas.y);
        } else {
            // A slim column at the left, the filter at the right.
            expect(floors.width).toBeLessThan(60);
            expect(left).toBeGreaterThanOrEqual(floors.x + floors.width - canvas.x);
            expect(right).toBeGreaterThanOrEqual(canvas.x + canvas.width - filter.x);
        }
    });
}

test('the hint stands right under the grip, and tells when letting go opens the page', async ({ page, world }) => {
    await open(page, world, 390);
    await tapSalmon(page, 390);
    // The card grows for a moment, and a drag counts from the height it has when it starts.
    await expect.poll(() => page.locator('.gym-map-sheet').evaluate(card => card.dataset.at === 'half' && card.offsetHeight === Math.round(parseFloat(card.style.height)))).toBe(true);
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
    test(`the name is a link that the keyboard opens, and Back shows the map again, at ${width}`, async ({ page, world, browserName }) => {
        await open(page, world, width);
        await tapSalmon(page, width);
        await expect(page.locator('.gym-map-drag')).toBeVisible({ visible: width < 900 });
        const link = page.getByRole('link', { name: 'Salmon', exact: true });
        const close = page.getByRole('button', { name: 'Close Salmon' });
        await close.press('Shift+Tab');
        // Option-Tab includes links when WebKit's ordinary Tab skips them.
        if (browserName === 'webkit' && !await link.evaluate(a => a === document.activeElement)) {
            await close.press('Alt+Shift+Tab');
        }
        await expect(link).toBeFocused();
        // The heading cuts long names, so the ring stands round it and not round the link inside.
        await expect(page.locator('.gym-map-title h2')).toHaveCSS('outline-style', 'solid');
        await page.keyboard.press('Enter');
        await expect(page).toHaveURL(/\/boulders\//);
        await expect(page.getByRole('heading', { level: 1, name: 'Salmon' })).toBeVisible();

        // What it is like stands right under the buttons that log it, away from the grade and the comments.
        // The page is exchanged once it is interactive: look until both are there, and measure them in that one look.
        let gap;
        await expect.poll(async () => gap = await page.evaluate(() => {
            const [style, log] = ['.boulder-styles-card', '.attempt-buttons'].map(selector => {
                const found = document.querySelectorAll(selector);
                return found.length === 1 && found[0].checkVisibility() ? found[0].getBoundingClientRect() : null;
            });
            return style && log ? style.y - log.bottom : null;
        })).not.toBeNull();
        expect(gap).toBeLessThan(40);
        await page.goBack();
        await mapReady(page);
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
            await onlySalmon(page);
            await settled(page);
            await page.mouse.click(...await onPage(page, width, [12, 18]));
            await expect(page.locator('.gym-map-boulder .attempt-btn.send')).toBeVisible();
            await shoot('boulder');
            await page.getByRole('button', { name: 'Close Salmon' }).click();
            await forgetFilter(page);
        });
    }
}
