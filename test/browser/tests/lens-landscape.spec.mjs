// Press and hold on the photo shows the magnifier: on the page and in full screen, with the phone upright (the full-screen
// photo is then drawn a quarter turn round) and held sideways, before and after zooming in. The magnifier shows the spot
// under the finger and stands straight above it. Pictures in .out/shots. The photo's edges: lens-above.spec.mjs.
import { test, expect } from '../harness/fixtures.mjs';
import { UPRIGHT, SIDEWAYS, onScreen, touch, lens, press, expectAbove, zoomIn, open, openStage } from '../harness/lens.mjs';

test.use({ phone: 'iPhone 13' });

const SPOTS = [[0.31, 0.22], [0.52, 0.47], [0.72, 0.81]];

async function pressShowsTheSpot(page, layer, { turned = false, marks }) {
    let pressed = 0;
    for (const spot of SPOTS) {
        const at = await onScreen(page, layer, spot);
        if (!at.free) {
            continue;
        }

        pressed++;
        const shown = await press(page, at, `the magnifier at ${spot}`);
        expect(Math.abs(shown.fx - spot[0]), `${spot}: across the photo`).toBeLessThan(0.01);
        expect(Math.abs(shown.fy - spot[1]), `${spot}: down the photo`).toBeLessThan(0.01);
        expect(shown.turned, 'the way up the viewer holds the phone').toBe(turned);
        expect(shown.marks, "the boulder's holds in the magnifier").toBe(marks);
        expectAbove(shown, at, turned);

        // It follows the finger while it is held.
        const next = [spot[0] + 0.03, spot[1] + 0.02];
        const to = await onScreen(page, layer, next);
        await touch(page, 'touchmove', to);
        const moved = await lens(page);
        expect(Math.abs(moved.fx - next[0]) + Math.abs(moved.fy - next[1]), 'following the finger').toBeLessThan(0.02);
        expectAbove(moved, to, turned);
        if (pressed === 1) {
            await page.screenshot({ path: `.out/shots/lens-${test.info().title.replace(/[^a-z0-9]+/gi, '-')}-${test.info().project.name}.png` });
        }

        await touch(page, 'touchend', to);
        expect(await lens(page)).toBeNull();
    }

    expect(pressed, 'spots pressed').toBeGreaterThan(0);
}

for (const [way, size] of [['upright', UPRIGHT], ['sideways', SIDEWAYS]]) {
    for (const what of ['boulder', 'wall']) {
        test(`${what} page, phone ${way}`, async ({ page, world }) => {
            await open(page, world, what, size);
            await page.locator('.photo-editor img.wall-photo').first().evaluate(i => i.scrollIntoView({ block: 'center' }));
            await pressShowsTheSpot(page, '.photo-editor', { marks: what === 'boulder' });
        });
    }

    test(`full screen, phone ${way}`, async ({ page, world }) => {
        await open(page, world, 'boulder', size);
        await openStage(page, way === 'upright');
        const how = { turned: way === 'upright', marks: true };
        await pressShowsTheSpot(page, '.bw-stage-world', how);
        await zoomIn(page, '.bw-stage-viewport');
        await pressShowsTheSpot(page, '.bw-stage-world', how);
    });
}
