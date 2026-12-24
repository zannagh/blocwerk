// A page's heading gets the focus by script, for screen readers: no ring. What a person reaches with Tab keeps its ring.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { openOnTablet, registerKiosk } from '../harness/kiosk.mjs';
import { openFirstHtml } from '../harness/going-live.mjs';

const focused = page => page.evaluate(() => {
    const { outlineStyle, outlineWidth } = getComputedStyle(document.activeElement);
    return { tag: document.activeElement.tagName, ring: outlineStyle !== 'none' && outlineWidth !== '0px' };
});

test('the heading of a page that is not live yet has the focus and no ring', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    for (const url of ['/profile', `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`]) {
        await openFirstHtml(page, url);
        await expect.poll(() => focused(page), url).toEqual({ tag: 'H1', ring: false });
    }
    // By hand, not with Tab: WebKit skips links and buttons there unless the system is set to reach them.
    await page.keyboard.press('Tab');
    await page.locator('.content button:enabled').first().focus();
    expect((await focused(page)).ring).toBe(true);
});

test("the wall tablet's 'Ready?' has no frame", async ({ page, world }) => {
    await registerKiosk(page, world.social.kioskToken);
    await openOnTablet(page, `/kiosk/users/${world.users.cora.id}`);
    await expect(page.getByRole('heading', { name: 'Ready?' })).toBeVisible();
    await expect.poll(() => focused(page)).toEqual({ tag: 'H1', ring: false });
});
