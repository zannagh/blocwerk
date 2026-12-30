// Pictures of a gym's page in each of its layouts, light and dark. BW_PICTURES names the folder; without it nothing runs.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { filterButton, forgetFilter, onlySalmon, openFilter } from '../harness/gym-filter.mjs';
import { mapReady, turnTo } from '../harness/gym-pages.mjs';
import { salmon } from '../harness/gym-map-canvas.mjs';

test.beforeEach(({ context, baseURL }) => context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]));

for (const [width, height] of [[390, 844], [1024, 768], [1280, 800], [844, 390]]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of a gym's pages at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            test.setTimeout(180000);
            await page.setViewportSize({ width, height });
            await page.emulateMedia({ colorScheme });
            const shoot = async name => {
                await page.waitForTimeout(900);
                await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-pages-${name}-${width}-${colorScheme}.png`) });
            };
            const { floors } = world.mapGyms;
            await signIn(page, world.users.finn, `/gyms/${floors.id}`);
            await forgetFilter(page);
            await shoot('map');
            await turnTo(page, 'Info');
            await shoot('info');
            await turnTo(page, 'Sections');
            await shoot('list');
            const row = page.locator('.gym-list .gym-map-card', { hasText: 'Mushroom' });
            await row.click();
            await expect(page.locator('.section-boulder').first()).toBeVisible();
            await shoot('list-section');

            await page.goto(`/gyms/${floors.id}?section=${floors.sections.Mushroom}`);
            await mapReady(page);
            await expect(page.locator('.gym-map-sheet .section-boulder').first()).toBeVisible();
            await shoot('section');
            await forgetFilter(page);
            await openFilter(page);
            await shoot('filter');
            await page.locator('.gym-map-close').click();
            // In a wide window the filter's button is there all along: the card has to be gone.
            await expect(page.locator('.gym-map-close')).toHaveCount(0);
            await expect(filterButton(page)).toBeVisible();
            await onlySalmon(page);
            await shoot('filtered');
            await expect.poll(() => salmon(page)).not.toBeNull();
            const send = page.locator('.gym-map-boulder .attempt-btn.send');
            await page.mouse.click(...await salmon(page));
            await expect(send).toBeVisible();
            await shoot('boulder');
            await forgetFilter(page);

            await page.goto(`/gyms/${world.gym.id}`);
            await expect(page.locator('.gym-list .gym-map-card').first()).toBeVisible();
            await shoot('nomap');
            await signIn(page, world.users.hugo, `/gyms/${world.gym.id}?view=info`);
            await expect(page.locator('.gym-team')).toBeVisible();
            await shoot('team');
            const log = page.getByText('Not in a section? Log by grade');
            await turnTo(page, 'Sections');
            await clickUntil(log, () => expect(page.getByRole('button', { name: '6B', exact: true })).toBeVisible({ timeout: 1000 }));
            await shoot('log');
        });
    }
}
