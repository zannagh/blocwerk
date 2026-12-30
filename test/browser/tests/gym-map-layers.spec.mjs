// Climbing walls, mats, stairs and a wall line's thickness: drawn, published, and what a tap on the gym's page does with them.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { mapReady } from '../harness/gym-pages.mjs';
import { offColour, onPage, salmon } from '../harness/gym-map-canvas.mjs';

const state = page => page.locator('.gym-build-state');
const button = (page, name) => page.getByRole('button', { name, exact: typeof name === 'string' }).filter({ visible: true });
const tool = (page, name) => page.locator(`.gb-tool[data-key="${name}"]:visible`).click();
const title = page => page.locator('.gym-map-title h2');

async function accept(page) {
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
}

// A spot of the floor (26 x 20) on the builder's canvas, fitted with 12 px around it: the page's pixels and the scale.
async function onBuilder(page, x, y) {
    const box = await page.locator('.gym-build-stage canvas').boundingBox();
    const s = Math.min((box.width - 24) / 26, (box.height - 24) / 20, 60);
    return { at: [box.x + box.width / 2 + (x - 13) * s, box.y + box.height / 2 + (y - 10) * s], s };
}

const tap = async (page, x, y, [dx, dy] = [0, 0]) => {
    const [u, v] = (await onBuilder(page, x, y)).at;
    await page.mouse.click(u + dx, v + dy);
};

async function drag(page, from, to) {
    await page.mouse.move(...from);
    await page.mouse.down();
    await page.mouse.move(...to, { steps: 8 });
    await page.mouse.up();
}

async function area(page, name, ...corners) {
    await tool(page, name);
    for (const [x, y] of corners) {
        await tap(page, x, y);
    }
    await button(page, 'Done').click();
}

async function listed(page) {
    await button(page, 'More').click();
    await page.locator('.gb-row[data-key="items"]:visible').click();
    return page.locator('.gb-card:visible .gb-row b');
}

// Of the seeded section (3,3 9,2.5 13,4 14,8 11,11 6,10 3.5,7): its front corners, a climbing wall's back edge.
const BACK = [[14, 8], [11, 11], [6, 10], [3.5, 7]];
const FRONT = [[7, 8], [10, 7]];
const MATS = [[15.5, 9.5], [12.5, 12.5], [14.5, 14.5], [17.5, 11.5]];

// A tap lands on a whole pixel, so a free point is only about where it was aimed.
function near(points, wanted) {
    expect(points).toHaveLength(wanted.length);
    const off = points.flatMap((p, i) => p.map((n, axis) => Math.abs(n - wanted[i][axis])));
    expect(Math.max(...off), `${JSON.stringify(points)} for ${JSON.stringify(wanted)}`).toBeLessThanOrEqual(0.3);
}

