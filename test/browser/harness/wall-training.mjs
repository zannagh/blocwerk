// Helpers of wall-training.spec: drawn stand-ins for photos (never a real one), and the layout checks every page gets.
import { clickUntil, expect, signIn } from './fixtures.mjs';

/** A JPEG drawn in the page: a grey wall with coloured round holds. `seed` makes pictures differ. */
export async function drawnPhoto(page, seed, width = 1600, height = 1200) {
    const url = await page.evaluate(([n, w, h]) => {
        const canvas = document.createElement('canvas');
        canvas.width = w;
        canvas.height = h;
        const c = canvas.getContext('2d');
        c.fillStyle = '#8a8178';
        c.fillRect(0, 0, w, h);
        let s = n * 9301 + 49297;
        const next = max => { s = (s * 9301 + 49297) % 233280; return Math.floor(s / 233280 * max); };
        for (let i = 0; i < 14; i++) {
            c.fillStyle = `hsl(${next(360)}, 80%, 50%)`;
            c.beginPath();
            c.ellipse(150 + next(w - 300), 150 + next(h - 300), 40 + next(50), 30 + next(40), 0, 0, Math.PI * 2);
            c.fill();
        }
        return canvas.toDataURL('image/jpeg', 0.9);
    }, [seed, width, height]);
    return { name: `drawn-${seed}.jpg`, mimeType: 'image/jpeg', buffer: Buffer.from(url.split(',')[1], 'base64') };
}

/** Signs in as the administrator and switches Wall Training on for Tess, if it is off. */
export async function switchOnTess(page, world) {
    await signIn(page, world.users.tara, '/administration/wall-training');
    const search = page.getByRole('textbox', { name: 'Search users by name' });
    const row = page.locator('tr', { hasText: 'Tess' });
    await expect(async () => {
        await search.fill('Tess');
        await search.press('Tab');
        await page.getByRole('button', { name: 'Search' }).click();
        await expect(row).toBeVisible({ timeout: 1000 });
    }).toPass();
    if (await row.getByRole('button', { name: 'Switch on' }).count()) {
        await row.getByRole('button', { name: 'Switch on' }).click();
    }
    await expect(row.getByRole('button', { name: 'Switch off' })).toBeVisible();
}

/** Uploads a drawn photo from the list page, waits for its project page and returns that page's path. */
export async function uploadPhoto(page, seed) {
    await page.goto('/wall-training');
    const form = page.locator('form[data-training-upload]');
    await form.locator('input[type="file"]').setInputFiles(await drawnPhoto(page, seed));
    await form.getByRole('button', { name: 'Upload' }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);
    return new URL(page.url()).pathname;
}

/** No sideways scrolling, in light and in dark; a picture of each goes to the test's output for looking at. */
export async function checkLayout(page, testInfo, name) {
    for (const colorScheme of ['light', 'dark']) {
        await page.emulateMedia({ colorScheme });
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
        expect(overflow, `${name} (${colorScheme}) scrolls sideways`).toBeLessThanOrEqual(0);
        await page.screenshot({ path: testInfo.outputPath(`${name}-${colorScheme}.png`), fullPage: true });
    }
}

/**
 * Adds a hold with the editor's Add tool at (`x`, `y`), fractions of the photo, and presses Save. The spot must be free:
 * a tap on a hold selects it instead.
 */
export async function addHoldAndSave(page, x, y) {
    await clickUntil(page.getByRole('button', { name: 'Add hold' }), async () => {
        await expect(page.getByRole('button', { name: 'Add hold' })).toHaveClass(/is-active/, { timeout: 1000 });
    });
    // A tap right after the tool switch can land while the editor re-renders (WebKit): tap again only while no change
    // is pending, so one hold is added, never two.
    // The cookie notice and the bottom bar lie over the lower part of the window: out of the way, photo in view, tap high.
    const notice = page.getByRole('button', { name: 'OK', exact: true });
    if (await notice.isVisible()) {
        await notice.click();
    }

    const photo = page.locator('.training-editor img.wall-photo');
    const save = page.getByRole('button', { name: /Save Changes/ });
    await expect(async () => {
        if (!(await save.isVisible())) {
            await photo.scrollIntoViewIfNeeded();
            const box = await photo.boundingBox();
            await page.mouse.click(box.x + box.width * x, box.y + box.height * y);
        }
        await expect(save).toBeVisible({ timeout: 2000 });
    }).toPass({ timeout: 20000 });
    await expect(page.getByRole('button', { name: /Save Changes \(1\)/ })).toBeVisible();
    await page.getByRole('button', { name: /Save Changes \(1\)/ }).click();
}
