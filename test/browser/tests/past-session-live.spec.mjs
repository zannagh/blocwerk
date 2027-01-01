// A past session in a gym, the whole way: Activity, "+", the day and length, Gym, the gym as it was on that day, two
// boulders ticked from the list and one on the map, a boulder set later that counts for today, the red dot, "Finish
// logging", then its entry. BW_PICTURES names a folder that gets a
// picture of every step at 390 and 1280 wide, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const item = (page, text) => page.locator('.training-dropdown .dropdown-item', { hasText: text });
const sectionUrl = (gym, name) => `/gyms/${gym.id}/sections/${gym.sections[name]}`;

/** The middle of the salmon dot, the one boulder of that colour (Mushroom), in the canvas's CSS pixels; null without one. */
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

/** Pictures of the page as it is, at both widths and in both themes; back to 390 light afterwards. */
async function shoot(page, step) {
    if (!process.env.BW_PICTURES) {
        return;
    }
    for (const width of [390, 1280]) {
        for (const colorScheme of ['light', 'dark']) {
            await page.setViewportSize({ width, height: 844 });
            await page.emulateMedia({ colorScheme });
            // From the top: a full-page picture of a scrolled page shows the sticky bar in its middle.
            await page.evaluate(() => window.scrollTo(0, 0));
            await page.waitForTimeout(500);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${step}-${width}-${colorScheme}.png`), fullPage: true });
        }
    }
    await page.setViewportSize({ width: 390, height: 844 });
    await page.emulateMedia({ colorScheme: 'light' });
}

/** Ticks the boulder whose page is open, and waits until the server has it. */
async function tick(page, result) {
    await expect(page.getByText('Ticks go to')).toBeVisible();
    const saved = page.waitForResponse(r => r.url().includes('/api/offline/attempts') && r.request().method() === 'POST');
    await page.getByRole('button', { name: result, exact: true }).click();
    expect((await saved).status()).toBe(200);
}

// One climber per engine: what one ticks (the salmon dot dims) is not there for the other.
test('a past session in a gym: from Activity to its entry, with the red dot on the way', async ({ page, world, browserName }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 844 });
    await page.emulateMedia({ colorScheme: 'light' });
    await signIn(page, world.users[`past-${browserName}`], '/activity');
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));

    // A boulder of the Sawtooth, set two days ago: after the past session's day.
    await page.goto(sectionUrl(gym, 'Sawtooth'));
    const setLater = await page.locator('a.section-boulder').first().getAttribute('href');
    expect(setLater).toMatch(/\/boulders\//);
    await page.goto('/activity');

    await clickUntil(page.getByRole('button', { name: 'Add', exact: true }), () => expect(item(page, 'Log a past session')).toBeVisible({ timeout: 1000 }));
    await item(page, 'Log a past session').click();
    await expect(page).toHaveURL(/\/session\/past$/);

    // Four days back: the Mushroom was set five days ago, the Sawtooth two. Midnight may pass between the seed and this.
    const start = page.locator('#bw-past-start');
    await expect(start).not.toHaveValue('');
    await start.fill(await page.evaluate(() => window.bwTime.localInput(4 * 24 * 60)));
    await start.press('Tab');
    await shoot(page, '1-when');
    await page.getByRole('button', { name: 'Next', exact: true }).click();

    const inGym = page.getByRole('button', { name: /^Gym/ });
    await expect(inGym).toBeVisible();
    await shoot(page, '2-where');
    await inGym.click();
    await page.locator('#bw-past-gym-search').fill('Sawmill');
    // The list of all gyms has the same button until the search's answer takes its place: a tap on that one is lost.
    await expect(page.locator('.past-section-title')).toHaveText(['Found']);
    const sawmill = page.getByRole('button', { name: /^Old Sawmill/ });
    await expect(sawmill).toBeVisible();
    await shoot(page, '3-gym');
    await sawmill.click();

    await expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}$`));
    const dot = page.getByRole('link', { name: 'Logging a past session' });
    await expect(dot).toBeVisible();
    // The gym as it was then: the red line on top, and the Sawtooth, set after that day, greyed with its reason.
    await expect(page.locator('.past-banner')).toContainText('Ticks go to that day.');
    await expect(page.getByText('after your day: not shown').first()).toBeAttached();
    // The red line stands above the map, on the phone and wide.
    for (const width of [390, 1280]) {
        await page.setViewportSize({ width, height: 844 });
        const line = await page.locator('.past-banner').boundingBox();
        const map = await page.locator('.gym-map-box canvas').boundingBox();
        expect(line.y + line.height).toBeLessThanOrEqual(map.y);
    }
    await page.setViewportSize({ width: 390, height: 844 });
    await shoot(page, '4-red-dot');

    // Two from the section's list.
    await page.goto(sectionUrl(gym, 'Mushroom'));
    await expect(page.locator('.past-banner')).toContainText('what hung here then');
    await shoot(page, '4b-section');
    const others = page.locator('a.section-boulder').filter({ hasNotText: 'Salmon' });
    const names = [];
    for (const n of [0, 1]) {
        const link = others.nth(n);
        names.push((await link.innerText()).split('\n')[0].trim());
        await link.click();
        await tick(page, 'Send');
        if (n === 0) {
            await shoot(page, '5-tick-boulder');
        }
        await page.goBack();
        await expect(page).toHaveURL(new RegExp(`/sections/${gym.sections.Mushroom}$`));
    }

    // One on the map.
    const canvas = page.locator('.section-canvas canvas');
    await expect.poll(() => salmonAt(canvas)).not.toBeNull();
    await canvas.click({ position: await salmonAt(canvas) });
    await expect(page).toHaveURL(/\/boulders\//);
    await tick(page, 'Flash');

    // Set after that day: the tick counts for today, says so, and names no session.
    await page.goto(setLater);
    await expect(page.getByText('this boulder was not there yet on that day')).toBeVisible();
    await expect(page.locator('[data-bw-past-session]:not([data-bw-past-session=""])')).toHaveCount(0);
    await shoot(page, '5b-set-later');

    await dot.click();
    await expect(page).toHaveURL(/\/session\/logging$/);
    const ticked = page.locator('.past-ticked li');
    await expect(ticked).toHaveCount(3);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    // The grade pad waits behind its button: Finish logging is in sight at 390 by 844 without scrolling.
    await expect(page.getByRole('button', { name: 'Add by grade' })).toHaveAttribute('aria-expanded', 'false');
    await expect(page.getByRole('button', { name: 'Finish logging' })).toBeInViewport({ ratio: 1 });
    await shoot(page, '7-dot-card');

    // Change day or length, under Finish logging: three hours instead of one and a half, then taken back.
    await page.getByRole('button', { name: 'Change day or length' }).click();
    await expect(page.locator('#bw-past-start')).not.toHaveValue('');
    await page.getByRole('button', { name: '3 h', exact: true }).click();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    await shoot(page, '7b-change');
    await page.getByRole('button', { name: 'Move', exact: true }).click();
    const answer = page.locator('.past-change-message');
    await expect(answer).toContainText(/^Moved to /);
    await expect(page.locator('.past-sub')).toContainText('3 h');
    // The card's times follow the move, also those the browser wrote in its own clock.
    const end = (await answer.innerText()).match(/– (\d{2}:\d{2})/)[1];
    await expect(page.locator('.past-head b')).toContainText(`– ${end}`);
    await expect(ticked).toHaveCount(3);
    await shoot(page, '7c-changed');
    await page.getByRole('button', { name: 'Undo', exact: true }).click();
    await expect(answer).toHaveText('Moved back.');
    await expect(page.locator('.past-sub')).toContainText('1 h 30 min');
    await expect(page.locator('.past-head b')).not.toContainText(`– ${end}`);

    await page.getByRole('button', { name: 'Finish logging' }).click();
    await expect(page).toHaveURL(/\/activity\/[0-9a-f-]{36}$/);
    for (const name of names) {
        await expect(page.getByText(name, { exact: false }).first()).toBeVisible();
    }
    await expect(dot).toHaveCount(0);
    await shoot(page, '8-activity');
});
