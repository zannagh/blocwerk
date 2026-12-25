// The new wall editor on Wes's Large wall: a zoom sends nothing to the server, and the marks and handles keep their size
// on screen and their place on the hold, because css sizes them once a zoom rests. A dragged hold takes its marks along the
// whole way at any zoom.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { pickWide, railTool } from '../harness/wall-wide.mjs';

test.afterEach(({ page }) => leaveEditors(page));

/** Opens the editor and counts what goes to the server from then on, without the connection's own pings (3 bytes). */
const openEditor = async (page, world) => {
    const sent = [];
    page.on('websocket', ws => ws.on('framesent', f => {
        if (f.payload.length > 3) {
            sent.push(String(f.payload).replace(/[^\x20-\x7e]+/g, ' ').slice(0, 120));
        }
    }));
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
    // The editor picks it itself when it has opened; a press on it at the same moment would put it away.
    await expect(railTool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');
    return sent;
};

/** Zooms onto an element's place, as a pinch does, and waits until it rests. */
const zoomOn = async (page, selector, zoom) => {
    await page.locator('.editing .photo-viewport').evaluate((v, [s, z]) => {
        const b = v.querySelector(s).getBoundingClientRect(), p = v.firstElementChild.getBoundingClientRect();
        v._bwModel.centerOn((b.x + (b.width / 2) - p.x) / p.width, (b.y + (b.height / 2) - p.y) / p.height, z);
    }, [selector, zoom]);
    await page.waitForTimeout(400);
};

/** An element's box on screen, and its stroke in screen pixels where the stroke is not a non-scaling one. */
const look = (page, selector) => page.locator('.editing').first().evaluate((root, s) => {
    const e = root.querySelector(s), b = e.getBoundingClientRect(), css = getComputedStyle(e);
    return {
        w: b.width, h: b.height, x: b.x + (b.width / 2), y: b.y + (b.height / 2),
        stroke: css.vectorEffect === 'none' ? parseFloat(css.strokeWidth) * e.getScreenCTM().a : 0,
    };
}, selector);

const near = (a, b, by) => expect(Math.abs(a - b), `${a} against ${b}`).toBeLessThan(by);

const keepsItsSize = async (page, selector) => {
    await zoomOn(page, selector, 1);
    const fit = await look(page, selector);
    expect(fit.w).toBeGreaterThan(1);
    for (const zoom of [4, 12]) {
        await zoomOn(page, selector, zoom);
        const now = await look(page, selector);
        near(now.w, fit.w, 0.8);
        near(now.h, fit.h, 0.8);
        near(now.stroke, fit.stroke, 0.3);
    }
};

test('a zoom sends nothing, and marks and handles keep their size', async ({ page, world }) => {
    const sent = await openEditor(page, world);
    await expect(page.locator('.editing .hold-missing-mark').first()).toBeAttached();
    await page.waitForTimeout(600);
    sent.length = 0;
    await keepsItsSize(page, '.hold-missing-mark');
    await keepsItsSize(page, '.hold-suggested-color circle');
    expect(sent).toEqual([]);

    // The badge touches its hold's circle at the lower right, whatever the zoom.
    const gap = await page.locator('.editing .hold-suggested-color').first().evaluate(g => {
        const at = getComputedStyle(g.querySelector('circle')).transformOrigin.split(' ').map(parseFloat);
        const m = g.querySelector('circle').getCTM(), c = g.querySelector('circle');
        const cx = c.cx.baseVal.value, cy = c.cy.baseVal.value, p = g.ownerSVGElement.getCTM();
        const x = ((m.a * cx) + m.e - p.e) / p.a, y = ((m.d * cy) + m.f - p.f) / p.d;
        return Math.hypot(x - at[0], y - at[1]) * parseFloat(g.closest('.photo-editor').style.getPropertyValue('--mark-zoom'));
    });
    near(gap, 1, 0.05);     // the badge's radius at zoom 1

    await pickWide(page, 'Pull direction');
    await expect(page.locator('.editing .hold-pull-notch').first()).toBeAttached();
    await page.waitForTimeout(600);
    sent.length = 0;
    await keepsItsSize(page, '.hold-pull-dot');
    await keepsItsSize(page, '.hold-pull-notch');
    expect(sent).toEqual([]);
    // The finger's target around a dot never grows past the hold, and never gets smaller than the dot.
    const target = await look(page, '[data-pull-dot]'), dot = await look(page, '.hold-pull-dot');
    expect(target.w).toBeGreaterThan(dot.w);
});

test('the outline being edited and its handles stay thin', async ({ page, world }) => {
    const sent = await openEditor(page, world);
    await pickWide(page, 'Edit hold shape');
    const id = await page.locator('.editing svg.hold-overlay').evaluate(s => [...s.querySelectorAll('polygon[data-hold]')]
        .find(e => { const b = e.getBBox(); return b.x > 45 && b.x < 60 && b.y > 60 && b.y < 75; }).dataset.hold);
    const outline = `polygon[data-hold="${id}"]`;
    await zoomOn(page, outline, 6);
    await page.locator(`.editing ${outline}`).click({ force: true });
    await expect(page.locator('.editing [data-shape-handle]').first()).toBeAttached();
    await page.waitForTimeout(600);
    sent.length = 0;
    await keepsItsSize(page, '[data-shape-handle="0"]');
    await zoomOn(page, outline, 1);
    const fit = await look(page, outline);
    await zoomOn(page, outline, 8);
    near((await look(page, outline)).stroke, fit.stroke, 0.3);
    expect(sent).toEqual([]);

    // The preview of a drag looks like what it stands for.
    const handle = await look(page, '[data-shape-handle="0"]');
    await page.mouse.move(handle.x, handle.y);
    await page.mouse.down();
    await page.mouse.move(handle.x + 12, handle.y + 6, { steps: 4 });
    await expect(page.locator('.editing .shape-live circle').first()).toBeAttached();
    const preview = await look(page, '.shape-live circle');
    near(preview.w, handle.w, 0.8);
    near(preview.stroke, handle.stroke, 0.3);
    await page.keyboard.press('Escape');
    await page.mouse.up();
});

test('a dragged hold takes its marks along the whole way when zoomed in', async ({ page, world }) => {
    await openEditor(page, world);
    await pickWide(page, 'Select / Move');
    const id = await page.locator('.editing svg.hold-overlay').evaluate(s => [...s.querySelectorAll('.hold-missing-mark')].find(e => {
        const b = e.getBBox();
        if (b.x < 35 || b.x > 65 || b.y < 35 || b.y > 65) {
            return false;
        }

        // Its middle is free: a press there meets this hold and not a neighbour lying over it.
        const r = s.querySelector(`[data-hold="${e.dataset.hold}"]`).getBoundingClientRect();
        return document.elementFromPoint(r.x + (r.width / 2), r.y + (r.height / 2))?.dataset.hold === e.dataset.hold;
    }).dataset.hold);
    const shape = `[data-hold="${id}"]`, mark = `.hold-missing-mark${shape}`;
    await zoomOn(page, shape, 6);
    await page.locator(`.editing ${shape}`).first().click({ force: true });     // selected first, so the press moves nothing else
    await page.waitForTimeout(600);
    const from = await look(page, shape), at = await look(page, mark);
    await page.mouse.move(from.x, from.y);
    await page.mouse.down();
    await page.mouse.move(from.x + 30, from.y, { steps: 5 });
    await expect(page.locator(`.editing ${mark}`)).toHaveAttribute('transform', /translate/);
    near((await look(page, mark)).x - at.x, 30, 6);
    near((await look(page, mark)).x - at.x, (await look(page, shape)).x - from.x, 1);
    await page.keyboard.press('Escape');
    await page.mouse.up();

    // The suggested mark goes when its hold is selected, but until the server says so it moves too: the drag's own
    // attribute, set by hand, carries it the whole way although it is scaled.
    const badge = '.hold-suggested-color circle';
    await zoomOn(page, badge, 6);
    const before = await look(page, badge);
    const way = await page.locator('.editing .hold-suggested-color').first().evaluate(g => {
        g.setAttribute('transform', 'translate(1 0)');
        return g.ownerSVGElement.getScreenCTM().a;
    });
    near((await look(page, badge)).x - before.x, way, 1);
});

test('a zoom made while viewing is known when the same photo is opened for editing, and back', async ({ page, world }) => {
    // Without panels the wall page shows one element for both and only turns the editing on. That is done by hand here:
    // the attribute goes and comes back, and setupScroll runs as after every render.
    const sent = await openEditor(page, world);
    await zoomOn(page, '.hold-missing-mark', 1);
    const fit = await look(page, '.hold-missing-mark');
    const viewport = page.locator('.editing .photo-viewport');
    const flip = editing => viewport.evaluate((v, on) => {
        v.toggleAttribute('data-zoom-in-browser', on);
        window.bwViewport.setupScroll(v, null);
    }, editing);
    sent.length = 0;

    await flip(false);
    await zoomOn(page, '.hold-missing-mark', 6);
    expect(sent.join()).toContain('SetZoomFromJs');
    near((await look(page, '.hold-missing-mark')).w, fit.w * 6, 3);       // nobody has told the css yet
    await flip(true);
    await expect(async () => near((await look(page, '.hold-missing-mark')).w, fit.w, 0.8)).toPass({ timeout: 3000 });

    await zoomOn(page, '.hold-missing-mark', 3);
    sent.length = 0;
    await flip(false);
    await expect.poll(() => sent.join()).toContain('SetZoomFromJs');
    await flip(true);
});
