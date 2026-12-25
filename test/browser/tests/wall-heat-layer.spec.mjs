// The heat map as a layer of the new wall editor, on Wes's Large wall: 30 boulders use some of its 800 holds.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, layersButton, closeMenu, pickHold, wrongPlaces, PHONES } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const cloud = page => page.locator('.editing canvas.usage-heat');
const scale = page => page.locator('.wall-heat-scale .heat-legend');
const heat = async (page, on) => {
    await layersButton(page).click();
    await page.getByRole('checkbox', { name: 'Heat map' }).setChecked(on);
    await closeMenu(page);
};

test('the heat map is off, comes with its scale, and leaves room for the card and the walk', async ({ page, world }) => {
    await openPhoneEditor(page, world, PHONES[0]);
    await expect(cloud(page)).toHaveCount(0);
    await heat(page, true);
    await expect(scale(page)).toContainText('Heavily used (8)');
    expect((await scale(page).boundingBox()).height, 'in one line').toBeLessThan(60);
    // Painted, and not in one colour.
    await expect.poll(() => cloud(page).evaluate(c => {
        const d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data, seen = new Set();
        for (let i = 0; i < d.length; i += 4 * 97) {
            seen.add(`${d[i]} ${d[i + 1]} ${d[i + 2]}`);
        }

        return seen.size;
    })).toBeGreaterThan(20);
    expect(await cloud(page).evaluate(c => getComputedStyle(c).opacity)).toBe('0.66');
    expect(await wrongPlaces(page)).toEqual([]);

    await pickHold(page, 5);
    await expect(scale(page)).toBeHidden();
    await page.getByRole('button', { name: 'Let go of this hold' }).click();
    await expect(scale(page)).toBeVisible();

    await layersButton(page).click();
    await page.getByRole('radio', { name: 'Usage' }).check();
    await closeMenu(page);
    await expect(page.locator('.wall-walk')).toContainText('holds in use');
    await expect(scale(page)).toBeHidden();
    expect(await cloud(page).evaluate(c => getComputedStyle(c).opacity)).toBe('1');

    await page.locator('.wall-chip-stop').click();
    await heat(page, false);
    await expect(cloud(page)).toHaveCount(0);
    await expect(scale(page)).toHaveCount(0);
});

test('on a wide screen the chips and the scale stand on the photo, in every size of the window', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    const layers = page.locator('.bw-toolbar button[title="Layers and highlights"]');
    await layers.click();
    await page.getByRole('checkbox', { name: 'Heat map' }).check();
    await layers.click();
    const photo = page.locator('.editing .photo-viewport'), chips = page.locator('.wall-chip:visible');
    // How far the element's box reaches over the photo's left and right edge.
    const outside = async element => {
        const [e, p] = [await element.boundingBox(), await photo.boundingBox()];
        return Math.max(p.x - e.x, e.x + e.width - p.x - p.width);
    };
    for (const size of [{ width: 1280, height: 900 }, { width: 1600, height: 700 }, { width: 1100, height: 900 }]) {
        await page.setViewportSize(size);
        await expect.poll(() => outside(scale(page)), `the scale at ${size.width}`).toBeLessThanOrEqual(0);
    }

    await layers.click();
    await page.getByRole('radio', { name: 'Changes' }).check();
    await layers.click();
    for (const size of [{ width: 1600, height: 700 }, { width: 1280, height: 900 }]) {
        await page.setViewportSize(size);
        await expect.poll(() => outside(chips.first()), `the first chip at ${size.width}`).toBeLessThanOrEqual(0);
        await expect.poll(() => outside(chips.last()), `the last chip at ${size.width}`).toBeLessThanOrEqual(0);
    }

    // The walk stands in the middle of the same photo: the scale is beside it, or away.
    const covered = () => page.evaluate(() => {
        const [scale, walk] = ['.wall-heat-scale .heat-legend', '.wall-walk'].map(css => document.querySelector(css).getBoundingClientRect());
        return scale.width === 0 ? 'away' : Math.max(0, Math.min(scale.right, walk.right) - Math.max(scale.left, walk.left));
    });
    await expect(page.locator('.wall-walk')).toBeVisible();
    for (const [size, wanted] of [[{ width: 1280, height: 600 }, 'away'], [{ width: 2000, height: 1300 }, 0]]) {
        await page.setViewportSize(size);
        await expect.poll(covered, `the scale and the walk at ${size.width}x${size.height}`).toBe(wanted);
    }
});
