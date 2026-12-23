// The "more" menu on a beta clip, on a phone: it opens inside the clip, whose strip cuts off what stands out, on the side
// its button is on. The button is on the left where the right corner has the delete cross.
import { test, expect, signIn } from '../harness/fixtures.mjs';

test.use({ viewport: { width: 390, height: 844 } });

const whose = {
    "another climber's clip on a wall": ({ users, walls }) => [users.carol, `/walls/${walls.alpha.id}/boulders/${walls.alpha.boulder}`, 'right'],
    'a clip in a section, for who runs the gym': ({ users, gym }) => [users.hugo, `/gyms/${gym.id}/boulders/${gym.boulders.filmed}`, 'left'],
};

for (const [name, of] of Object.entries(whose)) {
    test(`the menu opens inside the clip: ${name}`, async ({ page, world }) => {
        const [user, url, side] = of(world);
        await signIn(page, user, '/walls');
        await page.goto(url);
        const clip = page.locator('.beta-tile-wrap').filter({ has: page.locator('.beta-more') }).first();
        const items = clip.locator('.content-menu-items');
        await expect(clip.locator('.beta-tile')).toBeEnabled(); // the page is live
        await clip.locator('.content-menu-button').click();
        await expect(items).toBeVisible();

        const [tile, button, menu] = await Promise.all([clip, clip.locator('.content-menu-button'), items].map(part => part.boundingBox()));
        expect(menu.width).toBeLessThanOrEqual(96);
        expect(menu.x).toBeGreaterThanOrEqual(tile.x);
        expect(menu.x + menu.width).toBeLessThanOrEqual(tile.x + tile.width);
        const edge = box => (side === 'left' ? box.x : box.x + box.width);
        expect(Math.abs(edge(menu) - edge(button))).toBeLessThan(1);
        for (const item of await items.locator('.content-menu-item').all()) {
            await item.click({ trial: true });
        }
    });
}
