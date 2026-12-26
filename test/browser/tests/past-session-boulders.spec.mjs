// A past session with its boulders: ticked by a dot on the section's map and by the list. BW_PICTURES names a folder that
// gets pictures of the picker, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

/** The middle of the salmon dot, the one boulder of that colour in the Mushroom, in the canvas's CSS pixels; null without one. */
const salmonAt = canvas => canvas.evaluate(c => {
    const { data, width } = c.getContext('2d').getImageData(0, 0, c.width, c.height);
    const found = [];
    for (let i = 0; i < data.length; i += 4) {
        if (Math.abs(data[i] - 240) < 6 && Math.abs(data[i + 1] - 138) < 6 && Math.abs(data[i + 2] - 112) < 6) {
            found.push([(i / 4) % width, Math.floor(i / 4 / width)]);
        }
    }
    const middle = n => (Math.min(...found.map(p => p[n])) + Math.max(...found.map(p => p[n]))) / 2;
    const k = c.width / c.clientWidth;
    return found.length ? { x: middle(0) / k, y: middle(1) / k } : null;
});

test('boulders ticked by the map and the list are saved with the past session', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.emulateMedia({ colorScheme: 'light' });
    await signIn(page, world.users.paula, `/session/past?gym=${gym.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));

    // Three days back: the Mushroom was set five days ago.
    const start = page.locator('#bw-past-start');
    await expect(start).not.toHaveValue('');
    const day = await page.evaluate(() => window.bwTime.localInput(3 * 24 * 60));
    await start.fill(day);
    await start.press('Tab');

    const section = page.getByRole('button', { name: /^Mushroom/ });
    await clickUntil(section, () => expect(section).toHaveAttribute('aria-expanded', 'true', { timeout: 1000 }));
    const canvas = page.locator('.section-canvas canvas');
    await expect.poll(() => salmonAt(canvas)).not.toBeNull();
    const sheet = page.getByRole('dialog');
    const rows = page.locator('.past-row');
    const salmon = rows.filter({ hasText: 'Salmon' });
    const other = rows.filter({ hasNotText: 'Salmon' }).first();
    const otherName = await other.locator('.past-row-name').innerText();

    await canvas.click({ position: await salmonAt(canvas) });
    await sheet.getByRole('button', { name: 'Flash', exact: true }).click();
    await expect(salmon).toContainText('Picked: Flash');

    await other.click();
    await sheet.getByRole('button', { name: 'Send', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Save with 2 boulders' })).toBeVisible();

    await other.click();
    await sheet.getByRole('button', { name: 'Attempt', exact: true }).click();
    await expect(other).toContainText('Picked: Attempt');
    await salmon.click();
    await sheet.getByRole('button', { name: 'Remove' }).click();
    await expect(page.getByText('1 boulder picked')).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);

    if (process.env.BW_PICTURES) {
        for (const colorScheme of ['light', 'dark']) {
            await page.emulateMedia({ colorScheme });
            await page.waitForTimeout(700);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-past-boulders-${colorScheme}.png`), fullPage: true });
        }
    }

    await page.getByRole('button', { name: 'Save with 1 boulder' }).click();
    const logged = page.getByRole('region', { name: 'Logged so far' });
    await expect(logged.locator('.summary-row', { hasText: otherName })).toContainText('Attempt');
    await expect(logged.locator('.summary-row', { hasText: 'Salmon' })).toHaveCount(0);
});
