// The landing page of the official instance (Blocwerk__OfficialInstance, a second app on the same data; see
// harness/environment.mjs): a signed-out visitor at "/" sees it, its tabs are pages of their own, "Open the app" leads a guest
// to what they can browse (public walls and gyms) and a signed-in person to the walls list, who is also sent on from "/".
import fs from 'node:fs';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { stateFile } from '../harness/environment.mjs';
import { pictures } from '../harness/pictures.mjs';

const official = () => JSON.parse(fs.readFileSync(stateFile, 'utf8')).officialURL;

test('a signed-out visitor sees the landing page, and Open the app leads to what a guest can browse', async ({ page }) => {
    await page.goto(official() + '/');
    await expect(page.locator('.lp h1')).toHaveText('Blocwerk.');
    await expect(page.locator('.lp-tag')).toHaveText('Your wall, hold by hold.');
    await expect(page.locator('.lp-badge')).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);

    await page.locator('.lp-hero').getByRole('link', { name: 'Open the app' }).click();
    await expect(page).toHaveURL(/\/public\/walls/);
});

for (const width of [320, 360, 390, 1280]) {
    test(`the top menu of the landing pages is all on the screen, nothing over another, at ${width}`, async ({ page }) => {
        await page.setViewportSize({ width, height: 844 });
        for (const [at, shot] of [['/', 'home'], ['/about/features', 'features'], ['/about/docs', 'docs'], ['/gym-owners', 'gym-owners'], ['/roadmap', 'roadmap']]) {
            await page.goto(official() + at);
            await expect(page.locator('.lp-bar a.lp-open')).toBeVisible();
            // On a phone the home tab has its links behind "Menu" (the screens take the tabs' room); the rest keep the tabs.
            const folded = at === '/' && width <= 700;
            if (folded) {
                await expect(page.locator('.lp-tabs')).toBeHidden();
                await page.locator('.lp-menu summary').click();
                await expect(page.locator('.lp-menu nav a')).toHaveText(['Home', 'Features', 'Docs', 'For gym owners', 'Roadmap']);
                await page.locator('.lp-menu summary').click();
            }

            // All in one look: the name and the tabs, as they lie at one moment. The page may be exchanged under a look,
            // so look until all that is meant to be there is, and measure that look.
            let boxes;
            await expect.poll(async () => {
                boxes = await page.locator('.lp-bar a').evaluateAll(all => all.filter(one => one.checkVisibility()).map(one => {
                    const { x, y, width: wide, height } = one.getBoundingClientRect();
                    return { name: one.textContent.trim(), x, y, width: wide, height };
                }));
                return boxes.map(box => box.name);
            }).toEqual(folded ? ['Blocwerk.', 'Open the app'] : ['Blocwerk.', 'Home', 'Features', 'Docs', 'For gym owners', 'Roadmap', 'Open the app']);
            for (const box of boxes) {
                expect(box.width, `${box.name} shows at ${at}`).toBeGreaterThan(0);
                expect(box.x, `${box.name} starts on the screen at ${at}`).toBeGreaterThanOrEqual(0);
                expect(box.x + box.width, `${box.name} ends on the screen at ${at}`).toBeLessThanOrEqual(width);
            }

            for (const [i, a] of boxes.entries()) {
                for (const b of boxes.slice(i + 1)) {
                    const over = a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;
                    expect(over, `${a.name} does not lie over ${b.name} at ${at}`).toBe(false);
                }
            }

            if (at === '/') {
                await pictures(page, width)(`landing-menu-${shot}`, { screen: true });
            }
        }
    });
}

test('Open the app leads a signed-in person to the walls list', async ({ page, world }) => {
    await page.goto(official() + '/dev/login?userId=' + world.users.lena.id + '&returnUrl=' + encodeURIComponent('/about/docs'));
    await page.locator('.lp-bar').getByRole('link', { name: 'Open the app' }).click();
    await expect(page).toHaveURL(/\/walls$/);
    await expect(page.locator('.lp')).toHaveCount(0);
});

