/*
 * Shared fixtures for the browser tests. Every test gets a fresh browser context (its own Cache Storage, IndexedDB,
 * service worker and cookies); these helpers sign in, wait for the worker, and read the device's caches and the
 * proxy's request log.
 *
 * WebKit runs in a PERSISTENT context (a fresh profile directory per test), as a Safari tab does. In Playwright's
 * ephemeral WebKit contexts, Cache Storage entries written while the origin has no service worker registration are
 * dropped on the next navigation (cache names survive, entries do not), which a real profile does not do.
 */
import { test as base, expect, devices } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import { outDir, stateFile } from './environment.mjs';
import { watchForCrash } from './worker.mjs';
import { gotoAgainAfterCrash } from './goto-again.mjs';

export { expect };

// The shell cache's name, read from the worker itself so a bump is made in one place.
export const SHELL_CACHE = /const CACHE = '([^']+)'/.exec(
    fs.readFileSync(new URL('../../../src/Blocwerk.Web/wwwroot/js/service-worker.js', import.meta.url), 'utf8'))[1];

function readState() {
    return JSON.parse(fs.readFileSync(stateFile, 'utf8'));
}

/** The test proxy's control API (proxy.mjs) on its own port, called from the test process. */
function proxyClient(controlURL) {
    const call = async (path, init) => {
        const response = await fetch(controlURL + path, init);
        return response.status === 204 ? null : response.json();
    };
    return {
        mark: async () => (await call('/__pw/mark')).seq,
        log: since => call(`/__pw/log?since=${since || 0}`),
        faults: rules => call('/__pw/faults', { method: 'POST', body: JSON.stringify(rules || []) }),
        /** What follows comes from another client address. */
        person: () => call('/__pw/person', { method: 'POST' }),
        /** The server down: open connections closed, connects refused, until the next `faults`. */
        unreachable: () => call('/__pw/unreachable', { method: 'POST' }),
        /** How many requests for `path` (no query) reached the app since `since`. */
        hits: async (since, path) => (await call(`/__pw/log?since=${since || 0}`))
            .filter(e => !e.fault && e.url.split('?')[0] === path).length
    };
}

export const test = base.extend({
    world: async ({}, use) => { await use(readState().world); },
    baseURL: async ({}, use) => { await use(readState().baseURL); },
    server: async ({}, use) => {
        const proxy = proxyClient(readState().controlURL);
        await proxy.faults([]);
        await use(proxy);
        await proxy.faults([]);
    },
    // A device descriptor name (`devices['iPhone 15']`) for the phone layout tests; null is the desktop browser.
    phone: [null, { option: true }],
    context: async ({ browser, browserName, playwright, baseURL, serviceWorkers, javaScriptEnabled, phone, viewport, hasTouch }, use, testInfo) => {
        // What a spec asks for with test.use wins over the device's entry, which has both. Not asked for, they are the project's.
        const asked = Object.fromEntries(Object.entries({ viewport, hasTouch })
            .filter(([name, value]) => JSON.stringify(value) !== JSON.stringify(testInfo.project.use[name])));
        const options = { baseURL, serviceWorkers, javaScriptEnabled, ...asked };
        await proxyClient(readState().controlURL).person();
        await proxyClient(readState().officialControlURL).person();
        const device = name => {
            const { defaultBrowserType, ...descriptor } = devices[phone || name];
            return descriptor;
        };
        let context;
        let profile = null;
        if (browserName === 'webkit') {
            const safari = device('Desktop Safari');
            fs.mkdirSync(path.join(outDir, 'profiles'), { recursive: true });
            profile = fs.mkdtempSync(path.join(outDir, 'profiles', 'webkit-'));
            context = await playwright.webkit.launchPersistentContext(profile, { ...safari, ...options });
        } else {
            const chrome = device('Desktop Chrome');
            context = await browser.newContext({ ...chrome, ...options });
        }
        // Every page of the test, also one it opens itself.
        context.pages().forEach(page => gotoAgainAfterCrash(page, browserName));
        context.on('page', page => gotoAgainAfterCrash(page, browserName));
        await context.tracing.start({ screenshots: true, snapshots: true });
        await use(context);
        const failed = testInfo.status !== testInfo.expectedStatus;
        await context.tracing.stop(failed ? { path: testInfo.outputPath('trace.zip') } : undefined);
        await context.close();
        if (profile) {
            fs.rmSync(profile, { recursive: true, force: true });
        }
    },
    // `true` keeps the 2.7 page modules from booting (window.__bwAssetCacheManual), so a test sees the worker alone.
    workerOnly: [false, { option: true }],
    page: async ({ page, workerOnly }, use) => {
        if (workerOnly) {
            await page.addInitScript(() => { window.__bwAssetCacheManual = true; });
        }
        await page.addInitScript(recordDisconnectBeacons);
        watchForCrash(page);
        await use(page);
    }
});

