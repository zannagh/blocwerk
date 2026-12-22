// Waiting for the page's service worker, also when WebKit loses it while the page loads. Specs use it through fixtures.mjs.
import { expect, test } from '@playwright/test';

// Below sw-guard.js's 8 s, so the page's own reload does not usually come first.
const LOST_AFTER_MS = 6000;

// Where nothing is reloaded: long enough for a slow start, short enough to fail with a sentence before the test's timeout.
const FAILS_AFTER_MS = 30000;

function workerReady(page, ms) {
    return page.evaluate(limit => Promise.race([
        navigator.serviceWorker.ready.then(() => true),
        new Promise(resolve => setTimeout(() => resolve(false), limit))
    ]), ms);
}

/** What the page knows of its registration, to tell a lost worker from a slow install. */
function registrationState(page) {
    return page.evaluate(() => Promise.race([
        navigator.serviceWorker.getRegistration('/').then(
            r => (r ? ['installing', 'waiting', 'active'].filter(k => r[k]).join('+') || 'empty' : 'none'),
            e => `unreadable (${e.name})`),
        new Promise(resolve => setTimeout(() => resolve('no answer'), 1000))
    ]));
}

/**
 * Waits until the page is controlled by an activated worker. clients.claim() only takes the documents that exist when
 * the worker activates, so a navigation already in flight at that moment stays uncontrolled for its whole life; such a
 * page is reloaded once.
 *
 * WebKit's networking process sometimes crashes while the page loads. The registration then fails, `ready` never settles,
 * and the page gets itself back by a reload: sw-guard.js after about 8 s, circuit-watchdog.js after 40 s. Asking for
 * `ready` across that reload failed the test, so in WebKit a page without a worker after LOST_AFTER_MS is reloaded here,
 * once; the log says so (flaky-report.mjs counts it), and a page that has no worker after that fails its test.
 *
 * That cannot tell the crash from a fault of the app on a first visit. So Chromium, which has no such crash, never
 * reloads, and `reloadIfLost: false` keeps WebKit from it too, for the test that proves the first install.
 */
export async function controlled(page, { reloadIfLost = test.info().project.name === 'webkit', readyMs } = {}) {
    const ready = await workerReady(page, readyMs ?? (reloadIfLost ? LOST_AFTER_MS : FAILS_AFTER_MS));
    if (!ready && reloadIfLost) {
        console.log(`[worker lost] no worker ready in time (registration: ${await registrationState(page)}), reloading once: ${page.url()}`);
        await page.reload();
        expect(await workerReady(page, readyMs ?? LOST_AFTER_MS), 'a worker is ready after a reload').toBe(true);
    } else {
        expect(ready, 'a worker is ready on the first load').toBe(true);
    }
    const isControlled = () => page.evaluate(() => !!navigator.serviceWorker.controller);
    try {
        await expect.poll(isControlled, { timeout: 3000 }).toBe(true);
    } catch (e) {
        await page.reload();
        await expect.poll(isControlled, { timeout: 10000 }).toBe(true);
    }
}

/** Installs the worker and leaves the page controlled from its first request. */
export async function installWorker(page, url = '/') {
    await page.goto(url);
    await controlled(page);
    await page.reload();
    await controlled(page);
}
