// A page whose worker goes silent in the middle of its life (item 84): worker-watch.js with the real guard and the real
// asset cache. A slow worker is asked again and the page fills; a lost one makes the page reload while nobody uses it.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { KIOSK } from './fixtures/page-sandbox.mjs';
import { W1, W2, memberPage } from './fixtures/asset-pages.mjs';

const EVER = 1e9;
const MINUTE = 60 * 1000;
const asks = page => page.posted.filter(m => m.type === 'sw-info').length;
const watch = page => page.win.bwWorkerWatch;
const unusedFor = (page, ms) => { watch(page).state().usedAt = Date.now() - ms; };
const pauses = page => page.timers.filter(t => !t.done && watch(page).PAUSES_MS.includes(t.ms)).map(t => t.ms);

async function open(more = {}) {
    const page = memberPage({ user: 'alice', watch: true, ...more });
    page.worker.slowMs = more.slowMs;
    page.win.routes['/alive'] = () => new Response('{}', { status: more.serverDown ? 503 : 200 });
    const connection = { say: () => undefined };
    page.win.blocwerkConnection = { subscribe: fn => { connection.say = fn; fn('connected'); } };
    page.win.document.documentElement = { setAttribute: () => undefined };
    watch(page).boot();
    if (more.beforeBoot) { more.beforeBoot(page); }
    await page.boot();
    page.connection = status => connection.say(status);
    page.dropped = async () => { connection.say('reconnecting'); connection.say('connected'); await page.settle(); await page.settle(); };
    page.next = async () => { const t = page.timers.find(x => !x.done && watch(page).PAUSES_MS.includes(x.ms) && x === watch(page).state().timer); t.done = true; t.fn(); await page.settle(); await page.settle(); };
    return page;
}

// Open and healthy, then the worker is gone, nobody has touched the page for `quiet`, and the connection comes back.
async function lost(more = {}, quiet = 3 * MINUTE) {
    const page = await open(more);
    page.worker.silentFor = EVER;
    unusedFor(page, quiet);
    if (more.before) { await more.before(page); }
    await page.dropped();
    return page;
}

test('a worker that misses the first question is asked again: the page fills, and the asking ends', async () => {
    const page = await open({ swSilentFor: 1 });
    await page.settle();
    assert.equal(page.cache.state().capable, true);
    assert.ok(page.assetFetches().length > 0, 'the fill ran');
    assert.ok(page.events.includes('bw:worker-answers'), 'the precache hears of it');
    assert.equal(watch(page).state().suspected, false);
    assert.equal(watch(page).state().timer, null);
    assert.equal(page.reloads.length, 0);
});

test('a healthy page asks as often as without the watch, and once more for each connection that came back', async () => {
    const without = memberPage({ user: 'alice' });
    await without.boot();
    const page = await open();
    assert.equal(asks(page), asks(without));
    const filled = page.assetFetches().length;
    await page.dropped();
    assert.equal(asks(page), asks(without) + 1);
    assert.equal(page.assetFetches().length, filled, 'and nothing is filled again');
    assert.ok(!page.events.includes('bw:worker-answers'));
});

test('a lost worker: the page reloads once nobody has used it for 2 minutes', async () => {
    assert.equal((await lost()).reloads.length, 1);
    const page = await lost({}, MINUTE);
    assert.equal(page.reloads.length, 0, 'touched a minute ago');
    assert.deepEqual(pauses(page), [30000]);
    unusedFor(page, 3 * MINUTE);
    await page.next();
    assert.equal(page.reloads.length, 1);
});

test('while it may not reload it asks after 30 s, 1, 2, 4, 8, then every 15 minutes, one timer at a time', async () => {
    const page = await lost({}, 0);
    const seen = [];
    for (let i = 0; i < 7; i++) {
        const own = page.timers.filter(t => !t.done && t.fn.toString().includes('ask()'));
        assert.equal(own.length, 1);
        seen.push(own[0].ms / MINUTE);
        watch(page).state().usedAt = Date.now();
        await page.next();
    }
    assert.deepEqual(seen, [0.5, 1, 2, 4, 8, 15, 15]);
    assert.equal(page.reloads.length, 0);
});

