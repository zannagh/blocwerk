// The wall page's heat map numbers on Wes's Large wall: a disc keeps its size at every zoom, and more fit when zoomed in.
// Which ones fit: test/js/heat-numbers.test.mjs.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const numbers = page => page.locator('.photo-viewport canvas.heat-numbers');
const zoomTo = (page, zoom) => page.locator('.photo-viewport').first().evaluate((v, z) => v._bwModel.centerOn(0.5, 0.5, z), zoom);

/** The longest dark run of any disc in css pixels: its diameter without the white line, or less, where digits cut into it. */
const discWidth = page => numbers(page).evaluate(c => {
    const d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data, ratio = c.width / c.clientWidth;
    let best = 0;
    for (let y = 0; y < c.height; y++) {
        for (let x = 0, run = 0; x < c.width; x++) {
            const i = 4 * ((y * c.width) + x);
            run = d[i] === 0x1c && d[i + 1] === 0x1c && d[i + 2] === 0x24 && d[i + 3] === 255 ? run + 1 : 0;
            best = Math.max(best, run);
        }
    }

    return best / ratio;
});

for (const size of [{ width: 390, height: 844 }, { width: 1280, height: 900 }]) {
    test(`the numbers come with their button or a closer look, always as large (${size.width}px)`, async ({ page, world }) => {
        await page.setViewportSize(size);
        await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
        await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
        await clickUntil(page.getByTitle('Show how often each area is used'), () => expect(numbers(page)).toBeAttached({ timeout: 1500 }));
        await expect(numbers(page)).toBeHidden();

        await page.getByTitle('Show counts').click();
        await expect(numbers(page)).toBeVisible();
        await expect.poll(() => discWidth(page)).toBeGreaterThan(12);
        const atFit = await discWidth(page);
        expect(atFit).toBeLessThan(21);

        await zoomTo(page, 4);
        await expect.poll(async () => Math.abs(await discWidth(page) - atFit)).toBeLessThan(3);
        await page.getByTitle('Show counts').click();
        await expect(numbers(page), 'close up they are there without the button').toBeVisible();
        await zoomTo(page, 1);
        await expect(numbers(page)).toBeHidden();
    });
}
