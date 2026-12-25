// Adjusting one recognised outline during a wall update, in the new wall editor: Ivo's update waits at the review of the
// outlines (seed/SeedOutlineReview.cs). It is a whole window with Cancel and Save shape; only Save shape writes a verdict.
// BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

// As seed/SeedOutlineReview.cs has it.
const SESSION = '5e2d9b61-3c47-4f0a-8b1e-6a90c4d7f215';

test.afterEach(({ page }) => leaveEditors(page));

/** The wizard at the outlines, by the address "Open full review" leads to. */
async function openReview(page, world) {
    await signIn(page, world.users.ivo, `/walls/${world.walls.outlines.id}?update=review&session=${SESSION}`);
    await page.locator('.bw-consent-accept').click({ timeout: 5000 }).catch(() => {});
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    const settings = page.locator('details:has(> summary h2:text-is("Wall Settings"))');
    const resume = page.getByRole('button', { name: 'Resume at the shape review' });
    const cards = page.locator('.shape-card');
    await expect(async () => {
        if (!await cards.first().isVisible()) {
            const dot = page.getByRole('button', { name: 'Page 1', exact: true });
            if (await dot.isVisible()) {
                await dot.click({ timeout: 2000 });
            }

            if (await settings.getAttribute('open') === null) {
                await settings.locator(':scope > summary').click({ timeout: 2000 });
            }

            if (await resume.isVisible()) {
                await resume.click({ timeout: 2000 });
            }
        }

        await expect(cards).toHaveCount(3, { timeout: 3000 });
    }).toPass({ timeout: 45000 });
    return cards;
}

/** Nothing of the page lies over the editor, and nothing in it is wider than the window. */
const covered = page => page.evaluate(() => {
    const editor = document.querySelector('.shape-adjust-overlay .wall-phone'), w = innerWidth, h = innerHeight;
    const r = editor.getBoundingClientRect();
    const met = [[3, 3], [w - 3, 3], [3, h - 3], [w - 3, h - 3], [w / 2, h / 2]].every(([x, y]) => editor.contains(document.elementFromPoint(x, y)));
    return { box: [r.left, r.top, r.right, r.bottom].map(Math.round).join(), met, wide: editor.scrollWidth > w };
});

/** A handle is as wide as high, though the photo is twice as wide. */
async function expectRound(handle) {
    const box = await handle.boundingBox();
    expect(Math.abs(box.width - box.height), `${box.width} x ${box.height}`).toBeLessThan(1);
    return box;
}

async function pictures(page, width) {
    if (!process.env.BW_PICTURES) {
        return;
    }

    for (const colorScheme of ['light']) {
        await page.emulateMedia({ colorScheme });
        await page.waitForTimeout(400);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `outline-${width}-${colorScheme}.png`) });
    }
}

// A hold of its own per size: a verdict stays in the world both browsers share.
for (const [index, size] of [{ width: 390, height: 844 }, { width: 1280, height: 900 }].entries()) {
    test(`one outline is adjusted in the whole window, and only Save shape keeps it (${size.width}x${size.height})`, async ({ page, world }) => {
        test.setTimeout(150000);
        await page.setViewportSize(size);
        const card = (await openReview(page, world)).nth(index);
        const verdict = card.locator('.shape-decision');
        const before = await verdict.textContent();
        const adjust = card.getByRole('button', { name: 'Adjust', exact: true });
        const editor = page.locator('.shape-adjust-overlay .wall-phone');

        await clickUntil(adjust, () => expect(editor).toBeVisible({ timeout: 1500 }));
        await expect.poll(() => editor.locator('img.wall-photo').evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
        await expect(editor.locator('.wall-tool')).toHaveText(['Edit shape', 'Tilt']);
        await expect(editor.locator('.wall-tool').first()).toHaveAttribute('aria-pressed', 'true');
        for (const name of await editor.locator('.wall-tool > span:last-child').all()) {
            expect(await name.evaluate(e => e.scrollWidth <= e.clientWidth), 'the name is not cut off').toBe(true);
        }

        await expect(editor.getByText('Drag the points, or draw with Brush and Eraser.')).toBeVisible();
        await expect.poll(() => covered(page)).toEqual({ box: `0,0,${size.width},${size.height}`, met: true, wide: false });
        await pictures(page, size.width);
        await editor.locator('.wall-tool').nth(1).click();
        await expect(editor.getByText('Drag the violet handle to tilt the outline.')).toBeVisible();
        await expect(editor.getByRole('button', { name: 'Reset shape' })).toBeVisible();
        await editor.locator('.wall-tool').first().click();
        await expect(editor.locator('[data-shape-hold]')).toHaveCount(1);
        await editor.getByRole('button', { name: 'Cancel', exact: true }).click();
        await expect(editor).toHaveCount(0);
        await expect(verdict).toHaveText(before);

        await clickUntil(adjust, () => expect(editor).toBeVisible({ timeout: 1500 }));
        const corner = editor.locator('[data-shape-handle="0"]');
        await expect.poll(async () => (await corner.boundingBox())?.width ?? 0).toBeGreaterThan(4);
        const box = await expectRound(corner);
        await page.mouse.move(box.x + (box.width / 2), box.y + (box.height / 2));
        await page.mouse.down();
        await page.mouse.move(box.x + 25, box.y + 25, { steps: 5 });
        await expectRound(editor.locator('.shape-live circle').first());
        await page.mouse.up();
        await expect.poll(async () => Math.abs((await corner.boundingBox()).x - box.x)).toBeGreaterThan(10);
        await expectRound(corner);
        await editor.getByRole('button', { name: 'Save shape', exact: true }).click();
        await expect(editor).toHaveCount(0);
        await expect(verdict).toHaveText('adjusted');
        await expect(page.locator('.shape-review .danger')).toHaveCount(0);
    });
}
