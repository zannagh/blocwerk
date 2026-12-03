// The tab bar marks the tab of the page on screen (.active + aria-current), on a phone and on a desktop window, in both
// colour schemes, after a full load and after in-app navigation, and always offers Tools: the profile has no switch
// that moves it away. BW_SHOTS=<dir> also saves a screenshot per page, size and scheme.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const active = page => page.locator('.bw-tabbar .nav-item.active');

async function expectActive(page, label) {
    await expect(active(page)).toHaveCount(1);
    await expect(active(page)).toHaveText(label);
    await expect(active(page)).toHaveAttribute('aria-current', 'page');
}

// Pia logs climbs in another spec, which starts a session and turns the first tab from Walls into Session.
async function withoutSession(page, world) {
    await signIn(page, world.users.pia, '/session');
    const end = page.locator('.session-end');
    await expect(end.or(page.getByText('No session is running.'))).toBeVisible();
    if (await end.isVisible()) {
        await end.click();
        await expect(page).toHaveURL(/\/activity$/);
    }
}

async function shoot(page, name) {
    const dir = process.env.BW_SHOTS;
    if (dir) {
        const consent = page.locator('.bw-consent');
        if (await consent.isVisible()) {
            await consent.getByRole('button', { name: 'OK' }).click();
        }
        await page.screenshot({ path: `${dir}/${test.info().project.name}-${name}.png` });
    }
}

const sizes = [
    ['phone', { phone: 'iPhone 13' }, { width: 402, height: 874 }],
    ['desktop', {}, { width: 1440, height: 900 }]
];

for (const [size, options, viewport] of sizes) {
    for (const scheme of ['light', 'dark']) {
        test.describe(`${size} ${scheme}`, () => {
            test.use(options);

            test('the current page\'s tab is active, and Tools is always in the bar', async ({ page, world }) => {
                await page.setViewportSize(viewport);
                await page.emulateMedia({ colorScheme: scheme });
                await withoutSession(page, world);
                await page.goto('/profile');
                await expectActive(page, 'Profile');
                await expect(page.locator('.bw-tabbar .nav-item', { hasText: 'Tools' })).toBeVisible();
                await expect(page.getByText('Show Tools in navigation bar')).toHaveCount(0);
                await shoot(page, `${size}-${scheme}-profile`);

                for (const [url, label] of [['/tools', 'Tools'], ['/walls', 'Walls'], ['/profile', 'Profile'], ['/tools', 'Tools']]) {
                    await page.evaluate(u => window.Blazor.navigateTo(u), url);
                    await expect(page).toHaveURL(new RegExp(`${url}$`));
                    await expectActive(page, label);
                }
                await shoot(page, `${size}-${scheme}-tools`);
            });
        });
    }
}

test('the Guides page marks Tools, and back and forward re-mark the tab of the page shown', async ({ page, world }) => {
    await withoutSession(page, world);
    await page.goto('/guides');
    await expectActive(page, 'Tools');

    for (const [url, label] of [['/walls', 'Walls'], ['/profile', 'Profile']]) {
        await page.evaluate(u => window.Blazor.navigateTo(u), url);
        await expect(page).toHaveURL(new RegExp(`${url}$`));
        await expectActive(page, label);
    }

    await page.goBack();
    await expect(page).toHaveURL(/\/walls$/);
    await expectActive(page, 'Walls');
    await page.goBack();
    await expect(page).toHaveURL(/\/guides$/);
    await expectActive(page, 'Tools');
    await page.goForward();
    await expect(page).toHaveURL(/\/walls$/);
    await expectActive(page, 'Walls');
});