for (const width of [390, 1280]) {
    test(`climbing wall, mats and stairs are drawn, published and tapped at ${width}`, async ({ page, world }) => {
        test.setTimeout(120000);
        const gym = world.layerGyms[`${test.info().project.name}-${width}-${test.info().retry}`];
        // What the server hands the builder when it opens: the stored draft.
        await page.addInitScript(() => {
            const parse = JSON.parse;
            JSON.parse = (...args) => {
                const out = parse(...args);
                window.storedMap = (Array.isArray(out) && out.find(a => a?.document?.floors)?.document) || window.storedMap;
                return out;
            };
        });
        await page.setViewportSize({ width, height: 844 });
        await signIn(page, world.users.hugo, `/gyms/${gym.id}/map`);
        await accept(page);
        await expect(state(page)).toHaveText('Saved');

        // The back edge is tapped a few pixels beside the section's slanted corners and takes them; the front stays free.
        await tool(page, 'climbing');
        for (const [x, y] of BACK) {
            await tap(page, x, y, [4, 3]);
        }
        for (const [x, y] of FRONT) {
            await tap(page, x, y);
        }
        await button(page, 'Done').click();
        await area(page, 'mats', ...MATS);
        await button(page, 'Undo').click();
        await expect((await listed(page)).filter({ hasText: 'Mats' })).toHaveCount(0);
        await button(page, 'Redo').click();

        await tool(page, 'stairs');
        await tap(page, 19, 14);
        const corner = await onBuilder(page, 20, 15.8);
        await drag(page, corner.at, (await onBuilder(page, 21, 16.2)).at);
        // The handle that turns stands 34 px beyond the top edge; taken to the right of the middle, a quarter turn.
        const { at: [x, y], s } = await onBuilder(page, 19.5, 14.2);
        await drag(page, [x, y - 2 * s - 34], [x + 2 * s + 34, y]);

        await tool(page, 'move');
        await tap(page, 6, 17);
        await button(page, 'Thick').click();
        await expect(button(page, 'Thick')).toHaveAttribute('aria-pressed', 'true');

        const names = await listed(page);
        for (const name of ['Climbing wall 1', 'Mats 1', 'Stairs 1', 'Wall line 1']) {
            await expect(names.filter({ hasText: name })).toHaveCount(1);
        }

        await expect(state(page)).toHaveText('Saved');
        await page.reload();
        await expect(state(page)).toHaveText('Saved');
        const [floor] = (await page.evaluate(() => window.storedMap)).floors;
        const climbing = floor.climbing[0].points.map(p => [p.x, p.y]);
        expect(climbing.slice(0, BACK.length), 'exactly the section\'s corners').toEqual(BACK);
        near(climbing.slice(BACK.length), FRONT);
        near(floor.mats[0].points.map(p => [p.x, p.y]), MATS);
        expect(floor.stairs[0].turn).toBe(90);
        expect(floor.stairs[0].width).toBeCloseTo(3, 0);
        expect(floor.stairs[0].height).toBeCloseTo(4, 0);
        expect(floor.walls[0].thickness).toBe('thick');

        await page.locator('.gb-publish').click();
        for (const name of ['Climbing walls', 'Mats', 'Stairs', 'Wall lines']) {
            await expect(page.locator('.gb-diff:visible')).toContainText(name);
        }
        await button(page, /^Publish \d+ changes?$/).click();
        await expect(page.locator('.gb-publish')).toHaveText('Published');

        await signIn(page, world.users.finn, `/gyms/${gym.id}`);
        await mapReady(page);
        await expect.poll(() => offColour(page, [15, 12], '--map-mats')).toBeLessThanOrEqual(2);
        await expect.poll(() => offColour(page, [12, 9], '--map-older', '--map-climb')).toBeLessThanOrEqual(2);

        await page.mouse.click(...await onPage(page, 15, 12));
        await page.mouse.click(...await onPage(page, 19.5, 14.2));
        await page.waitForTimeout(700);
        // Neither belongs to a section: no card comes.
        await expect(page.locator('.gym-map[data-card]')).toHaveCount(0);
        expect(page.url()).not.toContain('section=');

        await page.mouse.click(...await onPage(page, 11, 9));
        await expect(title(page)).toHaveText('Cellar wall');
        // The sheet rises and the section is framed before its dot stays where it is.
        await page.waitForTimeout(700);
        await expect.poll(() => salmon(page)).not.toBeNull();
        await page.mouse.click(...await salmon(page));
        // The dot opens the boulder in the card; its page is a link.
        await expect(title(page)).toHaveText('Low one');
        await page.locator('.gym-map-title').getByRole('link').click();
        await expect(page).toHaveURL(/\/boulders\//);
    });
}

// Signed out the map is the server's drawing.
test('a visitor sees them too, and a tap on the climbing wall opens its section', async ({ page, world }) => {
    const gym = world.layerGyms.visitor;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/public/gyms/${gym.id}`);
    for (const part of ['climbing', 'mats', 'stairs']) {
        await expect(page.locator(`.gym-plan-${part}`)).toHaveCount(1);
    }
    // The spot (11, 9) of the floor in the drawing, whose viewBox is half a unit wider than the floor on every side.
    const box = await page.locator('.gym-plan-stage > svg').boundingBox();
    const s = Math.min(box.width / 27, box.height / 21);
    await page.mouse.click(box.x + box.width / 2 + (11 - 13) * s, box.y + box.height / 2 + (9 - 10) * s);
    await expect(page).toHaveURL(new RegExp(`/sections/${gym.sections['Cellar wall']}$`));
});
