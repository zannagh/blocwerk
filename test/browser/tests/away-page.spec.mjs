// A page whose browser went away without a goodbye (a locked phone) is kept by the server and only notes what changes
// meanwhile. When the browser is back, the same page, not a fresh load, shows it, and keeps what somebody was doing in it.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

// Once a service worker has taken the page over, WebKit's requests no longer pass page.route: the way back through long
// polling then slipped through the gate below, and the page was not away at all.
test.use({ serviceWorkers: 'block' });

test.afterEach(({ page }) => leaveEditors(page));

const status = page => page.evaluate(() => window.blocwerkConnection.status());

// The page's connection through a gate: `cut` ends it and refuses new ones (the fallbacks too) until `restore`.
async function gatedConnection(page) {
    let away = false;
    const open = new Set();
    await page.routeWebSocket(/\/_blazor\?/, ws => {
        if (away) {
            ws.close();
            return;
        }
        const server = ws.connectToServer();
        open.add({ ws, server });
    });
    await page.route(/\/_blazor(\/negotiate)?\?/, route => away ? route.abort() : route.continue());
    return {
        cut: async () => {
            away = true;
            for (const { ws, server } of open) {
                await server.close();
                await ws.close();
            }
            open.clear();
            await expect.poll(() => status(page), { timeout: 30000 }).not.toBe('connected');
        },
        restore: async () => {
            // Away all the time: a page that slipped back in between would prove nothing.
            expect(await status(page)).not.toBe('connected');
            away = false;
            await page.evaluate(() => window.blocwerkConnection.reconnect());
            await expect.poll(() => status(page), { timeout: 30000 }).toBe('connected');
        }
    };
}

/** Opens the page live and marks it, so `same` can tell it from a fresh load. */
async function openLive(page, user, address) {
    await signIn(page, user, address);
    await expect.poll(() => page.evaluate(() => window.blocwerkConnection.circuitOpened() && window.blocwerkConnection.status()),
        { timeout: 30000 }).toBe('connected');
    await page.waitForLoadState('networkidle');
    await page.waitForFunction(() => performance.now() > 3000);
    await page.evaluate(() => { window.pwSamePage = true; });
}

const same = page => page.evaluate(() => window.pwSamePage === true);

/** Somebody else at another device, while `during` runs. */
async function elsewhere(browser, baseURL, user, during) {
    const theirs = await browser.newContext({ baseURL });
    try {
        const other = await theirs.newPage();
        await signIn(other, user);
        await during(other, theirs.request);
    } finally {
        await theirs.close();
    }
}

/** The boulder's grade, saved by a request as the offline queue sends it; its holds stay. */
async function gradeFromElsewhere(request, user, boulder, grade) {
    const client = { 'X-Blocwerk-Client': '1' };
    const { token } = await (await request.get('/api/offline/antiforgery', { headers: client })).json();
    const response = await request.post(`/api/offline/boulders/${boulder}`, {
        headers: { ...client, 'X-Blocwerk-Antiforgery': token },
        data: { queuedForUserId: user.id, grade, lapGrades: [], holds: null }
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
        top: Math.round(viewport.scrollTop)
    };
});

test('what changed while the browser was away shows on the same page once it is back', async ({ page, browser, baseURL, world }) => {
    const connection = await gatedConnection(page);
    const boulder = `/walls/${world.walls.alpha.id}/boulders/${world.walls.alpha.boulder}`;
    await openLive(page, world.users.alice, boulder);
    const summary = page.locator('.rating-summary');
    const before = await summary.innerText();

    await connection.cut();
    await elsewhere(browser, baseURL, world.users.carol, async other => {
        await other.goto(boulder);
        await expect(other.locator('#bw-my-rating')).toBeVisible();
        // No other spec looks at Carol's stars; whichever she gave before, the average moves.
        const stars = await other.getByRole('button', { name: 'Rate 5 stars' }).evaluate(b => b.classList.contains('bw-opt-on')) ? 2 : 5;
        const sent = other.waitForResponse(r => r.request().method() === 'POST' && !r.url().includes('_blazor'));
        await other.getByRole('button', { name: `Rate ${stars} stars` }).click();
        expect((await sent).ok()).toBe(true);
        await expect(other.locator('.rating-summary')).not.toHaveText(before);
    });
    expect(await status(page)).not.toBe('connected');
    expect(await summary.innerText()).toBe(before);

    await connection.restore();
    await expect(summary).not.toHaveText(before, { timeout: 30000 });
    expect(await same(page)).toBe(true);
});

test('a typed comment, the photo stepped to and its zoom stay, also when the browser was away twice', async ({ page, browser, baseURL, world }) => {
    const connection = await gatedConnection(page);
    const { id: wall, boulder } = world.walls.shapes;
    await page.setViewportSize({ width: 1280, height: 900 });
    await openLive(page, world.users.hana, `/walls/${wall}/boulders/${boulder}`);
    const first = (await view(page)).photo;
    await page.locator('.panel-arrow.right').click();
    await expect.poll(async () => (await view(page)).photo).not.toBe(first);
    const box = await page.locator('.panel-viewer .photo-viewport').boundingBox();
    await page.mouse.move(box.x + box.width / 3, box.y + box.height / 3);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -60);
    await page.keyboard.up('Control');
    await expect.poll(async () => (await view(page)).zoom).toBeGreaterThan(1.2);
    // Typed without the page scrolling to the box, which is far below the photo.
    await page.locator('.comment-input').evaluate(e => {
        e.focus({ preventScroll: true });
        e.value = 'Not sent yet';
        e.dispatchEvent(new Event('input', { bubbles: true }));
    });
    await page.waitForLoadState('networkidle');
    const before = await view(page);

    await elsewhere(browser, baseURL, world.users.hana, async (other, request) => {
        try {
            for (const grade of ['7A', '7B']) {
                await connection.cut();
                await gradeFromElsewhere(request, world.users.hana, boulder, grade);
                await expect(page.locator('.boulder-detail')).not.toContainText(grade);
                await connection.restore();
                await expect(page.locator('.boulder-detail')).toContainText(grade, { timeout: 30000 });
                await page.waitForLoadState('networkidle');
                expect(await view(page)).toEqual(before);
                await expect(page.locator('.comment-input')).toHaveValue('Not sent yet');
            }
        } finally {
            await gradeFromElsewhere(request, world.users.hana, boulder, '6B');
        }
    });
    expect(await same(page)).toBe(true);
});

test('an open wall editor stays open when the wall changed while the browser was away', async ({ page, browser, baseURL, world }) => {
    const connection = await gatedConnection(page);
    const { id: wall, boulder } = world.walls.shapes;
    await openLive(page, world.users.hana, `/walls/${wall}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await page.locator('.bw-toolbar').evaluate(e => { e.pwSame = true; });

    await elsewhere(browser, baseURL, world.users.hana, async (other, request) => {
        try {
            await connection.cut();
            await gradeFromElsewhere(request, world.users.hana, boulder, '7A');
            await connection.restore();
            // Longer than a reload of the page would take.
            await page.waitForTimeout(3000);
            expect(await page.locator('.bw-toolbar').evaluate(e => e.pwSame === true)).toBe(true);
            await expect(page.locator('.wall-edit-fab.editing')).toBeVisible();
        } finally {
            await gradeFromElsewhere(request, world.users.hana, boulder, '6B');
        }
    });
    expect(await same(page)).toBe(true);
});