const BEACONS_KEY = '__bwDisconnectBeacons';

/**
 * Keeps the circuit id of every disconnect beacon Blazor sends on pagehide, in the origin's localStorage, so the
 * harness can send it again (`leaveEditors`). Chromium sometimes loses that beacon on a page the service worker
 * controls (sendBeacon returns true, nothing reaches the server), and the circuit then keeps its edit lease until its
 * retention ends.
 */
function recordDisconnectBeacons() {
    const send = navigator.sendBeacon.bind(navigator);
    navigator.sendBeacon = (url, data) => {
        if (String(url).endsWith('_blazor/disconnect') && data instanceof FormData && data.get('circuitId')) {
            try {
                const ids = JSON.parse(localStorage.getItem('__bwDisconnectBeacons') || '[]');
                localStorage.setItem('__bwDisconnectBeacons', JSON.stringify([...ids, String(data.get('circuitId'))]));
            } catch {
                // No storage (an opaque origin): nothing to send again later.
            }
        }
        return send(url, data);
    };
}

/** Sends every recorded disconnect beacon again; the server ignores one for a circuit that is already gone. */
async function resendDisconnectBeacons(page) {
    const ids = await page.evaluate(key => JSON.parse(localStorage.getItem(key) || '[]'), BEACONS_KEY).catch(() => []);
    for (const circuitId of ids) {
        await page.request.post('/_blazor/disconnect', { form: { circuitId } });
    }
}

export const assetPath = (wallId, sha, width) => `/api/walls/${wallId}/a/${sha}` + (width ? `/${width}` : '');

/**
 * Signs out by navigating to /account/logout, as a sign-out the page modules never see: signed in, that page asks
 * first (sign-out is a form POST, so a third-party link cannot end a session), and its own button posts it.
 */
export async function signOutByNavigation(page) {
    await page.goto('/account/logout');
    const confirm = page.locator('#confirm-sign-out');
    if (await confirm.count()) {
        await Promise.all([page.waitForURL(url => new URL(url).pathname !== '/account/logout'), confirm.click()]);
    }
}

/**
 * Leaves the page in its circuit (an in-app navigation), which disposes the editor and releases its edit lease at once.
 * A full page load (`page.goto`) releases it too, as long as the page fires pagehide: Blazor's disconnect beacon then
 * terminates the circuit (edit-leave.spec.mjs). A page whose disconnect never reaches the server (killed, crashed,
 * offline) leaves its lease until the circuit's retention runs out (about 13 minutes); leaving in the circuit does not
 * depend on that beacon.
 * The evaluate may fail on a page with no Blazor or one already closing; that is not a leak, and `leaveEditors` is the
 * loud check: it fails unless the gate is idle afterwards.
 */
export async function leaveCircuit(page) {
    await page.evaluate(() => window.Blazor && window.Blazor.navigateTo('/walls')).catch(() => undefined);
}

/**
 * For a spec that opens an editor (the wall editor, a boulder's create or revise page): leaves it and waits until the
 * deploy gate reports idle, so a lease left behind does not fail the next spec that waits for an idle gate. Use as
 * `test.afterEach(({ page }) => leaveEditors(page))`. A page left by a full page load whose disconnect beacon was lost
 * still holds its lease; the beacons are sent again here, so that leak ends with its own spec.
 */
export async function leaveEditors(page) {
    await leaveCircuit(page);
    await resendDisconnectBeacons(page);
    await expect.poll(async () => {
        // The wall editor asks first when it has unsaved changes.
        await page.evaluate(() => document.querySelector('[data-leave-anyway]')?.click()).catch(() => undefined);
        const ready = await page.request.get('/health/ready-to-deploy');
        return `${ready.status()} ${(await ready.text()).trim()}`;
    }, { timeout: 15000 }).toBe('200 idle');
}

export async function signIn(page, user, returnUrl = '/') {
    await page.goto(`/dev/login?userId=${user.id}&returnUrl=${encodeURIComponent(returnUrl)}`);
    if (!returnUrl.startsWith('/__pw/')) {
        await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', /^u-/);
    }
}

/**
 * Clicks `target` until `done` holds. A click on a prerendered page before its circuit is interactive does nothing, and
 * Blazor has no public signal for "this page is interactive now" (its first render batch), so the click is repeated
 * until its effect shows. `done` is an async check that throws while the effect is missing (an `expect` with a short
 * timeout). A toggle is only clicked while `done` still fails, so a late first click is never undone by a second.
 * @param {import('@playwright/test').Locator} target what to click
 * @param {() => Promise<unknown>} done throws until the click took effect
 */
