// leave-guard.js and second-entry.js: the question before unsaved hold changes are dropped never outlives the session it was
// asked in, and the second history entry behind it is never in anybody's way.
import { test, beforeEach } from 'node:test';
import assert from 'node:assert/strict';

const PAGE = 'https://host.example/walls/1';
const settle = () => new Promise(done => setTimeout(done, 5));

let status, up, asked, answer, confirmed, visited;
let entries = [{ url: PAGE }], at = 0;
const listeners = new Map();

const tell = (type, event) => {
    let stopped = false;
    const e = { ...event, preventDefault() {}, stopImmediatePropagation() { stopped = true; } };
    for (const listen of [...(listeners.get(type) ?? [])]) {
        listen(e);
    }

    return stopped;
};

globalThis.window = globalThis;
globalThis.addEventListener = (type, listen) => listeners.set(type, (listeners.get(type) ?? new Set()).add(listen));
globalThis.removeEventListener = (type, listen) => listeners.get(type)?.delete(listen);
globalThis.blocwerkConnection = { status: () => status, isUp: () => up };
globalThis.confirm = () => { confirmed++; return true; };
globalThis.location = { get href() { return entries[at].url; }, get pathname() { return new URL(entries[at].url).pathname; }, origin: 'https://host.example' };
globalThis.history = {
    get length() { return entries.length; },
    get state() { return entries[at].state; },
    replaceState(state) { entries[at] = { ...entries[at], state }; },
    pushState(state, _, url) { entries = [...entries.slice(0, at + 1), { state, url }]; at++; },
    go(by) {
        if (entries[at + by]) {
            at += by;
            setTimeout(() => tell('popstate', { state: entries[at].state }), 0);
        }
    },
    back() { this.go(-1); },
};

await import('../../src/Blocwerk.Web/wwwroot/js/second-entry.js');
const { hold, letGo } = await import('../../src/Blocwerk.Web/wwwroot/js/leave-guard.js');

const server = { invokeMethodAsync: () => { asked++; return new Promise((yes, no) => { answer = { yes, no }; }); } };
const press = async href => {
    const link = { href, isConnected: true, target: '', hasAttribute: () => false, closest: () => link, click: () => visited.push(href) };
    tell('click', { target: link, button: 0 });
    await settle();
};
const back = async () => { history.back(); await settle(); };
const guarded = () => (listeners.get('beforeunload')?.size ?? 0) > 0;

beforeEach(async () => {
    [status, up, asked, answer, confirmed, visited] = ['connected', true, 0, null, 0, []];
    tell('bw-circuit-closed', {});
    await letGo();
    [entries, at] = [[{ url: 'https://host.example/walls' }, { url: PAGE, state: { _index: 1 } }], 1];
});

test('a link asks, and goes once it is answered', async () => {
    await hold(server);
    await press('https://host.example/activity');
    assert.deepEqual([asked, visited], [1, []]);
    answer.yes(false);
    await settle();
    assert.deepEqual([visited, guarded(), entries.length], [[], true, 3]);
    await press('https://host.example/activity');
    answer.yes(true);
    await settle();
    assert.deepEqual([visited, guarded()], [['https://host.example/activity'], false]);
});

test('the session ends while the question is open: links go on working, and nothing asks about what is gone', async () => {
    await hold(server);
    await press('https://host.example/activity');
    tell('bw-circuit-closed', {});
    await settle();
    assert.deepEqual([visited, guarded()], [[], false]);
    answer.no(new Error('the circuit is gone'));
    await settle();
    assert.equal(confirmed, 0);
    assert.equal(tell('click', { target: { closest: () => ({ href: 'https://host.example/activity', hasAttribute: () => false }) } }), false);

    // The next editor asks again.
    await hold(server);
    await press('https://host.example/activity');
    assert.equal(asked, 2);
});

test('a session that is over is not asked, not even behind an open question', async () => {
    await hold(server);
    await press('https://host.example/activity');
    status = 'rejected';
    await press('https://host.example/other');
    assert.deepEqual([asked, visited], [1, ['https://host.example/other']]);

    tell('bw-circuit-closed', {});
    await settle();
    status = 'connected';
    await hold(server);
    await back();
    assert.equal(asked, 2);
    status = 'rejected';
    await back();
    assert.equal(location.href, 'https://host.example/walls');
});

test('back asks, twice is still one question, and it leads to the page before', async () => {
    await hold(server);
    await back();
    await back();
    assert.deepEqual([asked, location.href], [1, PAGE]);
    answer.yes(true);
    await settle();
    assert.equal(location.href, 'https://host.example/walls');
});

test('the first page of its tab: back stays there, and the changes stay guarded', async () => {
    [entries, at] = [[{ url: PAGE }], 0];
    await hold(server);
    await back();
    assert.deepEqual([asked, location.href, guarded()], [0, PAGE, true]);
    await press('https://host.example/activity');
    assert.equal(asked, 1);
});

test('after a reload the second entry is taken over, and once nothing is unsaved one press on back is enough', async () => {
    await hold(server);
    letGo();
    entries = entries.map(entry => structuredClone(entry));
    await hold(server);
    assert.equal(entries.length, 3);
    letGo();
    await back();
    assert.equal(location.href, 'https://host.example/walls');

    // Forward again it is the wall, and back from there the page before.
    history.go(1);
    await settle();
    assert.equal(location.href, PAGE);
    await back();
    assert.equal(location.href, 'https://host.example/walls');
});

test('another page entered in the moment the changes are discarded stays', async () => {
    await hold(server);
    letGo();
    history.pushState(null, '', 'https://host.example/activity');
    await settle();
    assert.equal(location.href, 'https://host.example/activity');
    await back();
    assert.equal(location.href, PAGE);
    await back();
    assert.equal(location.href, 'https://host.example/walls');
});
