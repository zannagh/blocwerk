// The new wall editor opened from a page that is not the wall's: for the border in the wall's settings (Noor's wall) and for
// the holds of a training photo (Tess's "Window photo"). It has to fill the window, with nothing of the page over it.
// BW_PICTURES names a folder that gets the pictures.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { switchOnTess } from '../harness/wall-training.mjs';

const SIZES = [{ width: 390, height: 844 }, { width: 768, height: 1024 }, { width: 1280, height: 900 }];
const OPTIONS = 58;       // the options' row (--options-low)
const PANEL = 304;        // beside the photo from 1000 px on, but not for the border, which has no bar of tools either

test.afterEach(({ page }) => leaveEditors(page));

const shell = page => page.locator('.wall-phone');

async function picture(page, host, size) {
    if (!process.env.BW_PICTURES) {
        return;
    }

    const browser = test.info().project.name === 'chromium' ? '' : `-${test.info().project.name}`;
    for (const scheme of ['light', 'dark']) {
        await page.emulateMedia({ colorScheme: scheme });
        await page.waitForTimeout(400);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `window-${host}-${size.width}-${scheme}${browser}.png`) });
    }
}

const acceptCookies = page => page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});

const measure = page => page.evaluate(() => {
    const of = css => {
        const r = document.querySelector(css).getBoundingClientRect();
        return { left: r.left, top: r.top, right: r.right, bottom: r.bottom };
    };
    const editor = document.querySelector('.wall-phone'), w = innerWidth, h = innerHeight;
    return {
        window: { left: 0, top: 0, right: w, bottom: h },
        shell: of('.wall-phone'), top: of('.wall-phone .wall-top'), tools: document.querySelector('.wall-phone .wall-tools') ? of('.wall-phone .wall-tools') : null,
        stage: of('.wall-phone .editor-stage'), view: of('.wall-phone .photo-viewport'),
        tooWide: document.documentElement.scrollWidth > w || editor.scrollWidth > w,
        met: [[3, 3], [w - 3, 3], [3, h - 3], [w - 3, h - 3], [w / 2, h / 2]].map(([x, y]) => editor.contains(document.elementFromPoint(x, y))),
    };
});

const same = (actual, expected, what) => {
    for (const side of ['left', 'top', 'right', 'bottom']) {
        expect(Math.abs(actual[side] - expected[side]), `${what}: ${side} is ${actual[side]}, not ${expected[side]}`).toBeLessThanOrEqual(1);
    }
};

/** The editor is the window, the photo has what the rail and the rows leave, and nothing of the page lies over it. */
async function expectFilled(page, size, oneTask) {
    await expect.poll(() => page.locator('.wall-phone img.wall-photo').evaluate(i => i.complete && i.naturalWidth > 0)).toBe(true);
    const m = await measure(page);
    expect(m.tools === null, 'a bar of tools, but not for the border').toBe(oneTask);
    const stage = size.width <= 720
        ? { left: 0, top: m.top.bottom, right: size.width, bottom: (m.tools?.top ?? size.height) - OPTIONS }
        : { left: m.tools?.right ?? 0, top: m.top.bottom + OPTIONS, right: size.width, bottom: size.height };
    const panel = !oneTask && size.width >= 1000 ? PANEL : 0;
    same(m.shell, m.window, 'the editor');
    same(m.stage, stage, 'the photo\'s space');
    same(m.view, { ...stage, right: stage.right - panel }, 'the photo\'s box');
    expect(m.tooWide, 'something is wider than the window').toBe(false);
    expect(m.met, 'corners and middle belong to the editor').toEqual([true, true, true, true, true]);
}

const leave = (page, size) => page.locator('.wall-top')
    .getByRole('button', { name: size.width <= 720 ? 'Leave the editor' : 'Done', exact: true }).click();

/** The button in the wall's settings that opens the editor on the border. */
async function openBorderSetting(page, world) {
    await signIn(page, world.users.noor, `/walls/${world.walls.compare.id}?view=settings`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeAttached({ timeout: 60000 });
    await acceptCookies(page);
    const card = page.locator('details.settings-card', { has: page.locator('summary h2', { hasText: 'Wall Shape' }) });
    const border = card.locator('details.segment-settings').filter({ has: page.locator('summary', { hasText: 'Wall border & shape' }) });
    await clickUntil(card.locator(':scope > summary'), () => expect(border).toBeAttached({ timeout: 1500 }));
    await card.evaluate(c => { c.open = true; });
    await border.evaluate(b => { b.open = true; });
    const button = border.getByRole('button', { name: /the wall's border$/ });
    await button.scrollIntoViewIfNeeded();
    return button;
}

for (const size of SIZES) {
    test(`the border opens from the settings in the whole window, without a bar of tools (${size.width}x${size.height})`, async ({ page, world }) => {
        test.setTimeout(150000);
        await page.setViewportSize(size);
        const button = await openBorderSetting(page, world);
        await expect(shell(page)).toHaveCount(0);
        await picture(page, 'border-before', size);

        await clickUntil(button, () => expect(shell(page)).toBeVisible({ timeout: 1500 }));
        await expect(page.locator('.wall-phone .wall-top-name')).toHaveText('Wall border');
        await expect(page.locator('.wall-phone .wall-top-name')).toBeVisible();
        await expectFilled(page, size, true);
        await picture(page, 'border', size);

        await leave(page, size);
        await expect(shell(page)).toHaveCount(0);
        await expect(button).toBeVisible();
    });

    test(`a training photo's holds are edited in the whole window (${size.width}x${size.height})`, async ({ page, world }) => {
        test.setTimeout(150000);
        await page.setViewportSize(size);
        await switchOnTess(page, world);
        await signIn(page, world.users.tess, `/wall-training/${world.training}`);
        const button = page.getByRole('button', { name: 'Edit the holds' });
        await expect(button).toBeVisible({ timeout: 60000 });
        await acceptCookies(page);
        await expect(page.locator('.wall-tool')).toHaveCount(0);
        await picture(page, 'training-before', size);

        await clickUntil(button, () => expect(shell(page)).toBeVisible({ timeout: 1500 }));
        const tool = group => page.locator(`.wall-phone .wall-tool[data-group="${group}"]`);
        await expect(tool('Select')).toHaveAttribute('aria-pressed', 'true');
        for (const group of ['Add', 'Shape', 'Colour']) {
            await expect(tool(group)).toBeVisible();
        }

        await expectFilled(page, size, false);
        await picture(page, 'training', size);

        await leave(page, size);
        await expect(shell(page)).toHaveCount(0);
        await expect(button).toBeVisible();
    });
}