export async function clickUntil(target, done, { timeout = 30000 } = {}) {
    await expect(async () => {
        try {
            await done();
            return;
        } catch {
            if (await target.isVisible() && await target.isEnabled()) {
                await target.click({ timeout: 2000 });
            }
        }
        await done();
    }).toPass({ timeout, intervals: [250, 500, 1000] });
}

/**
 * Waits until what was just changed is saved: `control` (when given) is enabled again (a control that disables itself
 * while it saves, e.g. the hold types) and the offline queue, through which the marks, ticks and ratings go, has
 * nothing left to send. A reload or the next click before that can lose the change.
 */
export async function saved(page, control) {
    if (control) {
        await expect(control).toBeEnabled();
    }
    await expect.poll(() => page.evaluate(async () => {
        const queue = window.blocwerkOfflineQueue;
        return !queue || ((await queue.pending()).length === 0 && !queue.state().flushing);
    }), { timeout: 15000 }).toBe(true);
}

export { controlled, installWorker } from './worker.mjs';

export function partitionOf(page) {
    return page.evaluate(async () => (await (await fetch('/api/me/cache-partition', { cache: 'no-store' })).json()).partition);
}

export function cacheNames(page) {
    return page.evaluate(() => caches.keys());
}

/** The names of a partition's bw-a1 caches (of every partition without a label). Opens none, so it can be asked while a clear runs. */
export const assetCacheNames = async (page, label = '') => (await cacheNames(page)).filter(n => n.startsWith(label ? `bw-a1-${label}-` : 'bw-a1-'));

/**
 * The `/__bw/` keys (`{sha}[/{width}]`) of every bw-a1 cache, by cache name. It opens each one, and opening a cache that was
 * deleted a moment ago makes it again, empty: whether a cache is gone is a question for assetCacheNames.
 */
export function assetKeys(page) {
    return page.evaluate(async () => {
        const out = {};
        for (const name of (await caches.keys()).filter(n => n.startsWith('bw-a1-'))) {
            const requests = await (await caches.open(name)).keys();
            out[name] = requests.map(r => new URL(r.url).pathname.replace(/^\/__bw\//, '')).sort();
        }
        return out;
    });
}

export const allKeys = byCache => Object.values(byCache).flat();

/** A fetch from the page (so through its worker); never throws, a network failure is status 0. */
export function pageFetch(page, url, init) {
    return page.evaluate(async ([u, i]) => {
        try {
            const r = await fetch(u, i || {});
            const body = await r.arrayBuffer();
            return {
                status: r.status, bytes: body.byteLength, type: r.headers.get('content-type'),
                cacheControl: r.headers.get('cache-control'), etag: r.headers.get('etag')
            };
        } catch (e) {
            return { status: 0, error: String(e) };
        }
    }, [url, init || null]);
}

/** True when this build ships the 2.7 page modules (asset-cache.js). Tests of 2.7 skip without them. */
export function hasPageModules(page) {
    return page.evaluate(() => !!(window.bwAssetCache && window.bwAssetLedger));
}

/** Waits for the 2.7 start (wipe decision, manifests) and the background fill it started. */
export async function settled(page) {
    const waited = await page.evaluate(async () => {
        await window.bwAssetCache.ready;
        // Storage the browser lost for a moment (WebKit does): the page tries again after 3 and 15 s (asset-retry.js).
        const lost = () => window.bwAssetCache.state().env?.ledger.degraded && !window.bwAssetLedger.upgradePending();
        const from = Date.now();
        const hadLost = lost();
        while (lost() && Date.now() < from + 20000) {
            await new Promise(resolve => setTimeout(resolve, 100));
        }
        await window.bwAssetCache.ready;
        await window.bwAssetCache.filled();
        return hadLost ? Date.now() - from : null;
    });
    if (waited !== null) {
        console.log(`[storage lost] the page waited ${waited} ms for its offline copy: ${page.url()}`);
    }
}

/** Waits until the worker has the page's label from the server: without it the offline client shows nobody's copy (asset-mirror.js). */
export async function workerKnows(page) {
    const label = await partitionOf(page);
    await expect.poll(() => page.evaluate(async () => {
        const hit = await caches.match('/__bw/partition', { cacheName: 'bw-sw-state' });
        return hit ? hit.text() : null;
    }), { message: 'the worker has the page\'s label' }).toBe(label);
}

export function ledger(page, partition) {
    return page.evaluate(async p => {
        const l = await window.bwAssetLedger.open();
        return { kind: l.kind, meta: await l.getMeta(), walls: await l.wallsOf(p), assets: await l.assetsOf(p) };
    }, partition);
}
