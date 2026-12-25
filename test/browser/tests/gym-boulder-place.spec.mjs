// A boulder's place on the gym's map, set in its form. BW_PICTURES names a folder that gets pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const TAKE_OFF = 'Take it off the map';

/** Opens the page, past the cookie bar. */
async function open(page, user, url) {
    await signIn(page, user, url);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
}

// Red is what stands in the middle of the canvas only when the dot does: the section there is grey.
const dotInTheMiddle = canvas => canvas.evaluate(c => {
    const [r, g] = c.getContext('2d').getImageData(c.width / 2, c.height / 2, 1, 1).data;
    return r - g > 80;
});

/** Picks red and 6A, taps the middle of the section, which the canvas shows in its middle. */
async function fillIn(page) {
    const red = page.getByRole('button', { name: 'Red', exact: true });
    await clickUntil(red, () => expect(red).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
    await page.getByRole('button', { name: '6A', exact: true }).click();
    const canvas = page.locator('.boulder-spot canvas');
    const takeOff = page.getByRole('button', { name: TAKE_OFF });
    await clickUntil(canvas, () => expect(takeOff).toBeVisible({ timeout: 1000 }));
    await expect.poll(() => dotInTheMiddle(canvas)).toBe(true);
}

async function addPlaced(page) {
    await fillIn(page);
    await page.getByRole('button', { name: /Add boulder|It's another one, add it/ }).click();
    const added = page.locator('.add-list a.section-boulder').first();
    await expect(added).toBeVisible();
    await expect(page.getByRole('button', { name: TAKE_OFF })).toHaveCount(0);
    return added.getAttribute('href');
}

const addPage = gym => `/gyms/${gym.id}/sections/${gym.sections.Slab}/add`;

test('a place tapped while adding is there when the boulder is edited, and can be taken off', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await open(page, world.users.hugo, addPage(world.mapGyms.one));
    const boulder = await addPlaced(page);
    const canvas = page.locator('.boulder-spot canvas');
    const takeOff = page.getByRole('button', { name: TAKE_OFF });
    const save = page.getByRole('button', { name: 'Save', exact: true });

    await page.goto(`${boulder}/edit`);
    await expect(takeOff).toBeVisible();
    await expect.poll(() => dotInTheMiddle(canvas)).toBe(true);
    await clickUntil(takeOff, () => expect(takeOff).toHaveCount(0, { timeout: 1000 }));
    await expect.poll(() => dotInTheMiddle(canvas)).toBe(false);
    await save.click();
    await expect(page).not.toHaveURL(/\/edit$/);

    await page.goto(`${boulder}/edit`);
    await expect(save).toBeEnabled();
    await expect(canvas).toBeVisible();
    await expect(takeOff).toHaveCount(0);
    const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(wide, 'nothing scrolls sideways').toBeLessThanOrEqual(0);
});

test('without its script the form says so and adds as before', async ({ page, world, server }) => {
    await server.faults([{ path: '^/js/gym-map-spot\\.js', status: 503 }]);
    await open(page, world.users.hugo, addPage(world.mapGyms.one));
    await expect(page.getByText("The map can't be shown right now.")).toBeVisible();
    await expect(page.locator('.boulder-spot canvas')).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Add boulder' })).toBeVisible();
});

for (const [width, height] of [[390, 844], [1280, 800]]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of a boulder's place at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height });
            await page.emulateMedia({ colorScheme });
            const shoot = async name => {
                await page.locator('.boulder-spot').evaluate(e => e.scrollIntoView({ block: 'center' }));
                await page.waitForTimeout(500);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${colorScheme}.png`) });
            };
            await open(page, world.users.hugo, addPage(world.mapGyms.floors).replace(/sections\/[^/]*/, `sections/${world.mapGyms.floors.sections.Mushroom}`));
            await expect(page.locator('.boulder-spot canvas')).toBeVisible();
            await fillIn(page);
            await shoot('add');
            const boulder = await addPlaced(page);
            await page.goto(`${boulder}/edit`);
            await expect(page.getByRole('button', { name: TAKE_OFF })).toBeVisible();
            await expect.poll(() => dotInTheMiddle(page.locator('.boulder-spot canvas'))).toBe(true);
            await shoot('edit');
        });
    }
}
