// The boulder browser by hold type: the landing (All, By Hold Type, By Style, My projects, Favorites), the hold-type cards with greyed-out empty
// ones, the list of one type with its families, the boulder page's type (inferred "from holds", or set) and back to the
// same list, setting and clearing the type on the boulder page, and the same browsing in the offline client. The Grips
// wall (seed/SeedHoldTypes.cs) is only listed here: 6 rows (the variant folds into its family), Jug 1, Crimp 2 (Crimpy and
// the family), Heel hook 1 (Jug set, which has Jug and Heel hook set), Pinch, Sloper, Pocket and Toe hook empty, one Warmup boulder.
import { test, expect, signIn, saved, clickUntil } from '../harness/fixtures.mjs';
import { precacheAs, expectClient } from '../harness/client.mjs';
import { liveWall } from '../harness/box.mjs';

const PHONE = { width: 402, height: 874 }; // iPhone 16 Pro
const listPage = page => page.locator('.wall-carousel > .wall-page').nth(3);
const card = (scope, key) => scope.locator(`.style-card[data-card="${key}"]`);
const rows = scope => scope.locator('.boulder-card');

async function open(page, world, query) {
    const wall = world.walls.grips;
    await signIn(page, world.users.gina, `/walls/${wall.id}?${query}`);
    await page.goto(`/walls/${wall.id}?${query}`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await liveWall(page);
    return wall;
}

async function expectFits(page, scope) {
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
    const bottom = await scope.locator('.style-card').last().evaluate(el => el.getBoundingClientRect().bottom);
    expect(bottom).toBeLessThanOrEqual(PHONE.height);
}

test('phone: landing, hold-type cards, a type\'s list, its boulder and back again', async ({ page, world }) => {
    await page.setViewportSize(PHONE);
    await open(page, world, 'view=boulders');
    const list = listPage(page);
    await expect(list.locator('.style-card')).toHaveCount(5);
    await expect(card(list, 'all').locator('.style-card-count')).toHaveText('6');
    await expect(card(list, 'holds').locator('.style-card-count')).toHaveText('3');
    await expect(card(list, 'styles').locator('.style-card-count')).toHaveText('1');
    await expectFits(page, list);
    await page.screenshot({ path: '../../.out/holds-landing-402.png' });

    await card(list, 'holds').click();
    await expect(page).toHaveURL(/browse=holds/);
    await expect(list.locator('.style-card')).toHaveCount(7);
    await expect(card(list, 'jug').locator('.style-card-count')).toHaveText('1');
    await expect(card(list, 'crimp').locator('.style-card-count')).toHaveText('2');
    await expect(card(list, 'heel-hook').locator('.style-card-count')).toHaveText('1');
    for (const empty of ['pinch', 'sloper', 'pocket', 'toe-hook']) {
        await expect(card(list, empty)).toHaveClass(/is-empty/);
        await expect(card(list, empty)).toHaveAttribute('aria-disabled', 'true');
    }
    // An empty card is no link: tapping it stays on the cards.
    await card(list, 'pinch').click();
    await expect(page).toHaveURL(/browse=holds/);
    await expectFits(page, list);
    await page.screenshot({ path: '../../.out/holds-cards-402.png' });

    await card(list, 'crimp').click();
    await expect(page).toHaveURL(/hold=crimp/);
    await expect(rows(list)).toHaveCount(2);
    await expect(rows(list).filter({ hasText: 'Family base' })).toHaveCount(1);
    await expect(list.locator('[data-browse-current]')).toContainText('Crimp');

    await rows(list).filter({ hasText: 'Crimpy' }).click();
    await expect(page).toHaveURL(/\/boulders\/.*hold=crimp/);
    await expect(page.locator('[data-hold-type-panel]')).toContainText('Crimp · from holds');
    await expect(page.locator('[data-hold-type-panel] .style-pick[data-hold-type="crimp"]')).toHaveClass(/inferred/);
    await page.screenshot({ path: '../../.out/holds-boulder-402.png' });
    await page.locator('.back-link').click();
    await expect(page).toHaveURL(/hold=crimp/);
    await expect(rows(list)).toHaveCount(2);

    // The browser's back button and a reload keep the list; the bar goes up a level at a time.
    await rows(list).first().click();
    await expect(page).toHaveURL(/\/boulders\//);
    await page.goBack();
    await expect(rows(list)).toHaveCount(2);
    await page.reload();
    await expect(rows(list)).toHaveCount(2);
    await list.locator('[data-browse-back]').click();
    await expect(page).toHaveURL(/browse=holds/);
    await expect(list.locator('.style-card')).toHaveCount(7);

    // A hook, set by hand, files its boulder too: Jug set shows both of its types and no "from holds".
    await card(list, 'heel-hook').click();
    await expect(page).toHaveURL(/hold=heel-hook/);
    await expect(rows(list)).toHaveCount(1);
    await expect(rows(list).first()).toContainText('Jug set');
    await rows(list).first().click();
    await expect(page.locator('[data-hold-type-panel] .style-pick[aria-pressed="true"]')).toHaveCount(2);
    await expect(page.locator('[data-hold-type-panel]')).not.toContainText('from holds');
    await page.locator('.back-link').click();
    await expect(page).toHaveURL(/hold=heel-hook/);
    await list.locator('[data-browse-back]').click();
    await expect(list.locator('.style-card')).toHaveCount(7);
    await list.locator('[data-browse-back]').click();
    await expect(list.locator('.style-card')).toHaveCount(5);
});

// The panel shows a pick at once and saves it with every pick disabled: the next click waits for the save. Right after a
// navigation the page may not be interactive yet, so the click is repeated until the pick shows.
async function pick(page, button, pressed) {
    await saved(page, button);
    await clickUntil(button, () => expect(button).toHaveAttribute('aria-pressed', pressed, { timeout: 1000 }));
    await saved(page, button);
}

// "Override me" is the one boulder this file changes, and the cards and the offline client count it. Whatever a failed run
// (or the other browser) left set is cleared before and after, so one failure does not turn into three.
async function clearOverride(page, world) {
    const wall = world.walls.grips;
    await page.goto(`/walls/${wall.id}?view=boulders&style=all`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    await rows(listPage(page)).filter({ hasText: 'Override me' }).click();
    const pressed = page.locator('[data-hold-type-panel] .style-pick[aria-pressed="true"]');
    await expect(page.locator('[data-hold-type-panel]')).toBeVisible();
    for (const type of await pressed.evaluateAll(picks => picks.map(p => p.dataset.holdType))) {
        await pick(page, page.locator(`[data-hold-type-panel] .style-pick[data-hold-type="${type}"]`), 'false');
    }
}

test.afterEach(async ({ page, world }, testInfo) => {
    if (testInfo.title.startsWith('the boulder page sets') && testInfo.status !== testInfo.expectedStatus) {
        await clearOverride(page, world);
    }
});

test('the boulder page sets several hold types, a hook among them, and clears them again', async ({ page, world }) => {
    const wall = await open(page, world, 'view=boulders&style=all');
    await clearOverride(page, world);
    const sloper = page.locator('[data-hold-type-panel] .style-pick[data-hold-type="sloper"]');
    const toe = page.locator('[data-hold-type-panel] .style-pick[data-hold-type="toe-hook"]');
    await expect(page.locator('[data-hold-type-panel]')).toContainText('None yet');
    await pick(page, sloper, 'true');
    await pick(page, toe, 'true');
    await page.reload();
    await expect(sloper).toHaveAttribute('aria-pressed', 'true');
    await expect(toe).toHaveAttribute('aria-pressed', 'true');

    await page.goto(`/walls/${wall.id}?view=boulders&browse=holds`);
    await expect(card(listPage(page), 'sloper').locator('.style-card-count')).toHaveText('1');
    await expect(card(listPage(page), 'toe-hook').locator('.style-card-count')).toHaveText('1');
    await card(listPage(page), 'toe-hook').click();
    await rows(listPage(page)).filter({ hasText: 'Override me' }).click();

    // Cleared, the holds decide again (this boulder has none), and the wall is as seeded for the next browser.
    await pick(page, sloper, 'false');
    await pick(page, toe, 'false');
    await page.reload();
    await expect(sloper).toHaveAttribute('aria-pressed', 'false');
    await expect(toe).toHaveAttribute('aria-pressed', 'false');
    await page.goto(`/walls/${wall.id}?view=boulders&browse=holds`);
    await expect(card(listPage(page), 'sloper')).toHaveClass(/is-empty/);
    await expect(card(listPage(page), 'toe-hook')).toHaveClass(/is-empty/);
});

test('offline client: the same levels, cards and list at phone width', async ({ page, world, server }) => {
    await page.setViewportSize(PHONE);
    const wall = world.walls.grips;
    expect(await precacheAs(page, server, world.users.gina, `/walls/${wall.id}`)).toBe('complete');
    await server.unreachable();
    await expectClient(page, `/walls/${wall.id}`);
    await expect(page.locator('.style-card')).toHaveCount(5);
    await expect(card(page, 'holds').locator('.style-card-count')).toHaveText('3');
    // The offline landing keeps the wall's photo above the cards, so the cards are one screen of their own below it.
    const landing = await page.locator('nav.style-cards').evaluate(el => el.getBoundingClientRect().height);
    expect(landing).toBeLessThanOrEqual(PHONE.height);
    await page.screenshot({ path: '../../.out/holds-client-landing-390.png' });

    await card(page, 'holds').click();
    await expect(page).toHaveURL(/browse=holds/);
    await expect(page.locator('.style-card')).toHaveCount(7);
    await expect(card(page, 'pinch')).toHaveAttribute('aria-disabled', 'true');
    await expect(card(page, 'heel-hook').locator('.style-card-count')).toHaveText('1');
    await expectFits(page, page);
    await card(page, 'crimp').click();
    await expect(page).toHaveURL(/hold=crimp/);
    await expect(rows(page)).toHaveCount(2);

    await rows(page).filter({ hasText: 'Crimpy' }).click();
    await expect(page.locator('.hold-type-badge')).toContainText('from holds');
    await page.screenshot({ path: '../../.out/holds-client-boulder-402.png' });
    await page.locator('.back-link').click();
    await expect(page).toHaveURL(/hold=crimp/);
    await expect(rows(page)).toHaveCount(2);
    await page.locator('[data-browse-back]').click();
    await expect(page.locator('.style-card')).toHaveCount(7);
    await card(page, 'heel-hook').click();
    await expect(page).toHaveURL(/hold=heel-hook/);
    await expect(rows(page)).toHaveCount(1);
    await page.locator('[data-browse-back]').click();
    await page.locator('[data-browse-back]').click();
    await expect(page.locator('.style-card')).toHaveCount(5);
});
