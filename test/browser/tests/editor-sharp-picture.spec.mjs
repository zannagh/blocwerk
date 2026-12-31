// The wall editor on a phone, on a wall with a sharp picture from a scan (SeedSharpPicture): zoomed in, the scan's tile
// shows over the photo and under the holds, a hold is still tapped and dragged, and the switch takes the tile away.
// BW_SHOTS=<folder> also writes one screenshot with the sharp picture and one without.
import path from 'node:path';
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, card, closeMenu, layersButton } from '../harness/wall-phone.mjs';

const SIZE = { width: 390, height: 844 };
test.afterEach(({ page }) => leaveEditors(page));

const layer = page => page.locator('.editing .scan-zoom-layer');

/** The middle of the shown photo on the screen, where the seed has a hold. */
const middle = page => page.locator('.editing img.wall-photo').evaluate(img => {
    const r = img.getBoundingClientRect();
    return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
});

const viewportOf = page => page.locator('.editing .photo-viewport');
const zoomOf = page => viewportOf(page).evaluate(v => v._bwModel.getZoom());

/** From the zoom the editor opens at to three times that: the seeded tile fades in between 1.5 and 3 times. */
async function zoomIn(page) {
    const opening = await zoomOf(page);
    await viewportOf(page).evaluate((v, to) => window.bwViewport.zoomTo(v, to), opening * 3.2);
    await expect(layer(page)).toHaveAttribute('data-bw-scan-strength', '1.00');
    await expect(layer(page).locator('img.loaded')).toHaveCount(1);
}

async function flipSwitch(page) {
    await layersButton(page).click();
    await page.getByRole('checkbox', { name: 'Sharp picture' }).click();
    await closeMenu(page);
}

async function shot(page, name) {
    if (process.env.BW_SHOTS) {
        await page.screenshot({ path: path.join(process.env.BW_SHOTS, `${name}-${test.info().project.name}.png`) });
    }
}

test('the editor opens on the plain photo, although a phone opens it zoomed in', async ({ page, world }) => {
    await openPhoneEditor(page, world, SIZE, world.users.sid, world.walls.sharp);
    await expect.poll(() => zoomOf(page)).toBeGreaterThan(1.5);
    await expect(layer(page)).toHaveAttribute('data-bw-scan-strength', '0.00');
    await expect(layer(page).locator('img')).toHaveCount(0);
});

test('the sharp picture lies under the holds, which are still tapped and dragged', async ({ page, world }) => {
    await openPhoneEditor(page, world, SIZE, world.users.sid, world.walls.sharp);
    await zoomIn(page);
    const at = await middle(page);
    const id = await page.evaluate(({ x, y }) => document.elementFromPoint(x, y).closest('svg.hold-overlay > [data-hold]')?.dataset.hold, at);
    expect(id).toBeTruthy();
    const [photo, tiles] = [await page.locator('.editing img.wall-photo').boundingBox(), await layer(page).boundingBox()];
    for (const key of ['x', 'y', 'width', 'height']) {
        expect(Math.abs(photo[key] - tiles[key])).toBeLessThan(1);
    }

    await page.mouse.click(at.x, at.y);
    await expect(card(page)).toBeVisible();

    const hold = page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]`).first();
    const from = await hold.boundingBox();
    await page.mouse.move(at.x, at.y);
    await page.mouse.down();
    await page.mouse.move(at.x + 40, at.y + 30, { steps: 8 });
    await page.mouse.up();
    await expect.poll(async () => Math.round((await hold.boundingBox()).x - from.x)).toBeGreaterThan(25);
    await expect(layer(page).locator('img.loaded')).toHaveCount(1);
});

test('switched off, only the photo is there, also when the editor is opened again', async ({ page, world }) => {
    await openPhoneEditor(page, world, SIZE, world.users.sid, world.walls.sharp);
    await zoomIn(page);
    await shot(page, 'sharp-on');
    await flipSwitch(page);
    await expect(layer(page)).toHaveCount(0);
    await shot(page, 'sharp-off');

    await openPhoneEditor(page, world, SIZE, world.users.sid, world.walls.sharp);
    await expect(layer(page)).toHaveCount(0);
    await flipSwitch(page);
    await zoomIn(page);
});