test('at most 3 reloads in a row without an answer, and an answer sets the count back', async () => {
    const page = await lost({ before: p => p.session.set('bw-sw-guard-reloads', '3') });
    assert.equal(page.reloads.length, 0);
    page.worker.silentFor = 0;
    await page.next();
    assert.equal(page.session.get('bw-sw-guard-reloads'), '0');
    const second = await lost({ before: p => p.session.set('bw-sw-guard-reloads', '2') });
    assert.equal(second.reloads.length, 1);
    assert.equal(second.session.get('bw-sw-guard-reloads'), '3');
});

test('no reload during an upload, a video, an open sheet, a full-screen view, or after a picked file or typed text; it comes after', async () => {
    const cases = {
        upload: [p => { p.win.bwEditGuard = { isEditing: () => true }; }, p => { p.win.bwEditGuard = { isEditing: () => false }; }],
        video: [p => { p.win.document.querySelectorAll = () => [{ paused: false, ended: false }]; }, p => { p.win.document.querySelectorAll = () => [{ paused: true, ended: false }]; }],
        'an open sheet': [p => { p.win.document.querySelector = s => (s.includes('[aria-modal="true"]') ? {} : null); }, p => { p.win.document.querySelector = () => null; }],
        'photos on their way': [p => { p.win.document.querySelector = s => (s.includes('[data-bw-sending]') ? {} : null); }, p => { p.win.document.querySelector = () => null; }],
        'full screen': [p => { p.win.bwStage = { isOpen: () => true }; }, p => { p.win.bwStage = { isOpen: () => false }; }],
        'a picked file': [p => { p.docEvent('change', { target: { type: 'file', value: 'C:\\fakepath\\wall.jpg' } }); unusedFor(p, 5 * MINUTE); }, p => { watch(p).state().keepUntil = Date.now() - 1; }],
        'typed text': [p => { p.docEvent('input', { target: { type: 'text', value: 'a comment' } }); unusedFor(p, 5 * MINUTE); }, p => { watch(p).state().keepUntil = Date.now() - 1; }],
    };
    for (const [name, [begin, finish]] of Object.entries(cases)) {
        const page = await lost({ before: begin });
        assert.equal(page.reloads.length, 0, name);
        finish(page);
        await page.next();
        assert.equal(page.reloads.length, 1, `${name}: over`);
    }
});

test('the page scrolling itself is nobody using it; a touch, the wheel, a key or the pointer is', async () => {
    assert.equal((await lost({ before: p => p.docEvent('scroll') })).reloads.length, 1);
    for (const use of ['pointerdown', 'pointermove', 'touchstart', 'touchmove', 'wheel', 'keydown']) {
        assert.equal((await lost({ before: p => p.docEvent(use) })).reloads.length, 0, use);
    }
});

test('somebody who touches the page while the server is asked keeps it', async () => {
    const page = await open();
    page.worker.silentFor = EVER;
    unusedFor(page, 3 * MINUTE);
    page.win.routes['/alive'] = () => { page.docEvent('pointerdown'); return new Response('{}'); };
    await page.dropped();
    assert.equal(page.reloads.length, 0);
});

test('a wall tablet: 10 minutes, 2 when it rests, never while somebody is signed in', async () => {
    const tablet = (more, quiet) => lost({ label: KIOSK, user: '', kioskKey: 'key-1', path: `/walls/${W2}`, ...more }, quiet);
    assert.equal((await tablet({}, 3 * MINUTE)).reloads.length, 1, 'it rests');
    assert.equal((await tablet({}, MINUTE)).reloads.length, 0, 'the list on it is read');
    const boulder = { path: `/walls/${W2}/boulders/${W1}` };
    assert.equal((await tablet(boulder, 5 * MINUTE)).reloads.length, 0, 'a boulder is read from the wall');
    assert.equal((await tablet(boulder, 11 * MINUTE)).reloads.length, 1);
    const signedIn = { user: 'alice', before: p => { p.win.document.getElementById = id => (id === 'bw-kiosk-release' ? {} : null); } };
    assert.equal((await tablet(signedIn, 25 * MINUTE)).reloads.length, 0, 'kiosk-idle.js releases them');
});

test('back in view after 10 s it asks at once, and does not reload under a finger', async () => {
    const page = await lost({}, 0);
    const before = asks(page);
    unusedFor(page, 5 * MINUTE);
    page.docEvent('visibilitychange');
    await page.settle(); await page.settle();
    assert.ok(asks(page) > before);
    assert.equal(page.reloads.length, 0);
});

