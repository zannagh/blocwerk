// The Shape tool's brush at the photo's edge, in today's editor (Alice's wall) and in the new one (Wes's Large wall): a
// stroke may run out over the edge and back. What is beyond the photo does not count, and the outline that is left is
// taken, where it was refused with "The outline would cross itself." Nothing here is saved.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { pickTool, discardChanges } from '../harness/wall-wide.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const holdIds = page => page.locator('.editing svg.hold-overlay')
    .evaluate(svg => [...new Set([...svg.querySelectorAll('[data-hold]')].map(e => e.dataset.hold))]);

const pick = async (page, label) => {
    await expect(page.locator(`.bw-toolbar button[title^="${label}"]`)).not.toHaveClass(/is-active/);
    await pickTool(page, label);
};

/** A new hold at a place of the photo (shares of it), picked in the Shape tool with the brush. */
const brushNewHold = async (page, x, y) => {
    const before = await holdIds(page);
    await pick(page, 'Add hold');
    await page.locator('.editing svg.hold-overlay').evaluate((svg, [sx, sy]) => {
        const b = svg.getBoundingClientRect();
        svg.dispatchEvent(new MouseEvent('click', { bubbles: true, clientX: b.x + (b.width * sx), clientY: b.y + (b.height * sy) }));
    }, [x, y]);
    await expect(page.locator('.batch-save')).toContainText('(1)');
    const added = (await holdIds(page)).filter(id => !before.includes(id));
    expect(added, 'one new hold').toHaveLength(1);
    await pick(page, 'Edit hold shape');
    await page.locator(`.editing svg.hold-overlay [data-hold="${added[0]}"]`).first().dispatchEvent('click');
    await expect(page.locator(`.editing g.shape-edit[data-shape-hold="${added[0]}"]`)).toBeAttached();
    await page.getByRole('button', { name: 'Brush', exact: true }).click();
    await expect(page.locator('.editing .photo-editor[data-shape-tool="brush"]')).toBeAttached();
};

/** The picked hold's outline as shares of the photo. */
const outline = page => page.locator('.editing g.shape-edit').evaluate(g => g.dataset.shapePoints.split(' ').map(s => {
    const [dx, dy] = s.split(',').map(Number);
    return { x: Number(g.dataset.shapeCx) + dx, y: Number(g.dataset.shapeCy) + dy };
}));

/** Paints with the mouse through points given in pixels from the hold's centre; `edge(x)` is a point beside the left edge. */
const paint = async (page, steps) => {
    const at = await page.locator('.editing g.shape-edit').evaluate(g => {
        const b = g.closest('.photo-editor').getBoundingClientRect();
        return { left: b.x, x: b.x + (b.width * g.dataset.shapeCx), y: b.y + (b.height * g.dataset.shapeCy) };
    });
    const place = ({ x, edge, y }) => [edge === undefined ? at.x + x : at.left + edge, at.y + y];
    await page.mouse.move(...place(steps[0]));
    await page.mouse.down();
    for (const step of steps.slice(1)) {
        await page.mouse.move(...place(step), { steps: 8 });
    }

    await page.mouse.up();
};

for (const [face, user, wall] of [['today\'s editor', 'alice', 'alpha'], ['the new editor', 'wes', 'large']]) {
    test(`${face}: the brush paints out over the photo's edge and back`, async ({ page, world }) => {
        await page.setViewportSize({ width: 1280, height: 900 });
        await signIn(page, world.users[user], `/walls/${world.walls[wall].id}`);
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
        await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
        if (wall === 'large') {
            // The holds come after the tools (Alice's panel has none to wait for).
            await expect(page.locator('.editing svg.hold-overlay [data-hold]').first()).toBeAttached();
        }

        await brushNewHold(page, 0.03, 0.5);
        const refusal = page.locator('.shape-stroke-refusal');

        // Out over the edge, along it outside the photo, and out once more at a slant.
        const strokes = [
            [{ x: 0, y: 0 }, { edge: 4, y: 0 }, { edge: -5, y: 20 }, { edge: -5, y: 60 }],
            [{ x: 0, y: 0 }, { edge: 2, y: -20 }, { edge: -9, y: -60 }],
        ];
        for (const stroke of strokes) {
            const before = await outline(page);
            await paint(page, stroke);
            await expect.poll(async () => await refusal.count() ? refusal.textContent() : outline(page)).not.toEqual(before);
            await expect(refusal).toHaveCount(0);
            const after = await outline(page);
            expect(Math.min(...after.map(p => p.x))).toBeGreaterThanOrEqual(-1e-6);
            expect(Math.min(...after.map(p => p.x))).toBeLessThan(0.002);
            const height = points => Math.max(...points.map(p => p.y)) - Math.min(...points.map(p => p.y));
            expect(height(after)).toBeGreaterThan(height(before) + 0.02);
        }

        await discardChanges(page);
        await expect(page.locator('.batch-save')).toHaveCount(0);
    });
}
