// What became of an unsaved edit is said at the bottom of the page. It lay over the form's own Save button on a phone; now the
// page keeps room for it, and several stand one above the other.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const say = (page, ...texts) => page.evaluate(all => all.forEach(t => window.bwDeployDrafts.show(t)), texts);
const place = page => page.locator('.bw-kept-notices');
const box = locator => locator.evaluate(e => { const r = e.getBoundingClientRect(); return { top: r.top, bottom: r.bottom }; });

async function openForm(page, world, cookies = 'accepted') {
    if (cookies) {
        await page.context().addCookies([{ name: 'cookie_consent', value: cookies, url: new URL(page.url()).origin }]);
    }
    await page.goto(`/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}/revise`);
    await expect(page.locator('[data-bw-carry="rules"][data-bw-carry-ready]')).toBeAttached({ timeout: 30000 });
}

const saveIsClear = page => expect.poll(async () => {
    await page.evaluate(() => scrollTo(0, document.documentElement.scrollHeight));
    return (await box(page.locator('.btn-submit'))).bottom <= (await box(place(page))).top;
}).toBe(true);

for (const [size, viewport] of [['a phone', { width: 390, height: 844 }], ['a small phone', { width: 320, height: 568 }], ['a desktop', { width: 1280, height: 720 }]]) {
    test(`on ${size} two notices leave Save free, and go one by one`, async ({ page, world }) => {
        await page.setViewportSize(viewport);
        await signIn(page, world.users.alice, '/walls');
        await openForm(page, world);
        await say(page, 'Your unsaved changes from before were restored.', 'This boulder changed since your unsaved edit was kept; review it before saving.');
        await saveIsClear(page);

        const [first, second] = [await box(page.locator('.bw-deploy-notice').first()), await box(page.locator('.bw-deploy-notice').last())];
        expect(first.bottom).toBeLessThanOrEqual(second.top);
        if (await page.locator('.bw-tabbar').isVisible()) {
            expect(second.bottom).toBeLessThanOrEqual((await box(page.locator('.bw-tabbar'))).top);
        }

        await page.locator('.bw-deploy-notice').last().getByRole('button', { name: 'OK' }).click();
        await page.locator('.bw-deploy-notice').first().getByRole('button', { name: 'OK' }).click();
        await expect(place(page)).toHaveCount(0);
        await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--bw-banner-h'))).toBe('0px');
    });
}

test('with the tab bar put away the notice still leaves Save free', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.alice, '/walls');
    await openForm(page, world);
    await page.evaluate(() => document.body.classList.add('bw-tabbar-collapsed'));
    await say(page, 'Your unsaved changes from before were restored.');
    await saveIsClear(page);
});

test('the notice waits until the cookie note is answered', async ({ page, world }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.alice, '/walls');
    await openForm(page, world, null);
    await say(page, 'Your unsaved changes from before were restored.');
    await expect(page.locator('.bw-consent')).toBeVisible();
    await expect(place(page)).toBeHidden();
    await page.locator('.bw-consent-accept').click();
    await expect(place(page)).toBeVisible();
});

for (const [size, viewport] of [['a phone', { width: 390, height: 844 }], ['a desktop', { width: 1280, height: 900 }]]) {
    test(`in the wall editor on ${size} the notice covers none of the tools`, async ({ page, world }) => {
        await page.setViewportSize(viewport);
        await signIn(page, world.users.wes, '/walls');
        await page.context().addCookies([{ name: 'cookie_consent', value: 'accepted', url: new URL(page.url()).origin }]);
        await page.goto(`/walls/${world.walls.large.id}`);
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.wall-tools')).toBeVisible({ timeout: 1500 }));
        await say(page, 'Your wall changes were saved before an update.');
        await expect.poll(async () => (await box(page.locator('.editor-shell.wall-phone'))).bottom <= (await box(place(page))).top).toBe(true);
        const { bottom } = await box(place(page));
        expect(bottom).toBeLessThanOrEqual(viewport.height);
        expect(bottom).toBeGreaterThan(viewport.height - 20);
    });
}
