// The new wall editor on a phone, on Wes's Large wall: nothing that opens, closes or is picked changes the size or the
// place of the photo, nor what of it is shown.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

/** The photo's box on the screen, and what of the photo it shows. */
const photo = page => page.locator('.editing .photo-viewport').evaluate(v => {
    const b = v.getBoundingClientRect(), i = v.querySelector('img.wall-photo').getBoundingClientRect();
    return [b.x, b.y, b.width, b.height, i.x, i.y, i.width, i.height].map(Math.round);
});

/** By script, so that nothing is scrolled into view for it. */
const press = locator => locator.evaluate(e => e.click());

test('the photo stays where it is while menus, chips and the card open and close', async ({ page, world }) => {
    await page.setViewportSize({ width: 393, height: 852 });
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeAttached({ timeout: 1500 }));
    await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
    await page.waitForTimeout(1000);
    const before = await photo(page), moved = [];
    const still = async what => {
        await page.waitForTimeout(300);
        const now = await photo(page);
        if (String(now) !== String(before)) {
            moved.push(`${what}: ${now} instead of ${before}`);
        }
    };

    const layers = page.locator('[title="Layers and highlights"], [aria-label="Layers and highlights"]').filter({ visible: true });
    await press(layers);
    await expect(page.locator('.wall-layers')).toBeVisible();
    await still('Layers opened');
    await press(page.getByRole('radio', { name: 'Changes' }));
    await expect(page.locator('.wall-chips')).toBeVisible();
    await still('chips opened');
    await press(page.locator('.wall-layers [aria-label="Close"]'));
    await expect(page.locator('.wall-layers')).toHaveCount(0);
    await still('Layers closed');
    await press(page.locator('.wall-chip[data-only="moved"]'));
    await still('one kind chosen');
    await press(page.locator('.wall-chip-stop'));
    await expect(page.locator('.wall-chips')).toBeHidden();
    await still('chips closed');
    expect(moved).toEqual([]);
});
