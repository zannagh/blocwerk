// An upload under way holds back the page's own reload after a deploy (edit-guard.js hold(), maintenance.js): the reload
// comes once the upload is done or has failed. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const script = name => readFileSync(new URL(`../../src/Blocwerk.Web/wwwroot/js/${name}`, import.meta.url), 'utf8');
const turns = async () => { for (let i = 0; i < 20; i++) { await new Promise(resolve => setImmediate(resolve)); } };

/** A page with the real scripts; `tick(ms)` runs its clock, `server.instanceId` is the server that answers /alive. */
async function page(files) {
    const server = { instanceId: 'old' };
    const it = { reloads: 0, sent: [], circuit: () => Promise.resolve(), server };
    let clock = 0;
    let timers = [];
    class Xhr {
        constructor() { this.upload = {}; it.sent.push(this); }
        open() { }
        setRequestHeader() { }
        send() { }
        // How a request ends: its own event, then loadend, as a browser does.
        end(how, status = 200) {
            Object.assign(this, { status, responseText: '{}' });
            if (this[`on${how}`]) { this[`on${how}`](); }
            if (this.onloadend) { this.onloadend(); }
        }
    }
    const input = { files, value: 'x' };
    const sandbox = {
        console, Promise, Math, JSON, Number, Array, Infinity, isFinite, parseInt, performance: { now: () => clock },
        Date: { now: () => clock },
        XMLHttpRequest: Xhr,
        FormData: class { append() { } },
        URL: { createObjectURL: () => 'blob:x', revokeObjectURL: () => undefined },
        setTimeout: (fn, ms) => { const t = { fn, at: clock + (ms || 0) }; timers.push(t); return t; },
        clearTimeout: t => { timers = timers.filter(other => other !== t); },
        fetch: async () => ({ ok: true, json: async () => ({ instanceId: server.instanceId }) }),
        sessionStorage: { getItem: () => null, setItem: () => undefined, removeItem: () => undefined },
        location: { reload: () => { it.reloads++; } },
        document: {
            visibilityState: 'visible', activeElement: null, addEventListener: () => undefined, getElementById: () => input,
            // The poster frame: a video that cannot be decoded.
            createElement: () => ({ addEventListener: (type, fn) => { if (type === 'error') { setImmediate(fn); } }, removeAttribute: () => undefined, load: () => undefined })
        }
    };
    sandbox.window = sandbox;
    const context = vm.createContext(sandbox);
    for (const name of ['edit-guard.js', 'maintenance.js', 'beta-video.js', 'capture-video.js', 'refresh-upload.js']) {
        vm.runInContext(script(name), context, { filename: name });
    }
    it.win = sandbox;
    it.tick = async ms => {
        const until = clock + ms;
        for (;;) {
            await turns();
            const next = timers.filter(t => t.at <= until).sort((a, b) => a.at - b.at)[0];
            if (!next) { break; }
            timers = timers.filter(t => t !== next);
            clock = Math.max(clock, next.at);
            next.fn();
        }
        clock = until;
        await turns();
    };
    await it.tick(1000);
    return it;
}

const clip = name => ({ name, size: 100, type: 'video/mp4' });
const circuit = it => ({ invokeMethodAsync: () => it.circuit() });
const MINUTE = 60 * 1000;
const uploads = {
    'a beta video': it => it.win.blocwerkBetaVideo.upload('id', '/up', circuit(it), 480),
    'a scan video': it => it.win.bwCaptureVideo.upload('id', '/up', circuit(it)),
    'the files of a wall update': it => it.win.bwRefreshUpload.upload('id', '/up', circuit(it), 10, 10, null)
};

test('without an upload the page reloads after a deploy', async () => {
    const it = await page([]);
    it.server.instanceId = 'new';
    await it.tick(2 * MINUTE);
    assert.equal(it.reloads, 1);
});

for (const [what, start] of Object.entries(uploads)) {
    for (const [end, status] of [['load', 200], ['load', 500], ['error', 0], ['timeout', 0], ['abort', 0]]) {
        test(`${what} under way, then a deploy: the reload waits, and comes after its ${end} (${status})`, async () => {
            const it = await page([clip('a.mp4')]);
            start(it);
            await it.tick(1000);
            assert.equal(it.sent.length, 1);

            it.server.instanceId = 'new';
            await it.tick(10 * MINUTE);
            assert.equal(it.reloads, 0, 'the upload goes on');

            it.sent[0].end(end, status);
            await it.tick(2 * MINUTE);
            assert.equal(it.reloads, 1);
        });
    }
}

test('between two files of a wall update nothing reloads either', async () => {
    const it = await page(['a', 'b', 'c', 'd'].map(name => clip(`${name}.mp4`)));
    uploads['the files of a wall update'](it);
    await it.tick(1000);
    assert.equal(it.sent.length, 3, 'three at a time');
    let held = true;
    it.circuit = () => { held &&= it.win.bwEditGuard.isEditing(); return Promise.resolve(); };
    it.sent.forEach(xhr => xhr.end('load'));
    await turns();
    assert.deepEqual([it.sent.length, held], [4, true], 'the fourth has begun');
    await it.tick(10 * 1000);
    assert.equal(it.win.bwEditGuard.isEditing(), true);
});

test('a circuit that never answers again does not hold the page for good', async () => {
    const it = await page([clip('a.mp4')]);
    it.circuit = () => new Promise(() => undefined);
    uploads['the files of a wall update'](it);
    await it.tick(1000);
    it.sent[0].end('load');
    it.server.instanceId = 'new';
    await it.tick(2 * MINUTE);
    assert.equal(it.reloads, 1);
});

test('nothing picked: nothing is held', async () => {
    for (const start of Object.values(uploads)) {
        const it = await page([]);
        await start(it);
        assert.equal(it.win.bwEditGuard.isEditing(), false);
    }
});
