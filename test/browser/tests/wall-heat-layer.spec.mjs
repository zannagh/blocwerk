// The heat map as a layer of the new wall editor, on Wes's Large wall: 30 boulders use some of its 800 holds.
import { test, expect, leaveEditors } from '../harness/fixtures.mjs';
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
