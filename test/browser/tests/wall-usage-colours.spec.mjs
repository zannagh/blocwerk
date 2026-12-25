// The wall page's heat map as colours on the holds, on Wes's Large wall (every third hold is used by 0 to 8 boulders):
// the button beside the lens, the steps' colours on the canvas, the legend, a tap, a closer look, and the cloud again.
// Which step a count has: test/js/usage-colours.test.mjs.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const viewport = page => page.locator('.photo-viewport').first();
const colours = page => page.locator('.photo-viewport canvas.usage-colours');
const cloud = page => page.locator('.photo-viewport canvas.usage-heat');
const legend = page => page.locator('.heat-legend');
/** What the first drawn hold of "Show all holds" is filled with. */
const holdFill = page => viewport(page).locator('.hold-overlay :is(circle, rect, polygon)').first().evaluate(h => getComputedStyle(h).fill);
const zoomTo = (page, zoom) => viewport(page).evaluate((v, z) => v._bwModel.centerOn(0.5, 0.5, z), zoom);

/** Pixels of the canvas in each step colour (painted, so half see-through or more), and the numbers' solid white ones. */
const painted = page => colours(page).evaluate(c => {
    const d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data;
    const wanted = [[0x8f, 0x7b, 0xea], [0xd9, 0x5f, 0xb0], [0xff, 0x8a, 0x5c], [0xff, 0xe6, 0x80]];
    const steps = wanted.map(() => 0);
    let white = 0;
    for (let i = 0; i < d.length; i += 4) {
        if (d[i] === 255 && d[i + 1] === 255 && d[i + 2] === 255 && d[i + 3] === 255) {
            white++;
        }

        const step = d[i + 3] > 150 ? wanted.findIndex(w => w.every((part, k) => Math.abs(d[i + k] - part) < 6)) : -1;
        if (step >= 0) {
            steps[step]++;
        }
    }

    return { colours: steps.filter(n => n > 20).length, white: white / (d.length / 4) };
});

const apart = (a, b) => a.x + a.width <= b.x || b.x + b.width <= a.x || a.y + a.height <= b.y || b.y + b.height <= a.y;

/** The legend lies inside the photo's box and under none of the round buttons. */
async function expectLegendClear(page) {
    const box = await legend(page).boundingBox(), photo = await viewport(page).boundingBox();
    expect(box.x).toBeGreaterThanOrEqual(photo.x);
    expect(box.y).toBeGreaterThanOrEqual(photo.y);
    expect(box.x + box.width).toBeLessThanOrEqual(photo.x + photo.width);
    expect(box.y + box.height).toBeLessThanOrEqual(photo.y + photo.height);
    for (const button of await page.locator('button.heat-tool:visible').all()) {
        expect(apart(box, await button.boundingBox()), `under ${await button.getAttribute('title')}`).toBe(true);
    }
}

/** Taps a used hold near the middle of the photo until its label says so. */
const tapUsedHold = page => expect(async () => {
    const at = await viewport(page).evaluate(v => {
        const used = window.bwHoldTap.items(v).filter(i => i.u > 0);
        const far = i => Math.hypot(i.x - 5000, i.y - 5000);
        const item = used.sort((a, b) => far(a) - far(b))[0];
        const box = v.querySelector('svg.hold-tap-layer').getBoundingClientRect();
        return { x: box.left + (box.width * item.x / 10000), y: box.top + (box.height * item.y / 10000) };
    });
    await page.mouse.click(at.x, at.y);
    await expect(viewport(page).locator('.hold-tap-label')).toContainText(/used by \d+ boulder/, { timeout: 500 });
}).toPass({ timeout: 15000 });

for (const size of [{ width: 390, height: 844 }, { width: 1280, height: 900 }]) {
    test(`the holds take the colour of their step in place of the cloud (${size.width}px)`, async ({ page, world }) => {
        await page.setViewportSize(size);
        await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
        await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
        await clickUntil(page.getByTitle('Show how often each area is used'), () => expect(cloud(page)).toBeAttached({ timeout: 1500 }));

        await page.getByTitle('Colour each hold instead').click();
        await expect.poll(async () => (await painted(page)).colours).toBeGreaterThanOrEqual(3);
        await expect(cloud(page)).toHaveCount(0);
        await expect(page.locator('canvas.heat-numbers')).toHaveCount(0);
        await expect(page.getByTitle('Show counts')).toHaveCount(0);
        await expect(legend(page)).toContainText('Boulders per hold');
        await expectLegendClear(page);
        await tapUsedHold(page);

        // Every hold's outline over the colours, without the paint that would tint them.
        await page.getByTitle('Show all holds').click();
        await expect.poll(() => holdFill(page)).toBe('none');

        // The legend names what is there: on a phone the unused holds get their outline only close up.
        const never = legend(page).getByText('Never', { exact: true });
        await expect(never).toBeVisible({ visible: size.width > 1000 });
        const atFit = (await painted(page)).white;
        await zoomTo(page, 4);
        await expect.poll(async () => (await painted(page)).white, 'the numbers').toBeGreaterThan(atFit + 0.0002);
        await expect(never).toBeVisible();
        await expectLegendClear(page);
        await zoomTo(page, 1);

        await page.getByTitle('Colour each hold instead').click();
        await expect(cloud(page)).toBeAttached();
        await expect(colours(page)).toHaveCount(0);
        await expect(page.getByTitle('Show counts')).toBeVisible();
        expect(await holdFill(page)).not.toBe('none');
    });
}
