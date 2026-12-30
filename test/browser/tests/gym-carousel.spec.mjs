// A gym's page: info, map and sections as pages to swipe between on a phone, side by side in a wide window. The finger is
// real touch input, which only Chromium's protocol offers.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { finger } from '../harness/finger.mjs';
import { forgetFilter } from '../harness/gym-filter.mjs';
import { mapReady, pageAtRest, turnTo } from '../harness/gym-pages.mjs';

const PHONE = [390, 844];
const title = page => page.locator('.gym-map-sheet .gym-map-title h2');
const scale = async page => Number(await page.locator('.gym-map-stage').getAttribute('data-scale'));
const noCard = page => expect(page.locator('.gym-map[data-card]')).toHaveCount(0);
const box = (page, selector) => page.locator(selector).boundingBox();

test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));

async function open(page, world, [width, height] = PHONE, { user = 'finn', gym = world.mapGyms.floors, query = '' } = {}) {
    await page.setViewportSize({ width, height });
    await signIn(page, world.users[user], `/gyms/${gym.id}${query}`);
    // Live: the carousel's script listens on the track.
    await page.waitForFunction(() => !!document.querySelector('.gym-pages .wall-carousel')?._bwCarousel);
}

async function openMap(page, world, size) {
    await open(page, world, size);
    await forgetFilter(page);
    await page.waitForTimeout(500);
}

// One finger across the middle of the map, by dx and dy.
async function swipe(page, dx, dy = 0) {
    const map = await box(page, '.gym-map canvas');
    const [x, y] = [map.x + map.width / 2 - dx / 2, map.y + map.height / 2 - dy / 2];
    const hand = await finger(page, 'touch');
    await hand.down({ x, y });
    for (let step = 1; step <= 12; step++) {
        await hand.move({ x: x + dx * step / 12, y: y + dy * step / 12 });
        await page.waitForTimeout(16);
    }
    await hand.up();
}

async function zoomIn(page) {
    const map = await box(page, '.gym-map canvas');
    await page.mouse.move(map.x + map.width / 2, map.y + map.height / 2);
    await page.keyboard.down('Control');
    const before = await scale(page);
    await expect.poll(async () => {
        await page.mouse.wheel(0, -60);
        return await scale(page) > before * 1.8;
    }, { intervals: [100] }).toBe(true);
    await page.keyboard.up('Control');
    await page.waitForTimeout(400);
}

test('one finger turns the page while the whole floor shows, and moves the map once it is zoomed', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'real touch input needs the Chromium protocol');
    await openMap(page, world);
    await noCard(page);
    expect(await pageAtRest(page)).toBe('map');
    const whole = await scale(page);

    await swipe(page, -240);
    await expect.poll(() => pageAtRest(page)).toBe('list');
    await expect(page).toHaveURL(/view=list/);
    await expect(page.locator('.carousel-names [aria-current]')).toHaveText('Sections');
    await expect(page.locator('.gym-pages .dot.active')).toHaveAccessibleName('Sections');
    await turnTo(page, 'Map');
    await expect(page).not.toHaveURL(/view=/);
    await swipe(page, 240);
    await expect.poll(() => pageAtRest(page)).toBe('info');
    await expect(page).toHaveURL(/view=info/);
    await turnTo(page, 'Map');
    expect(await scale(page), 'a swipe leaves the floor as it was').toBeCloseTo(whole, 1);

    await zoomIn(page);
    await expect(page.locator('.gym-map-whole')).toBeVisible();
    await swipe(page, -200, -20);
    await page.waitForTimeout(700);
    expect(await pageAtRest(page)).toBe('map');
    await page.locator('.gym-map-whole').click();
    await expect.poll(() => scale(page)).toBeCloseTo(whole, 1);
    await expect(page.locator('.gym-map-whole')).toBeHidden();
    await swipe(page, -240);
    await expect.poll(() => pageAtRest(page)).toBe('list');
});

test('the arrow keys and a sideways wheel turn the pages', async ({ page, world }) => {
    await openMap(page, world);
    // The track settles a moment after it has come to rest; a key in that very moment is taken back.
    for (const [key, at] of [['ArrowRight', 'list'], ['ArrowLeft', 'map'], ['ArrowLeft', 'info']]) {
        await page.keyboard.press(key);
        await expect.poll(() => pageAtRest(page)).toBe(at);
        await page.waitForTimeout(500);
    }
    await turnTo(page, 'Map');
    const map = await box(page, '.gym-map canvas');
    await page.mouse.move(map.x + map.width / 2, map.y + map.height / 2);
    await page.mouse.wheel(120, 0);
    await expect.poll(() => pageAtRest(page)).toBe('list');
});

