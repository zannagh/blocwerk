// A gym's page with its published map. BW_PICTURES names a folder that gets pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { forgetFilter, onlySalmon, openFilter } from '../harness/gym-filter.mjs';
import { salmon } from '../harness/gym-map-canvas.mjs';
import { mapReady, turnTo } from '../harness/gym-pages.mjs';

const SIZES = [[390, 844], [768, 1024], [1280, 800], [844, 390]];

for (const [width, height] of SIZES) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of the gym's map at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height });
            await page.emulateMedia({ colorScheme });
            await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
            const cookies = page.getByRole('button', { name: 'OK', exact: true });
            await expect(cookies).toBeVisible();
            await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
            const shoot = async name => {
                await page.waitForTimeout(700);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${colorScheme}.png`) });
            };
            const button = name => page.getByRole('button', { name, exact: true });
            const floor = name => clickUntil(button(name), () => expect(button(name)).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
            await mapReady(page);
            await shoot('opened');
            await page.locator('.gym-map-head .content-menu-button').click();
            await expect(page.getByRole('button', { name: 'Report', exact: true })).toBeInViewport({ ratio: 1 });
            await shoot('menu');
            await page.locator('.gym-map-head .content-menu-button').click();
            await page.goto(`/gyms/${world.mapGyms.floors.id}?section=${world.mapGyms.floors.sections.Mushroom}`);
            await mapReady(page);
            await expect(page.locator('.section-boulder').first()).toBeVisible();
            await shoot('section');
            const canvas = await page.locator('.gym-map canvas').boundingBox();
            await page.mouse.move(canvas.x + canvas.width / 2, canvas.y + 120);
            await page.keyboard.down('Control');
            await page.mouse.wheel(0, -500);
            await page.mouse.wheel(0, -500);
            await page.keyboard.up('Control');
            await shoot('zoomed');
            await button('Close Mushroom').click();
            await openFilter(page);
            await button('Red').click();
            await button('Blue').click();
            await shoot('filter');
            await page.getByRole('button', { name: /^Show \d+ boulders?$/ }).click();
            await shoot('filtered');
            await turnTo(page, 'Sections');
            await shoot('filtered-list');
            await page.goto(`/gyms/${world.mapGyms.floors.id}`);
            await mapReady(page);
            // The colours picked above are remembered, and a set filter adds its count to the floors' names.
            await forgetFilter(page);
            await floor('Upstairs');
            await shoot('upstairs');
            await turnTo(page, 'Sections');
            await shoot('list');
            await turnTo(page, 'Info');
            await shoot('info');
            await turnTo(page, width >= 900 || width > height ? 'Sections' : 'Map');
            await floor('Roof terrace');
            await shoot('nomap');
            for (const [name, gym] of [['one', world.mapGyms.one], ['empty', world.mapGyms.empty]]) {
                await page.goto(`/gyms/${gym.id}`);
                await mapReady(page);
                await shoot(name);
            }

            const long = Object.entries(world.mapGyms.one.sections).find(([name]) => name.startsWith('Competition'));
            await page.goto(`/gyms/${world.mapGyms.one.id}?section=${long[1]}`);
            await expect(page.locator('.section-boulder').first()).toBeVisible();
            await shoot('long-name');
        });
    }
}

const sideways = page => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

async function openMap(page, world, width, height = 844) {
    await page.setViewportSize({ width, height });
    await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await mapReady(page);
    await forgetFilter(page);
}

// Where a point of the ground floor (26 x 34, outline 1,1 to 25,33) lies on the page, fitted as gym-map.js does: the
// legend above, the sheet's low 74 px below where it lies over the map.
async function onPage(page, width, [px, py]) {
    const canvas = await page.locator('.gym-map canvas').boundingBox();
    const [top, right, bottom, left] = (await page.locator('.gym-map-stage').getAttribute('data-free')).split(' ').map(Number);
    const w = canvas.width - left - right;
    const h = canvas.height - top - bottom;
    const s = Math.min(w / 24, h / 32, 60);
    return [canvas.x + left + (w - 24 * s) / 2 + (px - 1) * s, canvas.y + top + (h - 32 * s) / 2 + (py - 1) * s];
}

for (const width of [390, 1280]) {
    test(`a tap on the map opens a section, and Back from a boulder comes back to it at ${width}`, async ({ page, world }) => {
        await openMap(page, world, width);
        await page.mouse.click(...await onPage(page, width, [13, 16]));
        const title = page.locator('.gym-map-title h2');
        await expect(title).toHaveText('Mushroom');
        await expect(page).toHaveURL(new RegExp(`section=${world.mapGyms.floors.sections.Mushroom}`));
        // Its row shows a boulder in the card, whose name leads to its page.
        await page.locator('.gym-map-sheet .section-boulder').first().click();
        await expect(page.locator('.gym-map-boulder .attempt-btn.send')).toBeVisible();
        await page.locator('.gym-map-title').getByRole('link').click();
        await expect(page).toHaveURL(/\/boulders\//);
        // The address changes before the boulder's page is drawn: the map has to be gone before going back.
        await expect(title).toHaveCount(0);
        await page.goBack();
        await expect(title).toHaveText('Mushroom');
    });

    test(`the list, the map and the other floor at ${width}`, async ({ page, world }) => {
        await openMap(page, world, width);
        const button = name => page.getByRole('button', { name, exact: true });
        const press = name => clickUntil(button(name), () => expect(button(name)).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
        await press('Upstairs');
        await expect(page).toHaveURL(/floor=/);
        // The list has every floor, whichever the map shows.
        await turnTo(page, 'Sections');
        await expect(page.locator('.gym-list .gym-map-set')).toHaveText(['Ground floor', 'Upstairs', 'Roof terrace', 'Not on the map']);
        // The latest set stands first on its floor, and other specs set boulders here: the order is not this test's.
        const names = page.locator('.gym-map-card-name');
        await expect(names).toHaveCount(10);
        expect((await names.allTextContents()).sort()).toEqual([
            'Sawtooth', 'Mushroom', 'Comp wall', 'Long overhang', 'Entrance slab', 'Cave', 'Gallery slab', 'Kids\' corner', 'Parapet', 'Training board'].sort());
    });
}

for (const width of [390, 1280]) {
    test(`a filter by colour counts its match, and Back from its dot keeps the filter at ${width}`, async ({ page, world }) => {
        await openMap(page, world, width);
        const title = page.locator('.gym-map-title h2');
        const matches = page.locator('.gym-list-bar h2');
        // The filter's card lies over the floor, which keeps its size.
        const scale = async () => Number(await page.locator('.gym-map-stage').getAttribute('data-scale'));
        await page.waitForTimeout(700);
        const whole = await scale();
        await openFilter(page);
        await page.waitForTimeout(700);
        expect(await scale()).toBeCloseTo(whole, 1);
        await expect.poll(() => salmon(page), 'the whole floor has no dots').toBeNull();
        await onlySalmon(page);
        await expect.poll(() => salmon(page), 'the dot that matches shows at once').not.toBeNull();
        await forgetFilter(page);
        await expect.poll(() => salmon(page), 'and goes with the filter').toBeNull();
        await onlySalmon(page);
        await expect(matches).toHaveText('1 boulder matches');
        await expect(page.getByRole('button', { name: 'Ground floor , 1 match' })).toBeVisible();
        await expect(page).toHaveURL(/color=salmon/);
        expect(await sideways(page), 'the filtered map does not scroll sideways').toBeLessThanOrEqual(0);
        // The card is gone and the floor is fitted again before the dot lies where it is computed.
        await page.waitForTimeout(700);
        await page.mouse.click(...await onPage(page, width, [12, 18]));
        // The dot opens the boulder in the sheet, with its log buttons; its page is a link (or the sheet dragged up).
        await expect(page.locator('.gym-map-boulder .attempt-btn.send')).toBeVisible();
        await page.locator('.gym-map-title').getByRole('link').click();
        await expect(page).toHaveURL(/\/boulders\//);
        await expect(title).toHaveCount(0);
        await page.goBack();
        await expect(matches).toHaveText('1 boulder matches');
        await expect(page).toHaveURL(/color=salmon/);
        // Leave nothing remembered for the next test.
        await forgetFilter(page);
    });
}

test('a section shown on the map from the list lies above the sheet', async ({ page, world }) => {
    await openMap(page, world, 390);
    const button = name => page.getByRole('button', { name, exact: true });
    await turnTo(page, 'Sections');
    await page.locator('.gym-map-card', { hasText: 'Mushroom' }).click();
    await button('Show on the map').click();
    const canvas = page.locator('.gym-map canvas');
    await expect(page.locator('.gym-pages')).toHaveAttribute('data-page', '1');
    await page.waitForTimeout(900);

    // Beside the middle of what the sheet leaves free, clear of the dots: a tap beside every section would close it.
    const [map, sheet] = [await canvas.boundingBox(), await page.locator('.gym-map-sheet').boundingBox()];
    await page.mouse.click(map.x + map.width / 2 - 30, (map.y + 38 + sheet.y - 10) / 2 - 45);
    await page.waitForTimeout(600);
    await expect(page.locator('.gym-map-title h2')).toHaveText('Mushroom');
});

test('on a phone on its side the filter shows its colours, grades and buttons at once', async ({ page, world }) => {
    await openMap(page, world, 844, 390);
    await openFilter(page);
    const box = async selector => page.locator(`.gym-map-sheet ${selector}`).last().boundingBox();
    const [colour, grade, done] = [await box('.gym-map-pick button'), await box('select.grade-select'), await box('.btn-primary')];
    expect(colour.y + colour.height, 'the last colour above the grades').toBeLessThanOrEqual(grade.y);
    expect(grade.y + grade.height, 'the grades clear of the buttons that stay').toBeLessThanOrEqual(done.y);
    const bar = await page.locator('.bw-tabbar').boundingBox();
    expect(done.y + done.height).toBeLessThanOrEqual(bar.y + 1);
});

test('without its script the page shows the list', async ({ page, world, server }) => {
    await server.faults([{ path: '^/js/gym-map\\.js', status: 503 }]);
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
    await expect(page.locator('.gym-pages')).toHaveAttribute('data-page', '2');
    await expect(page.locator('.gym-map-card').first()).toBeInViewport();
});

test('the map fits a small phone: no scrolling of the page, nothing sideways', async ({ page, world }) => {
    await openMap(page, world, 390);
    const down = await page.evaluate(() => document.documentElement.scrollHeight - document.documentElement.clientHeight);
    expect.soft(down, 'the page does not scroll at 390').toBeLessThanOrEqual(0);
    await page.setViewportSize({ width: 320, height: 640 });
    await expect.poll(() => sideways(page), { message: 'nothing scrolls sideways at 320' }).toBeLessThanOrEqual(0);
});

for (const [width, height] of SIZES) {
    test(`nothing of the map scrolls sideways at ${width}`, async ({ page, world }) => {
        const { floors, one, empty } = world.mapGyms;
        const button = name => page.getByRole('button', { name, exact: true });
        const press = name => clickUntil(button(name), () => expect(button(name)).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
        const fits = name => expect.soft.poll(() => sideways(page), { message: `${name} does not scroll sideways` }).toBeLessThanOrEqual(0);
        await openMap(page, world, width, height);
        await fits('opened');
        await press('Upstairs');
        await fits('the other floor');
        await turnTo(page, 'Info');
        await fits('the info');
        await turnTo(page, 'Sections');
        await fits('the list');
        if (width < 900 && width < height) {
            await turnTo(page, 'Map');
        }
        await press('Roof terrace');
        await fits('a floor without a map');
        const long = Object.entries(one.sections).find(([name]) => name.startsWith('Competition'))[1];
        for (const [name, address] of [['a section', `${floors.id}?section=${floors.sections.Mushroom}`], ['a long name', `${one.id}?section=${long}`]]) {
            await page.goto(`/gyms/${address}`);
            await expect(page.locator('.section-boulder').first()).toBeVisible();
            await fits(name);
        }
        for (const [name, gym] of [['one floor', one], ['an empty map', empty]]) {
            await page.goto(`/gyms/${gym.id}`);
            await mapReady(page);
            await fits(name);
        }
    });
}
