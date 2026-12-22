// Waiting for the page's service worker, also when WebKit loses it while the page loads. Specs use it through fixtures.mjs.
import { expect } from '@playwright/test';

// Below sw-guard.js's 8 s, so the page's own reload does not come first.
const WORKER_READY_MS = 6000;

function workerReady(page) {
    return page.evaluate(ms => Promise.race([
        navigator.serviceWorker.ready.then(() => true),
        new Promise(resolve => setTimeout(() => resolve(false), ms))
    ]), WORKER_READY_MS);
}

/**
 * Waits until the page is controlled by an activated worker. clients.claim() only takes the documents that exist when
 * the worker activates, so a navigation already in flight at that moment stays uncontrolled for its whole life; such a
 * page is reloaded once.
 *
 * WebKit's networking process sometimes crashes while the page loads. The registration then fails, `ready` never settles,
 * and the page gets itself back by a reload: sw-guard.js after about 8 s, circuit-watchdog.js after 40 s. Asking for
 * `ready` across that reload failed the test, so a page without a worker after WORKER_READY_MS is reloaded here, once;
 * the log says so, and a page that has no worker after that fails its test.
 */
export async function controlled(page) {
    if (!await workerReady(page)) {
        console.log(`[worker lost] no worker ${WORKER_READY_MS} ms after the page loaded, reloading once: ${page.url()}`);
        await page.reload();
        expect(await workerReady(page), 'a worker is ready after a reload').toBe(true);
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
