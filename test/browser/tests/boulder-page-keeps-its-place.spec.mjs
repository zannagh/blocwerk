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

/** What the page sends arrives late, in order: every answer the server waits for costs it `delay` more. */
async function slowConnection(page, delay) {
    await page.routeWebSocket(/\/_blazor\?/, ws => {
        const server = ws.connectToServer();
        ws.onMessage(message => { setTimeout(() => server.send(message), delay); });
    });
}

/** The boulder's page live on a slow connection, with its photo ready to be zoomed. */
async function openSlowly(page, world) {
    const { id: wallId, boulder } = world.walls.shapes;
    await slowConnection(page, 300);
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.hana, `/walls/${wallId}/boulders/${boulder}`);
    await page.waitForLoadState('networkidle');
    await expect.poll(() => page.evaluate(() => !!document.querySelector('.panel-viewer .photo-viewport')?._bwModel)).toBe(true);
}

async function zoomIn(page) {
    const box = await page.locator('.panel-viewer .photo-viewport').boundingBox();
    await page.mouse.move(box.x + box.width / 3, box.y + box.height / 3);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -60);
    await page.keyboard.up('Control');
    await expect.poll(async () => (await view(page)).zoom).toBeGreaterThan(1.2);
}

/** Steps to the photo on the right; returns the zoom at the moment that photo is there, read in the page itself. */
async function stepRight(page) {
    const first = (await view(page)).photo;
    await page.locator('.panel-arrow.right').click();
    return await page.evaluate(async before => {
        const viewport = document.querySelector('.panel-viewer .photo-viewport');
        while (new URL(viewport.querySelector('img.wall-photo').currentSrc).pathname.replace(/\/\d+$/, '') === before) {
            await new Promise(requestAnimationFrame);
        }
        return viewport._bwModel.getZoom();
    }, first);
}

test('on a slow connection a zoom made right after stepping to another photo stays', async ({ page, world }) => {
    await openSlowly(page, world);
    await stepRight(page);
    await zoomIn(page);
    const { zoom } = await view(page);
    // Longer than all the answers the server waits for after a step.
    await page.waitForTimeout(3500);
    expect((await view(page)).zoom).toBe(zoom);
});

test('on a slow connection the photo stepped to is whole at once, also when the one before was zoomed', async ({ page, world }) => {
    await openSlowly(page, world);
    await zoomIn(page);
    expect(await stepRight(page)).toBe(1);
});
