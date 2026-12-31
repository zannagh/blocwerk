// The roadmap tab of the official instance: the releases from the stubbed GitHub (harness/github-stub.mjs), a chosen one's
// items under them, all without a script; the script only slides. BW_PICTURES names a folder that gets pictures of it.
import fs from 'node:fs';
import { test, expect } from '../harness/fixtures.mjs';
import { stateFile } from '../harness/environment.mjs';
import { pictures } from '../harness/pictures.mjs';

const official = () => JSON.parse(fs.readFileSync(stateFile, 'utf8')).officialURL;
const chosen = page => page.locator('#release h2');
const stop = (page, id) => page.locator('.rm-stop[href="/roadmap?release=' + id + '#release"]');
const sideways = page => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

for (const width of [390, 1280]) {
    test('the roadmap shows the next website release, and any other that is chosen, at ' + width, async ({ page }) => {
        await page.setViewportSize({ width, height: 844 });
        await page.goto(official() + '/roadmap');
        await expect(chosen(page)).toHaveText('Website 1.32.x');
        await expect(stop(page, 'website-1.32.x')).toHaveAttribute('aria-current', 'true');
        await expect(page.locator('.lp-tabs a[aria-current="page"]')).toHaveText('Roadmap');
        await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', '/roadmap');
        await expect(page.locator('.rm-row').first()).toBeVisible();
        await expect(page.locator('.rm-row [role="img"]').first()).toHaveAttribute('aria-label', /^Progress: /);
        await expect(page.getByRole('heading', { name: '<script>window.__bwRoadmapPwned = true</script>' })).toBeVisible();
        expect(await page.evaluate(() => window.__bwRoadmapPwned)).toBeUndefined();
        expect(await sideways(page), 'the page does not scroll sideways').toBeLessThanOrEqual(0);
        await pictures(page, width)('roadmap');

        await stop(page, 'app-0.3.x').click();
        await expect(page).toHaveURL(/release=app-0\.3\.x#release$/);
        await expect(chosen(page)).toHaveText('App 0.3.x');
        await expect(chosen(page)).toBeInViewport();

        await page.goto(official() + '/roadmap?release=website-0.1.0#release');
        await expect(chosen(page)).toHaveText('Website 0.1.0');
        await expect(page.locator('.rm-notes li')).toHaveCount(1);
        await page.goto(official() + '/roadmap?release=no-such-thing');
        await expect(chosen(page)).toHaveText('Website 1.32.x');
    });
}

test('the arrows slide the releases, and a stop is reached by keyboard', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(official() + '/roadmap');
    const view = page.locator('.rm-view');
    const later = page.getByRole('button', { name: 'Slide to later releases' });
    await expect(later).toBeVisible();
    const before = await view.evaluate(element => element.scrollLeft);
    await later.click();
    await expect.poll(() => view.evaluate(element => element.scrollLeft)).toBeGreaterThan(before);

    await stop(page, 'website-later').focus();
    await page.keyboard.press('Enter');
    await expect(chosen(page)).toHaveText('Website, later');
    // What was chosen is in sight in the strip too: the page is at the release below, so only sideways is asked.
    await expect.poll(async () => {
        const box = await stop(page, 'website-later').boundingBox();
        return box.x >= 0 && box.x + box.width <= 390;
    }).toBe(true);
});

test('the roadmap works without a script', async ({ browser }) => {
    const context = await browser.newContext({ javaScriptEnabled: false, viewport: { width: 390, height: 844 } });
    const page = await context.newPage();
    await page.goto(official() + '/roadmap');
    await expect(page.locator('.rm-slide')).toBeHidden();
    await stop(page, 'website-1.33.x').click();
    await expect(chosen(page)).toHaveText('Website 1.33.x');
    await context.close();
});

// The landing pages set their type in pixels, which a root size leaves alone: every size is doubled, as a text zoom does.
const enlarge = (page, times) => page.evaluate(by => {
    const all = [...document.querySelectorAll('.lp, .lp *')].map(element => [element, parseFloat(getComputedStyle(element).fontSize)]);
    for (const [element, size] of all) {
        element.style.fontSize = size * by + 'px';
    }
}, times);

for (const [width, times] of [[320, 1], [390, 2]]) {
    test('the roadmap fits ' + width + ' with text ' + times + ' times its size', async ({ page }) => {
        await page.setViewportSize({ width, height: 844 });
        await page.goto(official() + '/roadmap');
        await enlarge(page, times);
        await expect(chosen(page)).toBeVisible();
        await pictures(page, width)('roadmap-text-' + times);
        expect(await sideways(page), 'the page does not scroll sideways').toBeLessThanOrEqual(0);
        const lines = await page.locator('.rm-steps span').evaluateAll(all => all.map(one => {
            const text = document.createRange();
            text.selectNodeContents(one);
            return text.getClientRects().length;
        }));
        expect(lines, 'no step name breaks inside the word').toEqual([1, 1, 1, 1, 1]);
    });
}

// The bar is the same on every landing page.
for (const path of ['/roadmap', '/about/features']) {
    test('the name and Open the app do not lie over each other with double text on ' + path, async ({ page }) => {
        await page.setViewportSize({ width: 390, height: 844 });
        await page.goto(official() + path);
        await enlarge(page, 2);
        const mark = await page.locator('.lp-mark').boundingBox();
        const open = await page.locator('.lp-bar a.lp-open').boundingBox();
        const over = mark.x < open.x + open.width && open.x < mark.x + mark.width && mark.y < open.y + open.height && open.y < mark.y + mark.height;
        expect(over).toBe(false);
        expect(await sideways(page)).toBeLessThanOrEqual(0);
    });
}

test('coming to the roadmap and leaving it again without a page load throws nothing', async ({ page }) => {
    const errors = [];
    // Not the script's: a full run opens more pages from one address than the server lets hold a circuit.
    page.on('pageerror', error => error.message.includes('Too many open pages') || errors.push(error.message));
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(official() + '/about/features');
    await page.evaluate(() => { window.__bwStayed = true; });
    for (const tab of ['Roadmap', 'Docs', 'Roadmap', 'Home']) {
        await page.locator('.lp-tabs').getByRole('link', { name: tab }).click();
        await expect(page.locator('.lp-tabs a[aria-current="page"]')).toHaveText(tab);
        // A size change is what wakes the watcher of a strip that is gone.
        await page.setViewportSize({ width: tab === 'Docs' ? 600 : 390, height: 844 });
        await page.waitForTimeout(500);
    }
    expect(await page.evaluate(() => window.__bwStayed), 'no page was loaded anew').toBe(true);
    expect(errors).toEqual([]);
});

test('an instance without the setting has no roadmap', async ({ page }) => {
    await page.goto('/roadmap');
    await expect(page).toHaveURL(/\/$/);
    await expect(page.locator('.rm-strip')).toHaveCount(0);
});