test('Features, Docs and For gym owners are pages anyone can open', async ({ page }) => {
    for (const [path, heading] of [['/about/features', 'Features'], ['/about/docs', 'Documentation'], ['/gym-owners', 'For gym owners']]) {
        await page.goto(official() + path);
        await expect(page.locator('.lp h1')).toHaveText(heading);
        await expect(page.locator('.lp-tabs a[aria-current="page"]')).toHaveCount(1);
    }
    await expect(page.getByRole('link', { name: 'Find it in the list of gyms' })).toHaveAttribute('href', '/gyms');
});

test('a signed-in person at "/" is sent on, not shown the landing page', async ({ page, world }) => {
    await page.goto(official() + '/dev/login?userId=' + world.users.lena.id + '&returnUrl=' + encodeURIComponent('/walls'));
    await page.goto(official() + '/');
    await expect(page).toHaveURL(/\/walls/);
    await expect(page.locator('.lp')).toHaveCount(0);
});

test('an instance without the setting keeps its Get Started page and has no landing pages', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('link', { name: 'Get Started' })).toBeVisible();
    await expect(page.locator('.lp')).toHaveCount(0);
    await page.goto('/about/docs');
    await expect(page.locator('.lp')).toHaveCount(0);
    await page.goto('/landing');
    await expect(page).toHaveURL(/\/$/);
    await expect(page.getByRole('link', { name: 'Get Started' })).toBeVisible();
});

test('an instance without the setting has no way to a landing page in its (i) menu', async ({ page, world }) => {
    await signIn(page, world.users.lena, '/walls');
    const known = page.getByRole('link', { name: 'Keyboard shortcuts' });
    await clickUntil(page.getByTitle('Info'), () => expect(known).toBeVisible({ timeout: 1000 }));
    await expect(page.getByRole('link', { name: 'What Blocwerk is' })).toHaveCount(0);
});

for (const width of [390, 1280]) {
    test(`"/landing" shows the landing page signed out and signed in, and the (i) menu leads back to it, at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const shoot = pictures(page, width);
        await page.goto(official() + '/landing');
        await expect(page.locator('.lp h1')).toHaveText('Blocwerk.');
        await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', '/');
        await shoot('landing-address-signed-out');

        await page.goto(official() + '/dev/login?userId=' + world.users.lena.id + '&returnUrl=' + encodeURIComponent('/walls'));
        const entry = page.getByRole('link', { name: 'What Blocwerk is' });
        await clickUntil(page.getByTitle('Info'), () => expect(entry).toBeVisible({ timeout: 1000 }));
        await shoot('landing-address-info-menu');
        await entry.click();
        await expect(page).toHaveURL(/\/landing$/);
        await expect(page.locator('.lp h1')).toHaveText('Blocwerk.');
        await shoot('landing-address-signed-in');

        // Reading on keeps a signed-in person on the landing pages, by the Home tab and by the name.
        for (const way of [page.locator('.lp-tabs').getByRole('link', { name: 'Home' }), page.locator('.lp-mark')]) {
            if (width <= 700) {
                await page.locator('.lp-menu summary').click();
                await page.locator('.lp-menu').getByRole('link', { name: 'Features' }).click();
            } else {
                await page.locator('.lp-tabs').getByRole('link', { name: 'Features' }).click();
            }

            await expect(page.locator('.lp h1')).toHaveText('Features');
            await way.click();
            await expect(page).toHaveURL(/\/landing$/);
            await expect(page.locator('.lp h1')).toHaveText('Blocwerk.');
        }
    });
}

// BW_PICTURES names a folder that gets a picture of each page, light and dark; either way nothing may scroll sideways.
for (const width of [430, 1440]) {
    test(`the four pages at ${width} fit the screen`, async ({ page }) => {
        await page.setViewportSize({ width, height: 900 });
        const shoot = pictures(page, width);
        for (const [path, name] of [['/', 'landing-home'], ['/about/features', 'landing-features'], ['/about/docs', 'landing-docs'], ['/gym-owners', 'landing-gyms']]) {
            await page.goto(official() + path);
            await expect(page.locator('.lp h1')).toBeVisible();
            await shoot(name);
        }
    });
}
