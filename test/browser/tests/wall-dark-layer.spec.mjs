// The new wall editor's dark layer on Wes's Large wall (800 holds): with a highlight everything but the highlighted holds
// goes dark, in overlaps and holes too, it follows zoom, pan, a photo pulled down and a dragged hold, and a wall without the switch has none.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { pickWide } from '../harness/wall-wide.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const openEditor = async (page, user, wall) => {
    await signIn(page, user, `/walls/${wall.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
};

const canvas = page => page.locator('.editing .wall-dark');

/** Nothing but the highlight changes: the kind is set in the browser, as the chips will do. */
const highlight = (page, kind) => canvas(page).evaluate((c, k) => c.setAttribute('data-highlight', k), kind);

/** How dark the layer is (0 to 255) in the middle of each hold; null for a hold outside the visible part. */
const darkness = (page, ids) => canvas(page).evaluate((c, wanted) => {
    const box = c.getBoundingClientRect(), g = c.getContext('2d');
    return wanted.map(id => {
        const r = c.closest('.photo-editor').querySelector(`svg.hold-overlay [data-hold="${id}"]`).getBoundingClientRect();
        const x = (r.left + (r.width / 2) - box.left) * c.width / box.width, y = (r.top + (r.height / 2) - box.top) * c.height / box.height;
        return x < 1 || y < 1 || x > c.width - 1 || y > c.height - 1 ? null : g.getImageData(Math.round(x), Math.round(y), 1, 1).data[3];
    });
}, ids);

/** The holds of the wall by what the spec needs to know about them. */
const holdsOf = async page => {
    await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();     // the holds are in
    return canvas(page).evaluate(readHolds);
};

const readHolds = c => {
    const svg = c.closest('.photo-editor').querySelector('svg.hold-overlay');
    const changed = JSON.parse(c.dataset.kinds).changed;
    const all = [...new Set([...svg.querySelectorAll('[data-hold]')].map(e => e.dataset.hold))];
    const upper = svg.querySelector('[data-hold-on]');
    return {
        all, changed, others: all.filter(id => !changed.includes(id)),
        upper: upper.dataset.hold, base: upper.dataset.holdOn, pocket: svg.querySelector('.hold-pocket').dataset.hold,
    };
};

const zoomTo = (page, id, zoom) => page.locator('.editing .photo-viewport').evaluate((v, [hold, z]) => {
    const e = v.querySelector(`svg.hold-overlay [data-hold="${hold}"]`).getBBox();
    v._bwModel.centerOn((e.x + (e.width / 2)) / 100, (e.y + (e.height / 2)) / 100, z);
}, [id, zoom]);

const DARK = 158;   // 0.62 of 255

/** None of these is dark. Nearly all are clear; over a few lies the outline or the sign of a neighbour. */
const expectBright = seen => {
    expect(seen).not.toContain(DARK);
    expect(seen.filter(d => d === 0).length / seen.length).toBeGreaterThan(0.8);
};

test('a highlight darkens everything but its holds, at every zoom', async ({ page, world }) => {
    await openEditor(page, world.users.wes, world.walls.large);
    const holds = await holdsOf(page);
    expect(holds.all).toHaveLength(800);
    expect(holds.changed.length).toBeGreaterThan(80);
    await expect(canvas(page)).toBeHidden();

    await highlight(page, 'changed');
    await expect(canvas(page)).toBeVisible();
    for (const zoom of [1, 5, 12]) {
        await zoomTo(page, holds.upper, zoom);
        await expect(async () => {
            const [upper, base] = await darkness(page, [holds.upper, holds.base]);
            expect([upper, base]).not.toContain(DARK);      // one sits on the other: the overlap stays bright
            const seen = (await darkness(page, holds.changed.filter(id => id !== holds.pocket))).filter(d => d !== null);
            expectBright(seen);
        }).toPass({ timeout: 5000 });
    }

    // In the hole of a highlighted hold the wall shows, and it is as dark as the rest.
    await zoomTo(page, holds.pocket, 12);
    await expect(async () => expect(await darkness(page, [holds.pocket])).toEqual([DARK])).toPass({ timeout: 5000 });
    await zoomTo(page, holds.pocket, 1);
    await expect(async () => {
        const others = (await darkness(page, holds.others)).filter(d => d !== null);
        expect(others.length).toBeGreaterThan(600);
        expect(others.filter(d => d === DARK).length / others.length).toBeGreaterThan(0.95);     // the rest lies under a neighbour
    }).toPass({ timeout: 5000 });

    await canvas(page).evaluate(c => c.removeAttribute('data-highlight'));
    await expect(canvas(page)).toBeHidden();
});

test('it stays on the photo that is pulled down, and the marks keep their size', async ({ page, world }) => {
    await openEditor(page, world.users.wes, world.walls.large);
    const holds = await holdsOf(page);
    await highlight(page, 'changed');
    await zoomTo(page, holds.upper, 4);
    const view = page.locator('.editing .photo-viewport');
    /** Where the photo's top is in its box, 0 to 1, and how far the dark layer's top is from it, px. */
    const places = () => view.evaluate(v => {
        const [box, photo, dark] = [v, v.firstElementChild, v.querySelector('.wall-dark')].map(e => e.getBoundingClientRect());
        return { top: (photo.top - box.top) / box.height, off: Math.abs(dark.top - photo.top) };
    });
    const acts = [
        [v => v._bwModel.panBy(0, 100000), 4],      // pulled down as far as it goes
        [v => v._bwModel.zoomBy(1.5), 6],
        [v => v._bwModel.panBy(0, -40), 6],
    ];
    for (const [act, zoom] of acts) {
        await view.evaluate(act);
        await expect(async () => {
            const { top, off } = await places();
            expect(top, 'the photo is pulled down').toBeGreaterThan(0.1);
            expect(off, 'the dark begins where the photo does').toBeLessThan(2);
            const lit = (await darkness(page, holds.changed.filter(id => id !== holds.pocket))).filter(d => d !== null);
            expectBright(lit);
            const others = (await darkness(page, holds.others)).filter(d => d !== null);
            expect(others.filter(d => d === DARK).length / others.length).toBeGreaterThan(0.9);
            expect(await view.evaluate(v => v.firstElementChild.style.getPropertyValue('--mark-zoom'))).toBe(String(zoom));
        }).toPass({ timeout: 5000 });
    }
});

test('the hole follows a hold while it is dragged, before the server knows', async ({ page, world }) => {
    await openEditor(page, world.users.wes, world.walls.large);
    const { pocket, changed, upper, base } = await holdsOf(page);
    // From the middle of the wall: one at its edge would be dragged out of the photo.
    const places = await canvas(page).evaluate(c => Object.fromEntries(
        [...c.closest('.photo-editor').querySelectorAll('svg.hold-overlay [data-hold]')].reverse().map(e => {
            const b = e.getBBox();
            return [e.dataset.hold, [b.x + (b.width / 2), b.y + (b.height / 2)]];
        })));
    // One with room around it: two of the changed holds overlap, and a press on the covered one meets the other.
    const alone = i => Object.entries(places).every(([other, p]) => other === i || Math.hypot(p[0] - places[i][0], p[1] - places[i][1]) > 2);
    const id = changed.find(i => ![pocket, upper, base].includes(i) && alone(i) && places[i].every(p => p > 35 && p < 65));
    await pickWide(page, 'Select / Move');
    await expect(page.locator('.editing .photo-editor[data-hold-drag]')).toBeVisible();
    await highlight(page, 'changed');
    await zoomTo(page, id, 4);
    const shape = page.locator(`.editing svg.hold-overlay [data-hold="${id}"]`).first();
    const box = await shape.boundingBox();
    const from = { x: box.x + (box.width / 2), y: box.y + (box.height / 2) };
    await page.mouse.move(from.x, from.y);
    await page.mouse.down();
    // Short: the press selects the hold, the options row may wrap and the photo shrink, which moves the hold further.
    await page.mouse.move(from.x + (box.width * 0.8), from.y, { steps: 5 });

    await expect(shape).toHaveAttribute('transform', /translate/);
    await expect(async () => expect(await darkness(page, [id])).toEqual([0])).toPass({ timeout: 5000 });
    await page.keyboard.press('Escape');
    await page.mouse.up();
});

test('the old editor has no dark layer', async ({ page, world }) => {
    test.skip(!process.env.BW_OLD_EDITOR, 'only the old editor, BW_OLD_EDITOR=true');
    await openEditor(page, world.users.pam, world.walls.busy);
    await expect(page.locator('.editing svg.hold-overlay')).toBeVisible();
    await expect(page.locator('.wall-dark')).toHaveCount(0);
});
