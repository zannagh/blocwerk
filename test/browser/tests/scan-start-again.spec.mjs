// "Start this wall again" in the wall settings: it says what goes, asks once, and the wall's page then offers the scan once
// more. Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const section = page => page.locator('section[aria-labelledby="start-again-title"]');
const line = page => page.locator('.photo-status');

async function pictures(page, name, target) {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    for (const [width, height] of [[390, 844], [1280, 800]]) {
        await page.setViewportSize({ width, height });
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.evaluate(() => Promise.all(document.getAnimations().filter(a => a instanceof CSSTransition).map(a => a.finished.catch(() => {}))));
            await target.evaluate(e => e.scrollIntoView({ block: 'center' }));
            expect(await target.evaluate(e => e.scrollWidth <= e.clientWidth)).toBe(true);
            await page.screenshot({ path: `.out/shots/start-again-${name}-${width}-${colorScheme}.png` });
        }
    }
}

test('a wall that has only its first scan is started again', async ({ page, world, browserName }) => {
    test.setTimeout(180000);
    const wall = `/walls/${world.walls[`scanOnly-${browserName}`].id}`;
    await signIn(page, world.users.sina, `${wall}?view=settings`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await expect(line(page)).toHaveCount(0);
    await page.locator('details[data-reveal="wall-panels"]').evaluate(c => { c.open = true; });
    const s = section(page);
    await expect(s).toBeVisible();
    const hint = await s.locator('.hint').boundingBox();
    const button = await s.getByRole('button', { name: 'Throw this scan away and start again' }).boundingBox();
    expect(button.y - (hint.y + hint.height)).toBeGreaterThanOrEqual(8);
    await pictures(page, 'offer', s);

    await s.getByRole('button', { name: 'Throw this scan away and start again' }).click();
    await expect(s).toContainText('The wall loses its 3D model, 1 photo and 4 holds. Changes you made to its holds are lost too.');
    await expect(s).toContainText('This cannot be undone.');
    await pictures(page, 'question', s);
    await s.getByRole('button', { name: 'Cancel' }).click();
    await expect(s.getByRole('button', { name: 'Throw it away' })).toHaveCount(0);

    await s.getByRole('button', { name: 'Throw this scan away and start again' }).click();
    await s.getByRole('button', { name: 'Throw it away' }).click();
    await expect(s).toHaveCount(0);

    // The page was not loaded again: the line comes by itself.
    await expect(line(page)).toContainText('This wall was started again and is empty.');
    await expect(line(page)).toHaveAttribute('role', 'status');

    await page.goto(wall);
    await expect(line(page).getByRole('button')).toHaveText(['Process again']);
    await expect(page.locator('.wall-without-photo')).toBeVisible();
    await pictures(page, 'line', line(page));
});

test('a wall with a hold added after the scan says why it cannot start again', async ({ page, world }) => {
    test.setTimeout(180000);
    await signIn(page, world.users.sina, `/walls/${world.walls.scanOwnHold.id}?view=settings`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await page.locator('details[data-reveal="wall-panels"]').evaluate(c => { c.open = true; });
    const s = section(page);
    await expect(s).toContainText('a hold was added after the scan, and it would be deleted.');
    await expect(s.getByRole('button')).toHaveCount(0);
    await pictures(page, 'stopped', s);
});
