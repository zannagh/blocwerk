// The small touch-up bar of a wall update's steps in its new face, in the update Sina's wall in review has open: resumed in the
// step-by-step wizard, where nothing is applied, placed or deleted. BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const HINTS = {
    none: 'Tap a hold to pick it. Choose a tool to change something.',
    Select: 'Tap a hold to pick it, or drag it into place.',
    Add: 'Tap the photo where a hold is missing.',
    'Copy size': 'Tap a hold: the ones you add next get its size.',
    Delete: 'Tap a hold to delete it.',
};

const bar = page => page.locator('.touchup-bar');
const tool = (page, name) => bar(page).locator('.wall-tool').filter({ hasText: name });

// As seed/SeedUpdateReview.cs has it.
const SESSION = '7b0c4f2a-5d0e-4a39-9c1b-2f6a8d3e1c40';

/**
 * By the address "Open full review" leads to (this update's own pages do not link there), to the wall's settings, where the
 * open update is resumed at its first step.
 */
async function openStep(page, world, size) {
    await page.setViewportSize(size);
    await signIn(page, world.users.sina, `/walls/${world.walls.updateReview.id}?update=review&session=${SESSION}`);
    await page.locator('.bw-consent-accept').click({ timeout: 5000 }).catch(() => {});
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();
    const card = page.locator('details:has(> summary h2:text-is("Wall Settings"))');
    const resume = page.getByRole('button', { name: 'Resume at the detected holds' });
    await expect(async () => {
        if (!await bar(page).isVisible()) {
            const dot = page.getByRole('button', { name: 'Page 1', exact: true });
            if (await dot.isVisible()) {
                await dot.click({ timeout: 2000 });
            }

            if (await card.getAttribute('open') === null) {
                await card.locator(':scope > summary').click({ timeout: 2000 });
            }

            if (await resume.isVisible()) {
                await resume.click({ timeout: 2000 });
            }
        }

        await expect(bar(page)).toBeVisible({ timeout: 3000 });
    }).toPass({ timeout: 45000 });
    await expect.poll(() => page.locator('.bigupdate img.wall-photo').evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
}

/** What is wrong with the places of the bar's controls, one line each. */
const wrongPlaces = page => page.evaluate(() => {
    const found = [], whole = document.querySelector('.bigupdate').getBoundingClientRect();
    if (document.documentElement.scrollWidth > innerWidth || whole.width > innerWidth) {
        found.push('something makes the page wider than the window');
    }

    for (const e of document.querySelectorAll('.touchup-bar, .touchup-bar *')) {
        const r = e.getBoundingClientRect();
        if (r.width > 0 && (r.left < whole.left - 0.5 || r.right > whole.right + 0.5)) {
            found.push(`${e.className?.baseVal ?? e.className} sticks out of the step`);
        }
    }

    const tools = [...document.querySelectorAll('.touchup-tools .wall-tool')].map(e => [e.textContent.trim(), e.getBoundingClientRect()]);
    if (tools.map(([name]) => name).join() !== 'Select,Add,Copy size,Delete') {
        found.push(`the tools are ${tools.map(([name]) => name)}`);
    }

    for (const [i, [name, r]] of tools.entries()) {
        if (r.height < 43.5) {
            found.push(`${name} is ${r.height} high`);
        }

        for (const [other, o] of tools.slice(i + 1)) {
            if (r.left < o.right - 0.5 && o.left < r.right - 0.5 && r.top < o.bottom - 0.5 && o.top < r.bottom - 0.5) {
                found.push(`${name} lies over ${other}`);
            }
        }
    }

    const steps = [...document.querySelectorAll('.touchup-step')].map(e => e.getBoundingClientRect());
    if (steps.length !== 2 || steps.some(r => r.width < 43.5 || r.height < 43.5)) {
        found.push(`the steppers are ${steps.map(r => `${r.width} x ${r.height}`)}`);
    }

    return found;
});

/** The photo and the bar, light and dark. */
async function pictures(page, width) {
    if (!process.env.BW_PICTURES) {
        return;
    }

    for (const colorScheme of ['light', 'dark']) {
        await page.emulateMedia({ colorScheme });
        await page.locator('.bigupdate .panel-step-view').evaluate(e => e.scrollIntoView({ block: 'start', inline: 'nearest' }));
        await page.waitForTimeout(400);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `touchup-${width}-${colorScheme}.png`) });
    }
}

for (const size of [{ width: 390, height: 844 }, { width: 768, height: 1024 }, { width: 1280, height: 900 }]) {
    test(`the bar fits, says what the tool does, and a held stepper repeats (${size.width}x${size.height})`, async ({ page, world }) => {
        test.setTimeout(120000);
        await openStep(page, world, size);
        await expect(page.locator('.hold-touchup-toolbar')).toHaveCount(0);
        expect(await wrongPlaces(page)).toEqual([]);

        // The photo, the bar and the way on are on the screen together, above the page's tab bar.
        await page.locator('.bigupdate .panel-step-view').evaluate(e => e.scrollIntoView({ block: 'start', inline: 'nearest' }));
        if (size.width > 720) {
            await expect(page.locator('.bigupdate').getByRole('button', { name: 'Continue' })).toBeInViewport({ ratio: 1 });
            const [photo, tabs, on] = await page.evaluate(() => ['.bigupdate .panel-step-viewport', '.bw-tabbar', '.touchup-bar']
                .map(css => { const r = document.querySelector(css).getBoundingClientRect(); return { top: r.top, bottom: r.bottom }; }));
            expect(photo.top).toBeGreaterThanOrEqual(0);
            expect(on.bottom).toBeLessThanOrEqual(tabs.top);
        }

        const hint = bar(page).locator('.touchup-hint');
        await expect(hint).toHaveText(HINTS.none);
        for (const name of ['Select', 'Add', 'Copy size', 'Delete']) {
            await tool(page, name).click();
            await expect(tool(page, name)).toHaveAttribute('aria-pressed', 'true');
            await expect(bar(page).locator('.wall-tool[aria-pressed="true"]')).toHaveCount(1);
            await expect(hint).toHaveText(HINTS[name]);
        }

        await tool(page, 'Delete').click();
        await expect(hint).toHaveText(HINTS.none);
        await tool(page, 'Add').click();
        await pictures(page, size.width);

        // No hold is picked, so this changes only the size of holds that are not added here.
        const number = async () => Number(await bar(page).locator('output').textContent());
        const before = await number();
        await bar(page).getByRole('button', { name: 'Bigger' }).hover();
        await page.mouse.down();
        await expect.poll(number).toBeGreaterThan(before + 1);
        await page.mouse.up();
        await page.waitForTimeout(500);
        const stopped = await number();
        await page.waitForTimeout(700);
        expect(await number(), 'it stops at the release').toBe(stopped);
    });
}
