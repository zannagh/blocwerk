// A gym's setting plan: who runs the gym sets a date, climbers and visitors see it. BW_PICTURES names a folder that gets a
// picture of each page, light and dark.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { turnTo } from '../harness/gym-pages.mjs';
import { pictures } from '../harness/pictures.mjs';

const inTwoWeeks = () => new Date(Date.now() + 14 * 864e5).toISOString().slice(0, 10);

for (const width of [390, 1280]) {
    test(`a date set for a section is seen by climbers and visitors at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const shoot = pictures(page, width);
        const { gym } = world;
        const plan = `/gyms/${gym.id}/plan`;
        const section = `sections/${gym.sections.Cave}`;
        const boulder = `boulders/${gym.boulders.climbed}`;
        const row = page.locator('.plan-box', { hasText: 'Cave' });

        await signIn(page, world.users.hugo, plan);
        const zone = page.getByLabel("The gym's time zone");
        await expect(zone).toBeEnabled();
        await zone.selectOption('Europe/Berlin');
        await row.getByLabel('Next reset').fill(inTwoWeeks());
        await row.getByRole('button', { name: 'Save' }).click();
        await expect(row.getByText('Reset on')).toBeVisible();
        try {
            await page.locator('.plan-box', { hasText: 'Slab' }).getByRole('checkbox').check();
            await expect(page.getByRole('button', { name: 'Set for 1 section' })).toBeVisible();
            await shoot('setting-plan-runs', { screen: true });

            for (const [name, at] of [['gym', `/gyms/${gym.id}`], ['section', `/gyms/${gym.id}/${section}`], ['boulder', `/gyms/${gym.id}/${boulder}`]]) {
                await signIn(page, world.users.finn, at);
                if (name === 'gym') {
                    await turnTo(page, 'Info');
                }
                await expect(page.locator(name === 'gym' ? '.plan-card' : '.plan-when')).toBeVisible();
                await shoot(`setting-plan-climber-${name}`);
            }

            await page.context().clearCookies();
            for (const [name, at] of [['gym', ''], ['section', `/${section}`], ['boulder', `/${boulder}`]]) {
                await page.goto(`/public/gyms/${gym.id}${at}`);
                await expect(page.getByText(/New boulders on \d/).first()).toBeVisible();
                await shoot(`setting-plan-visitor-${name}`);
            }
        } finally {
            // Other tests look at the same gym.
            await signIn(page, world.users.hugo, plan);
            const takeOff = page.getByRole('button', { name: 'Take the date off Cave' });
            await takeOff.click();
            await expect(takeOff).toHaveCount(0);
        }
    });
}
