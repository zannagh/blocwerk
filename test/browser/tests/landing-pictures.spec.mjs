// Takes the landing page's app pictures (wwwroot/img/landing/phone), 1206x2622, light and dark, from the made-up climber of
// seed/SeedShowcase.cs. Not a test of anything, so it only runs on request:
//   BW_SHOWCASE=1 BW_PICTURES=<folder> npx playwright test tests/landing-pictures.spec.mjs --project=chromium
import fs from 'node:fs';
import path from 'node:path';
import { test, expect } from '../harness/fixtures.mjs';
import { stateFile } from '../harness/environment.mjs';

test.skip(!process.env.BW_SHOWCASE || !process.env.BW_PICTURES, 'only when the pictures are wanted');

const state = () => JSON.parse(fs.readFileSync(stateFile, 'utf8'));

test('the app views, light and dark', async ({ browser }) => {
    test.setTimeout(240000);
    const { world, baseURL } = state();
    const user = world.users.showcase;
    for (const colorScheme of ['dark', 'light']) {
        const context = await browser.newContext({ baseURL, colorScheme, viewport: { width: 402, height: 874 }, deviceScaleFactor: 3, hasTouch: true });
        const page = await context.newPage();
        await page.goto('/dev/login?userId=' + user.id + '&returnUrl=' + encodeURIComponent('/walls'));
        // Hidden for the pictures: notices, and the app's own tab bar and page dots, which would show under the page's fade.
        const hidden = '.bw-conn-pill, .bw-install, .bw-consent, .bw-tabbar, .tabbar-restore, .carousel-dots { display: none !important; }';
        const shoot = async name => {
            const ok = page.locator('.bw-consent-accept');
            await ok.waitFor({ timeout: 2500 }).then(() => ok.click(), () => {});
            await page.addStyleTag({ content: hidden });
            await page.waitForTimeout(2500);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${name}-${colorScheme}.png`) });
        };
        // The photo zoomed about a point of it (0 to 1 each way), as ctrl+wheel or a pinch does.
        const zoom = async (photo, x, y, steps) => {
            const box = await photo.boundingBox();
            await page.mouse.move(box.x + box.width * x, box.y + box.height * y);
            await page.keyboard.down('Control');
            for (let i = 0; i < steps; i++) {
                await page.mouse.wheel(0, -60);
                await page.waitForTimeout(120);
            }

            await page.keyboard.up('Control');
        };
        const photo = () => page.locator('.photo-editor img.wall-photo').first();
        const wall = '/walls/' + world.walls.showcase.id;
        await page.goto(wall);
        await page.waitForTimeout(4000);
        await page.getByRole('button', { name: 'Show how often each area is used' }).first().click();
        await page.waitForTimeout(2000);
        await page.getByRole('button', { name: 'Show how many boulders use each hold' }).first().click();
        await page.waitForTimeout(2000);
        // A small zoom step: the numbers are drawn for the zoom that shows.
        await zoom(photo(), 0.5, 0.45, 1);
        await page.waitForTimeout(1000);
        await shoot('wall');
        await page.goto(wall + '?view=boulders');
        await shoot('styles');
        await page.locator('.style-card[data-card="all"]').click();
        await page.locator('.boulder-card').filter({ hasText: 'Sidewinder' }).click();
        await page.waitForTimeout(3000);
        await shoot('boulder');
        await page.goto(`/gyms/${world.mapGyms.showcase.id}`);
        await page.waitForTimeout(3000);
        await shoot('gym');
        await page.goto('/activity');
        // The grid opens on this calendar year, nearly empty early in it: take the year the climbing is mostly in.
        const year = page.getByRole('button', { name: String(new Date(Date.now() - 180 * 864e5).getFullYear()), exact: true });
        await page.waitForTimeout(2000);
        if (await year.count()) {
            await year.click();
        }

        await shoot('activity');
        await page.goto('/profile?tab=account');
        const question = page.getByText('Public walls', { exact: true }).first();
        await expect(question).toBeVisible();
        await page.waitForTimeout(3000);
        await question.evaluate(e => { e.scrollIntoView({ block: 'start' }); window.scrollBy(0, -90); });
        await shoot('visibility');
        await context.close();
    }
});
