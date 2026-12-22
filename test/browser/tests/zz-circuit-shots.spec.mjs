// Temporary: pictures for the pull requests, never committed.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const OUT = '/private/tmp/claude-502/s/303456969187/scratchpad/shots-top';
const live = page => page.waitForFunction(() => window.blocwerkConnection?.circuitOpened() && window.blocwerkConnection.status() === 'connected');

async function shoot(page, locator, name) {
    for (const [width, height] of [[390, 844], [1280, 900]]) {
        await page.setViewportSize({ width, height });
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await locator.scrollIntoViewIfNeeded();
            await page.waitForTimeout(400);
            await page.screenshot({ path: `${OUT}/${name}-${width}-${colorScheme}.png` });
        }
    }
}

test('a circuit in the list, on its page and in the form, and half steps once the wall allows them', async ({ page, world }) => {
    test.setTimeout(240000);
    const wall = world.walls.busy;
    await signIn(page, world.users.pam, `/walls/${wall.id}?view=boulders&style=all`);
    await live(page);
    const card = page.locator('.boulder-card', { hasText: 'Round the wall' }).first();
    await expect(card).toContainText('5–6B');
    await shoot(page, card, 'list');

    await page.goto(`/walls/${wall.id}/boulders/${wall.boulder}`);
    await live(page);
    await shoot(page, page.locator('.attempt-section').first(), 'boulder');

    await page.goto(`/walls/${wall.id}/boulders/${wall.boulder}/revise`);
    await live(page);
    const editor = page.locator('.lap-grades-editor');
    await expect(editor.locator('select')).toHaveCount(2);
    await editor.getByRole('button', { name: 'Add a lap' }).click();
    await expect(editor.locator('select')).toHaveCount(3);
    await shoot(page, editor, 'form');
    await expect(page.locator('.grade-select option', { hasText: '6B+/6C' })).toHaveCount(0);
});
