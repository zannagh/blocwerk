// With the text at twice its size, no boulder page is wider than a narrow phone: nothing to scroll sideways.
import path from 'node:path';
import { test, expect, signIn } from '../harness/fixtures.mjs';

const WIDTHS = [320, 390];

/** How much wider than the screen the page is at 200 % text. BW_PICTURES=<folder> takes pictures. */
async function tooWide(page, url, width, name) {
    await page.setViewportSize({ width, height: 800 });
    await page.goto(url);
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.attempt-buttons, .public-main h1').first()).toBeVisible();
    await page.addStyleTag({ content: 'html { font-size: 200% !important; } .bw-consent { display: none !important; }' });
    const over = () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    if (process.env.BW_PICTURES) {
        const file = `${test.info().project.name}-${name}-${width}.png`;
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, file), fullPage: true });
    }
    return over();
}

async function expectFits(page, url, name) {
    for (const width of WIDTHS) {
        expect.soft(await tooWide(page, url, width, name), `${name} at ${width} px is wider than the screen by`).toBe(0);
    }
}

test('a section\'s boulder fits the screen', async ({ page, world }) => {
    const { gym } = world;
    const url = `/gyms/${gym.id}/boulders/${gym.boulders.climbed}`;
    await signIn(page, world.users.hugo, url);
    await expectFits(page, url, 'section');
});

test('a wall\'s boulder fits the screen', async ({ page, world }) => {
    const wall = world.walls.alpha;
    const url = `/walls/${wall.id}/boulders/${wall.boulder}`;
    await signIn(page, world.users.alice, url);
    await expectFits(page, url, 'wall');
});

test('a gym\'s boulder fits the screen of a visitor', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.goto(`/public/gyms/${gym.id}/sections/${gym.sections.Mushroom}`);
    await expectFits(page, await page.locator('.public-boulder-row').first().getAttribute('href'), 'visitor');
});
