// Moving one of your logs of a gym boulder to another day: "Change", the day-and-time picker, the answer with Undo.
// BW_PICTURES names a folder that gets pictures of the picker and the answer, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });

/** Yesterday at 18:00, as the picker writes it. */
function yesterday() {
    const day = new Date(Date.now() - 24 * 3600 * 1000);
    const pad = n => String(n).padStart(2, '0');
    return `${day.getUTCFullYear()}-${pad(day.getUTCMonth() + 1)}-${pad(day.getUTCDate())}T18:00`;
}

/** Finn's logs of a boulder he climbed in the gym, past the cookie bar. */
async function openLogs(page, world) {
    const { gym } = world;
    await signIn(page, world.users.finn, `/gyms/${gym.id}/boulders/${gym.boulders.climbed}`);
    const cookies = button(page, 'OK');
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await expect(page.getByRole('heading', { name: 'Your logs' })).toBeVisible();
}

/** Nothing of the logs, the sheet or the answer reaches past the screen's edge. */
async function staysInside(page, name) {
    const past = await page.evaluate(() => [...document.querySelectorAll('.summary-row *, .log-move-sheet *, .log-move-toast *')]
        .filter(e => e.getBoundingClientRect().right > document.documentElement.clientWidth + 1)
        .map(e => e.className));
    expect(past, `${name}: nothing new is wider than the screen`).toEqual([]);
}

/**
 * With the largest text the page around the logs is wider than a small phone already (its header, the ascent buttons, the
 * stars): what is new is checked alone, and pictured as the screen shows it.
 */
function bigTextPictures(page, width) {
    return async name => {
        await staysInside(page, name);
        if (!process.env.BW_PICTURES) {
            return;
        }

        for (const colorScheme of ['dark', 'light']) {
            await page.emulateMedia({ colorScheme });
            await page.waitForTimeout(400);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-screen-${width}-${colorScheme}.png`) });
        }
    };
}

for (const [width, bigText] of [[375, false], [1280, false], [320, true]]) {
    test(`a log moved to another day and back at ${width}${bigText ? ', largest text' : ''}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        await openLogs(page, world);
        if (bigText) {
            await page.addStyleTag({ content: 'html { font-size: 200% !important; }' });
        }

        const picture = bigText ? bigTextPictures(page, width) : pictures(page, width);
        const suffix = bigText ? '-big-text' : '';
        const change = page.getByRole('button', { name: /^Change the day of this / }).first();
        await change.scrollIntoViewIfNeeded();
        await clickUntil(change, () => expect(page.locator('.log-move-sheet')).toBeVisible({ timeout: 1000 }));
        await expect(page.locator('.log-move-title')).toHaveText(/^When was this \w+\?$/);
        const at = page.getByLabel('Day and time');
        await expect(at).toBeFocused();
        await at.fill(yesterday());
        await at.blur();
        await page.locator('.log-move-sheet').scrollIntoViewIfNeeded();
        const [move, cancel] = [await button(page, 'Move').boundingBox(), await button(page, 'Cancel').boundingBox()];
        expect(Math.abs(move.height - cancel.height), 'Move and Cancel are as high').toBeLessThanOrEqual(1);
        expect(move.width, 'Move is at least as wide as Cancel').toBeGreaterThanOrEqual(cancel.width - 1);
        if (bigText) {
            expect(move.y + move.height, 'with large text Move stands above Cancel').toBeLessThanOrEqual(cancel.y);
        } else {
            expect([move.y, move.x + move.width], 'Move comes first, in one row with Cancel').toEqual([cancel.y, expect.any(Number)]);
            expect(move.x + move.width).toBeLessThanOrEqual(cancel.x);
        }
        await picture(`${test.info().project.name}-1-move-sheet${suffix}`, { screen: true });

        await button(page, 'Move').click();
        const answer = page.locator('.log-move-toast');
        await expect(answer).toContainText('Moved to');
        await expect(page.locator('.log-move-sheet')).toHaveCount(0);
        await picture(`${test.info().project.name}-2-moved${suffix}`, { screen: true });

        await button(page, 'Undo').click();
        await expect(answer).toContainText('Moved back.');
        await button(page, 'Dismiss').click();
        await expect(answer).toHaveCount(0);
    });
}
