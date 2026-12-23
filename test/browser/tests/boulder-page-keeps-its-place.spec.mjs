// Somebody else changes a boulder while its page is open: the page shows the change, and the photo somebody has stepped to
// and zoomed into stays as it is. A page that built its photo anew went back to the first one, unzoomed.
import { test, expect, signIn } from '../harness/fixtures.mjs';

/** The boulder's grade, saved from another device by a request as the offline queue sends it; its holds stay. */
async function gradeFromElsewhere(request, world, boulder, grade) {
    const client = { 'X-Blocwerk-Client': '1' };
    const { token } = await (await request.get('/api/offline/antiforgery', { headers: client })).json();
    const response = await request.post(`/api/offline/boulders/${boulder}`, {
        headers: { ...client, 'X-Blocwerk-Antiforgery': token },
        data: { queuedForUserId: world.users.hana.id, grade, lapGrades: [], holds: null }
    });
    expect(response.status(), await response.text()).toBe(200);
}

const view = page => page.evaluate(() => {
    const viewport = document.querySelector('.panel-viewer .photo-viewport');
    return {
        // Without the width at its end: the same photo is loaded sharper some time after zooming in.
        photo: new URL(viewport.querySelector('img.wall-photo').currentSrc).pathname.replace(/\/\d+$/, ''),
        zoom: viewport._bwModel.getZoom(),
        left: Math.round(viewport.scrollLeft),
        top: Math.round(viewport.scrollTop),
        same: viewport.pwSame === true
    };
});

test('the photo stepped to and its zoom stay when somebody else changes the boulder', async ({ page, browser, baseURL, world }) => {
    const { id: wallId, boulder } = world.walls.shapes;
    const address = `/walls/${wallId}/boulders/${boulder}`;
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.hana, address);
    await page.waitForLoadState('networkidle');
    const first = (await view(page)).photo;
    await page.locator('.panel-arrow.right').click();
    await expect.poll(async () => (await view(page)).photo).not.toBe(first);

    const box = await page.locator('.panel-viewer .photo-viewport').boundingBox();
    await page.mouse.move(box.x + box.width / 3, box.y + box.height / 3);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -60);
    await page.keyboard.up('Control');
    await expect.poll(async () => (await view(page)).zoom).toBeGreaterThan(1.2);
    await page.waitForLoadState('networkidle');
    await page.evaluate(() => { document.querySelector('.panel-viewer .photo-viewport').pwSame = true; });
    const before = await view(page);
    await page.screenshot({ path: '.out/shots/keeps-its-place-before.png' });

    const theirs = await browser.newContext({ baseURL });
    try {
        await signIn(await theirs.newPage(), world.users.hana);
        await gradeFromElsewhere(theirs.request, world, boulder, '7A');
        await expect(page.locator('.boulder-detail')).toContainText('7A');
        await page.waitForLoadState('networkidle');
        expect(await view(page)).toEqual(before);
        await page.screenshot({ path: '.out/shots/keeps-its-place-after.png' });
    } finally {
        await gradeFromElsewhere(theirs.request, world, boulder, '6B');
        await theirs.close();
    }
});