test('the guard\'s own check needs no unused page, also when it joins one of the watch\'s', async () => {
    const page = await lost({}, 0);
    const joined = page.win.bwSwGuard.check(() => false);
    assert.equal(await page.win.bwSwGuard.check(), 'reloading');
    assert.equal(await joined, 'reloading');
    assert.equal(page.reloads.length, 1);
});

test('5 unsure runs, then the worker answers: the page fills again; not when it was locked in between', async () => {
    for (const locked of [false, true]) {
        const page = await lost({}, 0);
        const s = page.cache.state();
        s.gaveUp = true;
        const before = page.assetFetches().length;
        s.env.ledger.assetsOf = async () => []; // everything is missing again
        if (locked) { s.stopped = true; s.active = 'none'; }
        page.worker.silentFor = 0;
        await page.next();
        await page.cache.filled();
        assert.equal(page.assetFetches().length > before, !locked, `locked: ${locked}`);
        assert.equal(s.gaveUp, locked);
        assert.equal(watch(page).state().timer, null);
        assert.equal(page.reloads.length, 0);
    }
});

test('a worker that answers but never confirms does not get the page to download again and again', async () => {
    const page = await open();
    page.cache.state().gaveUp = true;
    watch(page).suspect('fill');
    await page.settle(); await page.settle();
    assert.equal(page.cache.state().gaveUp, true);
});

// Everything is missing again, and the wall changed: a fill begins.
function refill(page) {
    const before = page.assetFetches().length;
    page.cache.state().env.ledger.assetsOf = async () => [];
    page.cache.manifestChanged(W1);
    return () => page.assetFetches().length - before;
}

test('a slow worker gets its fill: one that always needs 2 s, and one that has to start after a rest', async () => {
    for (const always of [true, false]) {
        const page = await open();
        const controller = page.win.navigator.serviceWorker.controller;
        const plain = controller.postMessage;
        let asked = 0;
        controller.postMessage = (message, ports) => {
            page.worker.slowMs = always || asked === 0 ? 2000 : 0;
            asked++;
            plain(message, ports);
        };
        const downloads = refill(page);
        for (let i = 0; i < 5; i++) { await page.settle(); }
        assert.ok(downloads() > 0, `always: ${always}`);
        assert.equal(page.cache.state().unsureRuns || 0, 0);
        assert.equal(watch(page).state().suspected, false);
    }
});

test('a page whose worker always needs 2 s fills from its start', async () => {
    const page = await open({ slowMs: 2000 });
    for (let i = 0; i < 5; i++) { await page.settle(); }
    assert.ok(page.assetFetches().length > 0);
    assert.equal(page.cache.state().capable, true);
});

test('a worker that misses the fill\'s question and answers the guard\'s second: 5 unsure runs, then the page gives up, and nobody asks any more', async () => {
    const page = await open();
    page.worker.silentFor = 2;
    const downloads = refill(page);
    for (let run = 1; run <= 5; run++) {
        for (let i = 0; i < 4; i++) { await page.settle(); }
        assert.equal(page.cache.state().unsureRuns, run);
        const retry = page.cache.state().retry;
        assert.equal(watch(page).state().suspected, false, 'the guard got its answer');
        if (run < 5) { page.worker.silentFor = 2; retry.done = true; retry.fn(); }
    }
    assert.equal(page.cache.state().gaveUp, true);
    assert.equal(downloads(), 0);
    assert.ok(!page.events.includes('bw:worker-answers'));
    const before = asks(page);
    for (let i = 0; i < 8; i++) { await page.settle(); }
    assert.equal(asks(page), before);
});

test('the same from the start of the page: its own question counts once', async () => {
    const page = await open();
    page.worker.slowMs = 2000;
    for (let i = 0; i < 3; i++) {
        watch(page).suspect('start', true);
        for (let j = 0; j < 4; j++) { await page.settle(); }
    }
    assert.equal(page.events.filter(e => e === 'bw:worker-answers').length, 1);
});

