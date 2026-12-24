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

// What a page of WebKit's reports when the networking process has crashed, and nothing else makes it say.
const CRASH_SIGN = /internal error/i;

// What often comes with a crash, but also without one: a page left while its storage is busy says that the connection is
// closing. Good enough for the wording of a log line, not for doing a step again.
const CRASH_HINT = /internal error|Indexed Database|database connection is closing|service worker registration failed/i;

// Per page: whether its console showed a sign or a hint, and the last reload by its guard that was reported.
const seen = new WeakMap();

/** Notes the signs of a crash of WebKit in the page's console: for `actAsAt` (kiosk.mjs), and the hints for `guardDecided`. */
export function watchForCrash(page) {
    const notes = { crashed: false, hinted: false, reload: null };
    seen.set(page, notes);
    page.on('console', message => {
        notes.crashed ||= CRASH_SIGN.test(message.text());
        notes.hinted ||= CRASH_HINT.test(message.text());
    });
}

/** Whether a navigation failed by WebKit's crash itself, not by an answer of the app's. */
export const isCrash = error => CRASH_SIGN.test(error.message);

/** Whether the page has shown a sure sign of a crash of WebKit so far; a new try of a test has a new page. */
export const crashSeen = page => seen.get(page)?.crashed === true;

/**
 * Waits until the page's own guard (sw-guard.js) has decided about its worker, and for the reload that may follow. A page
 * can keep its controller although the worker behind it is gone; the guard notices after about 8 s and reloads, which
 * would destroy whatever the test does by then. The log says whether WebKit showed a sign of a crash: a reload without one
 * may be the app's fault, and flaky-report.mjs warns of it.
 */
async function guardDecided(page) {
    const reloaded = page.waitForEvent('load', { timeout: 30000 }).catch(() => null);
    // The reload can come before the answer: then the question is lost with the page.
    const decision = await page.evaluate(() => window.bwSwGuard?.first).catch(e => {
        if (/context was destroyed|navigation/i.test(e.message)) {
            return 'reloading';
        }
        throw e;
    });
    if (decision === 'reloading') {
        await reloaded;
    } else if (decision === 'lost') {
        // It reloads a tab once in five minutes only.
        console.log(`[worker lost] the page's guard may not reload again, reloading here: ${page.url()}`);
        await page.reload();
    }
    // The guard's own note of its last reload, so one that came earlier is reported too.
    const reload = await page.evaluate(() => sessionStorage.getItem('bw-sw-guard-reload'));
    const notes = seen.get(page);
    if (reload && notes && reload !== notes.reload) {
        notes.reload = reload;
        console.log(`[guard reload] ${notes.hinted ? 'after a crash of WebKit' : 'no crash sign'}: ${page.url()}`);
    }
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
 * reloads, and `reloadIfLost: false` keeps WebKit from it too, for the test that proves the first install. Where a
 * reload is allowed, the page's own guard is awaited as well (`guardDecided`).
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
    if (reloadIfLost) {
        await guardDecided(page);
        await expect.poll(isControlled, { message: 'the page is controlled after its guard decided', timeout: 10000 }).toBe(true);
    }
}

/** Installs the worker and leaves the page controlled from its first request. */
export async function installWorker(page, url = '/') {
    await page.goto(url);
    await controlled(page);
    await page.reload();
    await controlled(page);
}
