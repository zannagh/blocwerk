// A page first arrives as finished HTML, then the live page takes its place. What somebody has unfolded or folded by then
// stays so, on every page, and a tap on such a line that is under way in that moment counts.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';
import { tapAcross, waysFor } from '../harness/finger.mjs';

test.use({ hasTouch: true });

// One test opens the page that adds a boulder. A tab that only closes would keep the deploy gate busy for 12 minutes.
test.afterEach(({ page }) => leaveEditors(page));

const isOpen = part => part.evaluate(e => e.open);
const line = part => part.locator('summary').first();

test('what was unfolded before the page is live stays unfolded, and can be folded again', async ({ page, world }) => {
    test.setTimeout(120000);
    const { alpha } = world.walls;
    const boulder = `/walls/${alpha.id}/boulders/${alpha.boulder}`;
    const pages = [[world.users.carol, boulder, '.backdate-card'], [world.users.hugo, '/profile', '.profile-name-edit'],
        [world.users.hugo, `/gyms/${world.gym.id}/sections/${world.gym.sections.Slab}`, '.section-manage']];
    for (const [user, url, selector] of pages) {
        await signIn(page, user, '/walls');
        await openFirstHtml(page, url);
        const part = page.locator(selector).filter({ visible: true }).first();
        expect(await isOpen(part), url).toBe(false);
        await line(part).click();
        expect(await isOpen(part), url).toBe(true);
        await goLive(page);
        await expect.poll(() => isOpen(part), url).toBe(true);
        await page.waitForTimeout(500);
        expect(await isOpen(part), url).toBe(true);
        await line(part).click();
        await page.waitForTimeout(500);
        expect(await isOpen(part), url).toBe(false);
    }
});

test('of several parts alike, only the one that was unfolded is', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, '/profile?tab=account');
    const parts = page.locator('details.profile-collapsible');
    const named = async () => (await parts.evaluateAll(all => all.filter(p => p.open).map(p => p.querySelector('summary').textContent.trim())));
    expect(await parts.count()).toBeGreaterThan(2);
    expect(await named()).toEqual([]);
    const second = (await line(parts.nth(1)).textContent()).trim();
    await line(parts.nth(1)).click();
    await goLive(page);
    await expect.poll(named).toEqual([second]);
    await page.waitForTimeout(500);
    expect(await named()).toEqual([second]);
});

test('a part that comes unfolded and is folded stays folded', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    await openFirstHtml(page, `/walls/${world.walls.alpha.id}/boulders/create`);
    const card = page.locator('details.settings-card[open]').first();
    const title = await line(card).textContent();
    await line(card).click();
    await goLive(page);
    const same = page.locator('details.settings-card').filter({ hasText: title.trim() }).first();
    await expect.poll(() => isOpen(same)).toBe(false);
});

test('a tap on the line while the page goes live unfolds it, once', async ({ page, world, browserName }) => {
    const { alpha } = world.walls;
    for (const how of waysFor(browserName)) {
        await signIn(page, world.users.carol, '/walls');
        await openFirstHtml(page, `/walls/${alpha.id}/boulders/${alpha.boulder}`);
        await tapAcross(page, how, '.backdate-card > summary', '.no-such-place');
        await expect.poll(() => isOpen(page.locator('.backdate-card')), how).toBe(true);
    }
});

test("a comment's menu stays open on the same comment when another one has come", async ({ page, world }) => {
    // Two comments by others. Somebody who runs the place would have a delete cross there instead.
    await signIn(page, world.users.finn, '/walls');
    await openFirstHtml(page, `/gyms/${world.gym.id}/boulders/${world.gym.boulders.climbed}`);
    const menus = page.locator('.comment-row .content-menu');
    const names = open => menus.evaluateAll((all, wanted) => all.filter(m => !wanted || m.open).map(m => m.dataset.bwPart), open);
    const all = await names(false);
    expect(all.length).toBeGreaterThan(1);
    expect(new Set(all).size).toBe(all.length);
    // As if the first comment had been written only after this HTML.
    await page.locator('.comment-row').first().evaluate(row => row.remove());
    await line(menus.first()).click();
    expect(await names(true)).toEqual([all[1]]);
    await goLive(page);
    await expect.poll(() => names(false)).toEqual(all);
    await expect.poll(() => names(true)).toEqual([all[1]]);
});

test('from page to page: unfolded on the next one it stays, what was unfolded on the last one is folded there', async ({ page, world }) => {
    const wall = world.walls.variants.id;
    await signIn(page, world.users.vera, `/walls/${wall}?view=boulders&style=all`);
    await page.locator('.boulder-card', { hasText: 'Family parent' }).first().click();
    await expect(page).toHaveURL(/\/boulders\//);
    await openFirstHtml(page, page.url());
    const card = page.locator('.backdate-card');
    const next = async name => {
        const from = new URL(page.url()).pathname;
        await page.locator('.variants-row', { hasText: name }).click();
        await expect.poll(() => new URL(page.url()).pathname).not.toBe(from);
        await expect(page.locator('.boulder-detail h1')).toHaveText(name);
    };
    await line(card).click();
    expect(await isOpen(card)).toBe(true);
    // Not live yet: the next page comes as finished HTML, too.
    await next('Family easy');
    expect(await isOpen(card)).toBe(false);
    await page.waitForTimeout(500);
    expect(await isOpen(card)).toBe(false);

    await line(card).click();
    await page.evaluate(() => { window.__first = document.querySelector('.content button'); });
    await goLive(page);
    await expect.poll(() => isOpen(card)).toBe(true);
    await page.waitForTimeout(500);
    expect(await isOpen(card)).toBe(true);
});

// The script alone, on a small page: what the app's own pages show only by chance.
async function alone(page, html) {
    await page.route('**/parts-alone', route => route.fulfill({ contentType: 'text/html', body: `<!doctype html><main>${html}</main>` }));
    await page.goto('/parts-alone');
    await page.addScriptTag({ path: '../../src/Blocwerk.Web/wwwroot/js/open-parts.js' });
    const put = next => page.evaluate(x => { document.querySelector('main').innerHTML = x; }, next);
    const opened = () => page.locator('details').evaluateAll(all => all.map(d => d.open));
    return { put, opened };
}
const part = '<details class="card"><summary>More</summary><p>Text</p></details>';

test('of parts that are all alike the place decides, but only while there are as many', async ({ page }) => {
    const same = await alone(page, part + part);
    await page.locator('summary').nth(1).click();
    await same.put(part + part);
    await expect.poll(same.opened).toEqual([false, true]);

    const more = await alone(page, part + part);
    await page.locator('summary').nth(1).click();
    await more.put(part + part + part);
    await page.waitForTimeout(300);
    expect(await more.opened()).toEqual([false, false, false]);
});

test('what is unfolded when somebody leaves the page is not carried to the next', async ({ page }) => {
    const { put, opened } = await alone(page, part);
    await page.locator('summary').click();
    await put('<p>Loading...</p>');
    await page.evaluate(() => history.pushState({}, '', '/parts-next'));
    await put(part);
    await page.waitForTimeout(300);
    expect(await opened()).toEqual([false]);
});