test('locked while the question is on its way: the answer is dropped, and no reload', async () => {
    for (const silentFor of [0, EVER]) {
        const page = await lost({}, 0);
        unusedFor(page, 5 * MINUTE);
        page.worker.silentFor = silentFor;
        const s = page.cache.state();
        s.capable = false;
        const timer = watch(page).state().timer;
        timer.done = true;
        timer.fn();
        s.stopped = true;
        s.active = 'none';
        await page.settle(); await page.settle();
        assert.equal(s.capable, false);
        assert.equal(page.reloads.length, 0);
    }
});

test('a capable page whose worker is silent downloads nothing', async () => {
    const page = await open({ swSilentFor: 0 });
    page.worker.silentFor = EVER;
    const before = page.assetFetches().length;
    page.cache.state().env.ledger.assetsOf = async () => [];
    await page.cache.manifestChanged(W1);
    await page.settle(); await page.settle();
    assert.equal(page.assetFetches().length, before);
    assert.equal(watch(page).state().suspected, true);
});

test('no controller, no label, an unreachable server: left alone', async () => {
    const none = await open({ swReply: null });
    await none.dropped();
    assert.equal(watch(none).state().suspected, false);
    const out = await open({ label: 'none' });
    out.worker.silentFor = EVER;
    unusedFor(out, 5 * MINUTE);
    await out.dropped();
    assert.equal(out.reloads.length, 0);
    assert.equal((await lost({ serverDown: true })).reloads.length, 0);
});

test('several signs at once: one question, one timer', async () => {
    const page = await lost({}, 0);
    const timers = () => page.timers.filter(t => !t.done && t.fn.toString().includes('ask()')).length;
    const before = asks(page);
    page.winEvent('online');
    watch(page).suspect('fill');
    watch(page).suspect('storage');
    await page.settle(); await page.settle();
    assert.equal(asks(page), before + 2, 'the guard asks twice in one check');
    assert.equal(timers(), 1);
});

test('a page that gave up does not fill until the worker answers', async () => {
    const page = await open();
    page.cache.state().gaveUp = true;
    page.cache.state().env.ledger.assetsOf = async () => [];
    const before = page.assetFetches().length;
    await page.cache.manifestChanged(W1);
    await page.settle();
    assert.equal(page.assetFetches().length, before);
});

test('storage that fails is a sign too', async () => {
    const page = await open({ degraded: true });
    assert.equal(watch(page).state().reason, 'storage');
    assert.equal(watch(page).state().suspected, false, 'its worker answered');
});

// On a first visit the page asks before there is a worker. It takes the page over during the start, or after it.
for (const during of [true, false]) {
    test(`a first visit is no silent worker: nothing is downloaded, also not after an outage (worker comes ${during ? 'during' : 'after'} the start)`, async () => {
        const page = await open({
            swLater: true,
            beforeBoot: p => {
                const plain = p.win.fetch;
                p.win.fetch = (url, init) => {
                    if (during && String(url).includes('cache-summary')) { p.takeOver(); }
                    return plain(url, init);
                };
            },
        });
        if (!during) { page.takeOver(); }
        for (let i = 0; i < 4; i++) { await page.settle(); }
        assert.ok(page.win.navigator.serviceWorker.controller, 'the worker is there');
        assert.equal(page.assetFetches().length, 0);
        assert.ok(!page.events.includes('bw:worker-answers'));
        await page.dropped();
        for (let i = 0; i < 4; i++) { await page.settle(); }
        assert.equal(page.assetFetches().length, 0, 'after an outage');
    });
}

test('an outage asks nothing while it lasts, and a fill after the healing does not announce the walls again', async () => {
    const page = await open();
    const shown = [];
    page.win.bwStatus = { show: kind => { shown.push(kind); return true; } };
    await page.win.bwAssetReport.readiness.check();
    assert.deepEqual(shown, ['offline-ready']);

    const before = asks(page);
    page.worker.silentFor = EVER;
    unusedFor(page, 0);
    page.connection('reconnecting');
    await page.settle(); await page.settle();
    assert.equal(asks(page), before);
    assert.equal(watch(page).state().timer, null);

    page.connection('connected');
    await page.settle(); await page.settle();
    page.worker.silentFor = 0;
    const downloads = refill(page);
    await page.next();
    await page.cache.filled();
    assert.ok(downloads() > 0, 'it healed and filled');
    await page.win.bwAssetReport.readiness.check();
    assert.deepEqual(shown, ['offline-ready']);
});