test('a card comes with a tap, and goes with its cross or a drag down', async ({ page, world }) => {
    const { sections } = world.mapGyms.floors;
    await open(page, world, PHONE, { query: `?section=${sections.Mushroom}` });
    await mapReady(page);
    await expect(title(page)).toHaveText('Mushroom');
    const row = page.locator('.gym-map-sheet .section-boulder').first();
    await expect(row).toBeVisible();
    const framed = await scale(page);

    // A boulder's row shows the boulder here; closing it leads back to the section, and that to the map.
    const name = page.locator('.gym-map-boulder .attempt-btn.send');
    await clickUntil(row, () => expect(name).toBeVisible({ timeout: 1000 }));
    await expect(page).not.toHaveURL(/\/boulders\//);
    await page.locator('.gym-map-close').click();
    await expect(title(page)).toHaveText('Mushroom');
    await page.getByRole('button', { name: 'Close Mushroom' }).click();
    await noCard(page);
    await expect(page).not.toHaveURL(/section=/);
    await expect.poll(() => scale(page), 'the whole floor again').toBeLessThan(framed);

    await turnTo(page, 'Sections');
    await page.locator('.gym-list .gym-map-card', { hasText: 'Mushroom' }).click();
    await page.getByRole('button', { name: 'Show on the map' }).click();
    await expect.poll(() => pageAtRest(page)).toBe('map');
    await expect(title(page)).toHaveText('Mushroom');
    await page.waitForTimeout(500);
    const head = await box(page, '.gym-map-sheet-head');
    await page.mouse.move(head.x + 120, head.y + 8);
    await page.mouse.down();
    await page.mouse.move(head.x + 120, page.viewportSize().height - 20, { steps: 10 });
    await page.mouse.up();
    await noCard(page);
});

test('a section opens in the list\'s place, and Back finds the list where it was', async ({ page, world }) => {
    await open(page, world, [390, 600], { query: '?view=list' });
    await expect.poll(() => pageAtRest(page)).toBe('list');
    const list = page.locator('.gym-list-page');
    const card = page.locator('.gym-list .gym-map-card', { hasText: 'Gallery slab' });
    await card.scrollIntoViewIfNeeded();
    const top = await list.evaluate(el => el.scrollTop);
    expect(top).toBeGreaterThan(50);
    const back = page.locator('.gym-list-open').getByRole('button', { name: 'Back', exact: true });
    await clickUntil(card, () => expect(back).toBeVisible({ timeout: 1000 }));
    await expect(back).toBeFocused();
    expect(await list.evaluate(el => el.scrollTop)).toBe(0);
    await back.click();
    await expect(card).toBeFocused();
    expect(Math.abs(await list.evaluate(el => el.scrollTop) - top)).toBeLessThanOrEqual(2);

    // To its page and back in the browser: the section stands open in the list again.
    await card.click();
    await expect(page).toHaveURL(/section=/);
    await page.locator('.gym-list-open').getByRole('link', { name: 'Gallery slab', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Gallery slab' })).toBeVisible();
    await page.goBack();
    await expect(back).toBeVisible();
    await expect.poll(() => pageAtRest(page)).toBe('list');
});

test('a gym without a map has two pages and opens on its sections', async ({ page, world }) => {
    await open(page, world, PHONE, { gym: world.gym });
    await expect(page.locator('.carousel-names button')).toHaveText(['Info', 'Sections']);
    await expect.poll(() => pageAtRest(page)).toBe('list');
    await expect(page.locator('.gym-map canvas')).toHaveCount(0);
    await turnTo(page, 'Info');
    await expect(page.locator('.gym-where')).toContainText('Hafenstrasse 12');
    await page.setViewportSize({ width: 1280, height: 800 });
    await expect(page.locator('.carousel-names')).toBeHidden();
    const [info, list] = [await box(page, '.gym-info-page'), await box(page, '.gym-list-page')];
    expect(info.x + info.width).toBeLessThanOrEqual(list.x + 1);
    expect(info.y).toBeCloseTo(list.y, 0);
});

test('at 1280 all three stand side by side, and a section opens in the right column', async ({ page, world }) => {
    await openMap(page, world, [1280, 800]);
    const [info, map, list] = [await box(page, '.gym-info-page'), await box(page, '.gym-map canvas'), await box(page, '.gym-list-page')];
    expect(info.x + info.width).toBeLessThanOrEqual(map.x + 1);
    expect(map.x + map.width).toBeLessThanOrEqual(list.x + 1);
    expect(list.x + list.width).toBeLessThanOrEqual(1281);
    await page.keyboard.press('ArrowRight');
    await page.waitForTimeout(500);
    await expect(page).not.toHaveURL(/view=/);

    await page.locator('.gym-list .gym-map-card', { hasText: 'Mushroom' }).click();
    await expect(title(page)).toHaveText('Mushroom');
    const card = await box(page, '.gym-map-sheet');
    expect(card.x).toBeCloseTo(list.x, 0);
    expect(card.height).toBeCloseTo(list.height, 0);
    await expect(page.locator('.gym-where')).toBeVisible();
    await expect(page.locator('.gym-map-grip')).toBeHidden();
    await page.getByRole('button', { name: 'Close Mushroom' }).click();
    await noCard(page);
    await expect(page.locator('.gym-list .gym-map-card').first()).toBeVisible();
});

test('at 1024 one column beside the map changes between sections and info', async ({ page, world }) => {
    await openMap(page, world, [1024, 768]);
    const [info, list] = [page.locator('.gym-info-page'), page.locator('.gym-list-page')];
    await expect(list).toBeVisible();
    await expect(info).toBeHidden();
    await turnTo(page, 'Info');
    await expect(info).toBeVisible();
    await expect(list).toBeHidden();
    await expect(page.locator('.gym-map canvas')).toBeVisible();
    // A phone's width again: the same page shows.
    await page.setViewportSize({ width: 390, height: 844 });
    await expect.poll(() => pageAtRest(page)).toBe('info');
});

test('at 1024 Info and Sections close the card that stands in their place', async ({ page, world }) => {
    const { sections } = world.mapGyms.floors;
    await open(page, world, [1024, 768], { query: `?section=${sections.Mushroom}` });
    await mapReady(page);
    const names = page.locator('.carousel-beside');
    await expect(title(page)).toHaveText('Mushroom');
    await names.getByRole('button', { name: 'Info', exact: true }).click();
    await noCard(page);
    await expect(page.locator('.gym-where')).toBeVisible();
    await expect(page).not.toHaveURL(/section=/);

    // A boulder's card gives way to its section's elsewhere; here both go.
    await names.getByRole('button', { name: 'Sections', exact: true }).click();
    await page.locator('.gym-list .gym-map-card', { hasText: 'Mushroom' }).click();
    const row = page.locator('.gym-map-sheet .section-boulder').first();
    await clickUntil(row, () => expect(page.locator('.gym-map-boulder')).toBeVisible({ timeout: 1000 }));
    await names.getByRole('button', { name: 'Sections', exact: true }).click();
    await noCard(page);
    await expect(page.locator('.gym-list .gym-map-card').first()).toBeVisible();
});

test('beside the map the focus goes into the card and back, and Tab follows what one sees', async ({ page, world }) => {
    for (const size of [[1024, 768], [1280, 800]]) {
        await openMap(page, world, size);
        await mapReady(page);
        const card = page.locator('.gym-list .gym-map-card', { hasText: 'Mushroom' });
        const back = page.getByRole('button', { name: 'Close Mushroom' });
        await card.focus();
        await page.keyboard.press('Enter');
        await expect(back).toBeFocused();
        await page.keyboard.press('Enter');
        await noCard(page);
        await expect(card).toBeFocused();
    }

    await page.setViewportSize({ width: 1024, height: 768 });
    const names = page.locator('.carousel-beside');
    await expect(names.getByRole('button')).toHaveText(['Sections', 'Info']);
    await expect(names.locator('[aria-current]')).toHaveText('Sections');
    await names.getByRole('button', { name: 'Sections' }).focus();
    await page.keyboard.press('Tab');
    await expect(names.getByRole('button', { name: 'Info' })).toBeFocused();
});

test('only the gym\'s team has the box to run it', async ({ page, world }) => {
    await open(page, world, PHONE, { user: 'hugo', query: '?view=info' });
    await expect.poll(() => pageAtRest(page)).toBe('info');
    const team = page.locator('.gym-team');
    for (const name of [/^Setting plan/, /^Change the map/, /^Settings/]) {
        await expect(team.getByRole('link', { name })).toBeVisible();
    }
    await expect(team).toContainText('You are its maintainer.');
    await open(page, world, PHONE, { query: '?view=info' });
    await expect(page.locator('.gym-where')).toBeVisible();
    await expect(team).toHaveCount(0);
});
