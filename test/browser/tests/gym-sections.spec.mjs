// The sections of a gym, as a climber finds them: from the gym's page to a section, its boulders by the day they were set,
// the filter, and a boulder they log and rate. BW_PICTURES names a folder that gets a picture of each page, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const WIDTHS = [390, 1280];

// The page as the server draws it now. In the browser it is drawn twice, and for a moment between the two nothing is on it,
// which a count of zero would take for "deleted".
const onServer = async (page) => (await page.request.get(page.url())).text();

for (const width of WIDTHS) {
    test(`a climber goes from the gym to a section and filters it at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const { gym } = world;
        await signIn(page, world.users.finn, `/gyms/${gym.id}`);
        await expect(page.getByRole('heading', { name: 'Sections' })).toBeVisible();
        await expect(page.locator('.gym-section')).toHaveCount(Object.keys(gym.sections).length);
        const grade = page.getByRole('button', { name: '6B', exact: true });
        await expect(grade).toBeHidden();
        await page.getByText('Not in a section? Log by grade').click();
        await expect(grade).toBeVisible();
        await page.getByRole('link', { name: /^Slab/ }).click();

        await expect(page.getByRole('heading', { level: 1, name: 'Slab' })).toBeVisible();
        const rows = page.locator('.section-boulder');
        await expect(rows).toHaveCount(11);
        await expect(page.locator('.section-set')).toHaveCount(2);
        const blue = page.getByRole('button', { name: 'Blue', exact: true });
        await clickUntil(blue, () => expect(blue).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
        await expect(rows).toHaveCount(2);
        const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(wide, 'the page does not scroll sideways').toBeLessThanOrEqual(0);

        await rows.first().click();
        await expect(page.getByRole('button', { name: 'Send', exact: true })).toBeVisible();
        const badge = page.locator('.result-badge');
        await expect(badge).toHaveCount(0);
        await page.getByRole('button', { name: 'Send', exact: true }).click();
        await expect(badge).toHaveCount(1);
        await page.getByRole('button', { name: 'Rate 4 stars' }).click();
        await expect(page.getByText(/\(1 rating\)/)).toBeVisible();
        await page.getByRole('link', { name: /Slab$/ }).click();
        await expect(page.getByRole('img', { name: 'Sent' })).toHaveCount(1);

        // Taken back, also for the next run in this world: the same log twice within a minute counts as one.
        await page.locator('.section-boulder', { has: page.getByRole('img', { name: 'Sent' }) }).click();
        const remove = page.getByRole('button', { name: 'Delete this send' });
        await expect(remove).toBeVisible();
        expect(await onServer(page)).toContain('Delete this send');
        await clickUntil(remove, () => expect.poll(() => onServer(page), { timeout: 2000 }).not.toContain('Delete this send'));
        await expect(badge).toHaveCount(0);
        await page.getByRole('link', { name: /Slab$/ }).click();
        await expect(rows).toHaveCount(11);
        await expect(page.getByRole('img', { name: 'Sent' })).toHaveCount(0);

        await page.getByRole('link', { name: 'Boulders that stood here before' }).click();
        await expect(page.getByRole('heading', { level: 1, name: 'Archive of Slab' })).toBeVisible();
        await expect(rows).toHaveCount(4);
    });

    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of the gym at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height: 844 });
            await page.emulateMedia({ colorScheme });
            const { gym } = world;
            const pages = { gym: '', section: `/sections/${gym.sections.Slab}`, stripped: `/sections/${gym.sections['Vertical left of the entrance']}`, boulder: `/boulders/${gym.boulders.climbed}`, fresh: `/boulders/${gym.boulders.fresh}` };
            await signIn(page, world.users.finn, `/gyms/${gym.id}`);
            const cookies = page.getByRole('button', { name: 'OK', exact: true });
            await expect(cookies).toBeVisible();
            await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
            for (const [name, address] of Object.entries(pages)) {
                await page.goto(`/gyms/${gym.id}${address}`);
                // The page is drawn twice, by the server and once more when it is live; the picture is of the second.
                await page.waitForTimeout(2000);
                await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
                await expect(page.getByText('Loading...')).toHaveCount(0);
                await expect(cookies).toHaveCount(0);
                // As tall as the page, so the bar at the bottom lies over nothing.
                const height = await page.evaluate(() => document.documentElement.scrollHeight);
                await page.setViewportSize({ width, height: Math.max(844, height) });
                await page.waitForTimeout(500);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-${width}-${colorScheme}.png`) });
                await page.setViewportSize({ width, height: 844 });
            }
        });
    }
}
