// The harness itself: in WebKit a page whose worker never gets ready (its networking process crashed while the page
// loaded) is reloaded once by `controlled`, instead of being asked until the page reloads itself and the test fails.
// Elsewhere, and for the test of the first install, a missing worker fails: it may be the app's own fault.
import { test, expect, controlled, signIn } from '../harness/fixtures.mjs';

// In the page: `ready` never settles on the first `loads` loads of it.
function neverReady(loads) {
    const seen = Number(sessionStorage.getItem('test-loads')) + 1;
    sessionStorage.setItem('test-loads', String(seen));
    if (seen <= loads) {
        Object.defineProperty(ServiceWorkerContainer.prototype, 'ready', { get: () => new Promise(() => {}) });
    }
}

const loadsOf = page => page.evaluate(() => sessionStorage.getItem('test-loads'));

async function openWithout(page, world, loads) {
    await signIn(page, world.users.alice);
    await page.addInitScript(neverReady, loads);
    await page.goto('/walls');
}

test('in WebKit a page that lost its worker while loading is reloaded once', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'webkit', 'the crash is WebKit\'s');
    await openWithout(page, world, 1);

    await controlled(page);

    expect(await page.evaluate(() => !!navigator.serviceWorker.controller)).toBe(true);
    expect(await loadsOf(page)).toBe('2');
});

test('in WebKit a page that has no worker after the reload either fails', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'webkit', 'the crash is WebKit\'s');
    await openWithout(page, world, 99);

    await expect(controlled(page)).rejects.toThrow('a worker is ready after a reload');
});

// In the page: the worker behind the controller answers nothing on the first load, as after the crash. The guard gives it
// two asks of 4 s and reloads.
function silentWorker(sign) {
    const seen = Number(sessionStorage.getItem('test-loads')) + 1;
    sessionStorage.setItem('test-loads', String(seen));
    if (seen === 1) {
        ServiceWorker.prototype.postMessage = () => {};
        if (sign) {
            console.warn(sign);
        }
    }
}

for (const [name, sign, line] of [
    ['with a sign of the crash', 'UnknownError: An internal error was encountered in the Indexed Database server', '[guard reload] after a crash of WebKit'],
    ['without one', '', '[guard reload] no crash sign']
]) {
    test(`in WebKit a page whose worker went silent is ready only after its own reload, ${name}`, async ({ page, world, browserName }) => {
        test.skip(browserName !== 'webkit', 'the crash is WebKit\'s');
        await signIn(page, world.users.alice);
        await controlled(page);
        await page.addInitScript(silentWorker, sign);
        await page.goto('/walls');

        const lines = [];
        const log = console.log;
        console.log = text => lines.push(text);
        try {
            await controlled(page);
        } finally {
            console.log = log;
        }

        expect(await loadsOf(page)).toBe('2');
        expect(lines.map(l => l.split(':')[0])).toEqual([line]);
    });
}

test('a worker missing on the first load fails in Chromium, and in WebKit where the test asks for it', async ({ page, world, browserName }) => {
    await openWithout(page, world, 1);

    const options = browserName === 'webkit' ? { reloadIfLost: false, readyMs: 2000 } : { readyMs: 2000 };
    await expect(controlled(page, options)).rejects.toThrow('a worker is ready on the first load');

    expect(await loadsOf(page)).toBe('1');
});
