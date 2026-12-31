// The wall page says where a new wall's first 3D scan is, to members too; only admins get the reason and the button.
// Pictures at phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { fits, liveWall } from '../harness/box.mjs';

const line = page => page.locator('.photo-status');

// Colours fade over when the scheme changes: a picture taken in the middle shows neither.
async function pictures(page, name) {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    for (const [width, height] of [[390, 844], [1280, 800]]) {
        await page.setViewportSize({ width, height });
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.evaluate(() => Promise.all(document.getAnimations().filter(a => a instanceof CSSTransition).map(a => a.finished.catch(() => {}))));
            await page.screenshot({ path: `.out/shots/scan-line-${name}-${width}-${colorScheme}.png` });
        }
    }
}

const states = {
    scanRuns: { text: 'The 3D scan of this wall is being processed', role: 'status', spins: true },
    scanModel: { text: "The wall's 3D model is ready. Check it and confirm it.", role: 'status', spins: false, check: true },
    scanFailed: { text: 'could not be used yet: one of the photos could not be placed on the scan.', role: 'alert', spins: false, button: 'Retry' },
    scanUpdateFailed: { text: 'could not be put on the wall: The holds could not be saved.', role: 'alert', spins: false, button: 'Process again', link: true },
    scanNotChecked: { text: 'Nobody checked the holds found by the 3D scan for a day', role: 'alert', spins: false, button: 'Process again' },
};

for (const [name, state] of Object.entries(states)) {
    test(`the wall's admin sees the scan's line (${name})`, async ({ page, world }) => {
        await page.setViewportSize({ width: 390, height: 844 });
        await signIn(page, world.users.sina, `/walls/${world.walls[name].id}`);
        await liveWall(page);

        await expect(line(page)).toContainText(state.text);
        await expect(line(page)).toBeInViewport({ ratio: 1 });
        await expect(line(page)).toHaveAttribute('role', state.role);
        await expect(line(page).locator('.photo-status-spinner')).toHaveCount(state.spins ? 1 : 0);
        await expect(line(page).getByRole('button')).toHaveText(state.button ? [state.button] : []);
        await expect(line(page).getByRole('link', { name: 'Open the update' })).toHaveCount(state.link ? 1 : 0);
        await expect(line(page).getByRole('link', { name: 'Check the 3D model' })).toHaveCount(state.check ? 1 : 0);
        // While a scan is on its way the empty wall does not ask for a photo as well; once it stopped, a photo is a way on.
        await expect(page.locator('.wall-without-photo')).toHaveText(
            state.button ? 'This wall has no photo yet. Tap the pencil to add one.' : 'This wall has no photo yet.');
        await fits(line(page));
        if (state.link) {
            // Two equal buttons in one row, also on a phone.
            const [again, open] = await Promise.all([line(page).getByRole('button'), line(page).getByRole('link')].map(b => b.boundingBox()));
            expect(Math.abs(again.y - open.y)).toBeLessThan(1);
            expect(Math.abs(again.height - open.height)).toBeLessThan(1);
        }
        await pictures(page, name);
    });
}

test('a member sees that the scan failed, without its reason and without a button', async ({ page, world }) => {
    await signIn(page, world.users.timo, `/walls/${world.walls.scanFailed.id}`);

    await expect(line(page)).toContainText('The 3D scan of this wall could not be used yet.');
    await expect(line(page)).not.toContainText('could not be placed');
    await expect(line(page).getByRole('button')).toHaveCount(0);
    await pictures(page, 'member');
});

test('Retry after a photo could not be placed offers the photos before starting', async ({ page, world }) => {
    await signIn(page, world.users.sina, `/walls/${world.walls.scanFailed.id}`);
    // The page is live once its own content is; a click before that would be lost.
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached();

    await line(page).getByRole('button', { name: 'Retry' }).click();

    const choices = page.getByRole('group', { name: 'Process this scan' });
    await expect(choices.getByRole('checkbox', { name: 'photos/front.jpg' })).toBeChecked();
    await expect(choices.getByRole('checkbox', { name: 'photos/side.jpg' })).not.toBeChecked();
    await choices.getByRole('button', { name: 'Cancel' }).click();
    await expect(choices).toHaveCount(0);
    await expect(line(page)).toContainText('could not be used yet');
});
