// The worker installs, activates and claims the page; activate deletes only what is the shell's to delete (§6.7).
import { test, expect, controlled, installWorker, cacheNames, SHELL_CACHE } from '../harness/fixtures.mjs';

test.use({ workerOnly: true });

test('the worker installs, activates, claims the page and reports the current shell cache', async ({ page }) => {
    await page.goto('/');
    // The one test of a first visit as it is: without the harness's reload, a fault there shows.
    await controlled(page, { reloadIfLost: false });

    const registration = await page.evaluate(async () => {
        const reg = await navigator.serviceWorker.getRegistration('/');
        return { scope: reg.scope, state: reg.active && reg.active.state, script: reg.active && reg.active.scriptURL };
    });
    expect(registration.state).toBe('activated');
    expect(new URL(registration.scope).pathname).toBe('/');
    expect(new URL(registration.script).pathname).toBe('/js/service-worker.js');

    const info = await page.evaluate(() => new Promise((resolve, reject) => {
        const channel = new MessageChannel();
        channel.port1.onmessage = e => resolve(e.data);
        navigator.serviceWorker.controller.postMessage({ proto: 1, type: 'sw-info' }, [channel.port2]);
        setTimeout(() => reject(new Error('no sw-info reply')), 5000);
    }));
    expect(info).toMatchObject({ proto: 1, type: 'sw-info', shell: SHELL_CACHE });

    await expect.poll(() => cacheNames(page)).toContain(SHELL_CACHE);
});

test('an unknown proto or type gets no reply and breaks nothing', async ({ page }) => {
    await page.goto('/');
    await controlled(page);
    const replies = await page.evaluate(() => new Promise(resolve => {
        const channel = new MessageChannel();
        const got = [];
        channel.port1.onmessage = e => got.push(e.data);
        navigator.serviceWorker.controller.postMessage({ proto: 2, type: 'sw-info' }, [channel.port2]);
        navigator.serviceWorker.controller.postMessage({ proto: 1, type: 'no-such-type' });
        setTimeout(() => resolve(got), 1000);
    }));
    expect(replies).toEqual([]);
});

test('activate keeps bw-a1-* and bw-sw-state, and deletes old shells, bw-a0-* and the probe ladder', async ({ page }) => {
    // A page the worker is not registered from, so the caches exist before the first install and activate.
    await page.goto('/__pw/blank');
    await page.evaluate(async () => {
        for (const name of ['bw-a1-u-aaaaaaaaaaaaaaaaaaaa-img', 'bw-a1-anon-3d', 'bw-sw-state', 'blocwerk-shell-v3',
            'bw-a0-u-old-img', 'bw-storage-probe-ladder', 'bw-storage-probe']) {
            await (await caches.open(name)).put(`/__bw/marker-${name}`, new Response(name));
        }
    });

    await page.goto('/');
    await controlled(page);

    await expect.poll(() => cacheNames(page)).toContain(SHELL_CACHE);
    const names = await cacheNames(page);
    expect(names).toEqual(expect.arrayContaining(['bw-a1-u-aaaaaaaaaaaaaaaaaaaa-img', 'bw-a1-anon-3d', 'bw-sw-state', 'bw-storage-probe']));
    expect(names).not.toContain('blocwerk-shell-v3');
    expect(names).not.toContain('bw-a0-u-old-img');
    expect(names).not.toContain('bw-storage-probe-ladder');

    // The kept caches keep their entries, not just their names.
    const kept = await page.evaluate(async () => {
        const hit = await caches.match('/__bw/marker-bw-a1-anon-3d', { cacheName: 'bw-a1-anon-3d' });
        return hit ? hit.text() : null;
    });
    expect(kept).toBe('bw-a1-anon-3d');
});

test('a font the shell holds is not asked of the server again', async ({ page, server }) => {
    const font = '/fonts/manrope-latin.woff2';
    const first = await server.mark();
    await installWorker(page);
    await expect.poll(() => page.evaluate(([path, cacheName]) => caches.match(path, { cacheName }).then(hit => !!hit), [font, SHELL_CACHE])).toBe(true);
    expect(await server.hits(first, font), 'the first load fetches it').toBeGreaterThan(0);

    const mark = await server.mark();
    await page.reload();
    await expect.poll(() => page.evaluate(() => [...document.fonts].some(f => f.family.includes('Manrope') && f.status === 'loaded'))).toBe(true);
    // `no-store` keeps the HTTP cache out of it: only the worker can answer without the server.
    expect(await page.evaluate(path => fetch(path, { cache: 'no-store' }).then(r => r.status), font)).toBe(200);
    expect(await server.hits(mark, font)).toBe(0);
});
