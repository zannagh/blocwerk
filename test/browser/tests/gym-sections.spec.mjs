// The sections of a gym, as a climber finds them: from the gym's page to a section, its boulders by the day they were set,
// the filter, and a boulder they log and rate. BW_PICTURES names a folder that gets a picture of each page, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { turnTo } from '../harness/gym-pages.mjs';

const WIDTHS = [390, 1280];

// The page as the server draws it now. In the browser it is drawn twice, and for a moment between the two nothing is on it,
// which a count of zero would take for "deleted".
const onServer = async (page) => (await page.request.get(page.url())).text();

for (const width of WIDTHS) {
    test(`a climber goes from the gym to a section and filters it at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const { gym } = world;
        await signIn(page, world.users.finn, `/gyms/${gym.id}`);
        const count = Object.keys(gym.sections).length;
        await expect(page.getByRole('heading', { name: `${count} sections` })).toBeVisible();
        await expect(page.locator('.gym-list .gym-map-card')).toHaveCount(count);
        const grade = page.getByRole('button', { name: '6B', exact: true });
        await expect(grade).toBeHidden();
        await page.getByText('Not in a section? Log by grade').click();
        await expect(grade).toBeVisible();
        // Without a map a section opens in the list's place; its name leads to its page.
        const opened = page.locator('.gym-list-open').getByRole('link', { name: 'Slab', exact: true });
        await clickUntil(page.locator('.gym-list .gym-map-card-name').getByText('Slab', { exact: true }), () => expect(opened).toBeVisible({ timeout: 1000 }));
        await opened.click();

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

    test(`a climber reports a comment and writes one at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const { gym } = world;
        const talk = page.locator('.comments-section');
        // An address of a wall that names a section leads to the same page.
        await signIn(page, world.users.finn, `/walls/${gym.sections.Cave}/boulders/${gym.boulders.climbed}`);
        await expect(page).toHaveURL(new RegExp(`/gyms/${gym.id}/boulders/${gym.boulders.climbed}$`));
        await expect(talk.getByText('Hugo', { exact: true })).toBeVisible();
        await expect(page.getByText('Remy')).toHaveCount(0);
        await expect(page.getByRole('link', { name: 'Show your name instead' })).toBeVisible();

        // Opened and closed again: a report would hide the comment from this climber for the runs after.
        const others = talk.locator('.comment-row', { hasText: 'Harder than it looks!' });
        const dialog = page.getByRole('dialog');
        await clickUntil(others.locator('summary'), () => expect(others.getByRole('button', { name: 'Report' })).toBeVisible({ timeout: 1000 }));
        await expect(others.getByRole('button', { name: /^Block/ })).toHaveCount(0);
        await clickUntil(others.getByRole('button', { name: 'Report' }), () => expect(dialog).toBeVisible({ timeout: 1000 }));
        await expect(dialog.getByText('Why are you reporting it?')).toBeVisible();
        await expect(dialog.getByText("The gym's team reads your note as you write it, but not who sent it.")).toBeVisible();
        if (process.env.BW_PICTURES) {
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `report-${width}-light.png`) });
        }

        await dialog.getByRole('button', { name: 'Cancel' }).click();
        await expect(dialog).toHaveCount(0);

        // Only now, on the live page: what is typed into the server's first drawing goes with it.
        const text = `Good one ${width} ${Date.now()}`;
        await talk.getByPlaceholder('Write a comment...').fill(text);
        await talk.getByRole('button', { name: 'Post' }).click();
        const mine = talk.locator('.comment-row', { hasText: text });
        await expect(mine).toHaveCount(1);
        const remove = mine.getByRole('button', { name: 'Delete comment' });
        expect(await onServer(page)).toContain(text);
        await clickUntil(remove, () => expect.poll(() => onServer(page), { timeout: 2000 }).not.toContain(text));
        await expect(mine).toHaveCount(0);

        const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(wide, 'the page does not scroll sideways').toBeLessThanOrEqual(0);
    });

    test(`who runs the gym finds the reports, and is asked before anything happens at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const { gym } = world;
        await signIn(page, world.users.hugo, `/gyms/${gym.id}`);
        await turnTo(page, 'Info');
        await page.getByRole('link', { name: /^Reports\s*2 open$/ }).click();
        await expect(page.getByRole('heading', { level: 1, name: 'Reports' })).toBeVisible();
        const row = page.locator('.report-row', { hasText: 'Harder than it looks!' });
        await expect(row).toHaveCount(1);
        await expect(page.getByText('Remy')).toHaveCount(0);

        // Asked and called off each time: the runs after find the same world.
        const dialog = page.getByRole('dialog');
        await clickUntil(row.getByRole('button', { name: 'Bar from this gym' }), () => expect(dialog).toBeVisible({ timeout: 1000 }));
        await expect(dialog.getByText('Bar whoever wrote this comment?')).toBeVisible();
        await dialog.getByRole('button', { name: 'Cancel' }).click();
        await expect(dialog).toHaveCount(0);
        await row.getByRole('button', { name: 'Delete comment' }).click();
        await expect(row.getByText("It can't be brought back.")).toBeVisible();
        await row.getByRole('button', { name: 'Cancel' }).click();
        await expect(row.getByRole('button', { name: 'Keep it' })).toBeVisible();

        await page.goto(`/gyms/${gym.id}/settings`);
        const barred = page.locator('section', { has: page.getByRole('heading', { name: 'Barred from this gym' }) });
        await expect(barred.getByRole('button', { name: 'Lift the bar' })).toHaveCount(1);
        const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(wide, 'the page does not scroll sideways').toBeLessThanOrEqual(0);
    });

    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of the gym at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height: 844 });
            await page.emulateMedia({ colorScheme });
            const { gym } = world;
            const pages = { gym: '', section: `/sections/${gym.sections.Slab}`, stripped: `/sections/${gym.sections['Vertical left of the entrance']}`, boulder: `/boulders/${gym.boulders.climbed}`, fresh: `/boulders/${gym.boulders.fresh}`, marks: `/sections/${gym.sections.Cave}`, archived: `/boulders/${gym.boulders.archived}`, closed: `/boulders/${gym.boulders.closed}` };
            const others = [['barred', world.users.remy, gym.boulders.climbed], ['taken-down', world.users.hugo, gym.boulders.takenDown], ['team', world.users.hugo, gym.boulders.climbed], ['reports', world.users.hugo, null, '/reports'], ['settings', world.users.hugo, null, '/settings'], ['gym-team', world.users.hugo, null, '']];
            await signIn(page, world.users.finn, `/gyms/${gym.id}`);
            const cookies = page.getByRole('button', { name: 'OK', exact: true });
            await expect(cookies).toBeVisible();
            await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
            const shots = [...Object.entries(pages).map(([name, address]) => [name, null, address]), ...others.map(([name, user, id, at]) => [name, user, at ?? `/boulders/${id}`])];
            for (const [name, user, address] of shots) {
                if (user) {
                    await signIn(page, user, `/gyms/${gym.id}${address}`);
                } else {
                    await page.goto(`/gyms/${gym.id}${address}`);
                }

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
