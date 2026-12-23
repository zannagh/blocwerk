// The offline queue (offline-queue.js): run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/offline-queue.js', import.meta.url), 'utf8');

/** Loads the queue against an in-memory store and a transport whose first reads can be held open. */
function load(answer = { ok: true }, verdict = 'sent') {
    const rows = new Map();
    let nextId = 1;
    const sent = [];
    const gates = [];
    const db = {
        available: () => true,
        count: () => Promise.resolve(rows.size),
        // A read can be held open, the way a slow IndexedDB is while the page is still loading.
        all: () => new Promise(resolve => {
            // The snapshot is taken when the read starts, as IndexedDB's is: an entry added meanwhile is not in it.
            const snapshot = [...rows.values()].map(r => ({ ...r }));
            const answer = () => resolve(snapshot);
            gates.length > 0 ? gates.shift().push(answer) : answer();
        }),
        add: entry => { const id = nextId++; rows.set(id, { ...entry, id }); return Promise.resolve(id); },
        put: entry => { rows.set(entry.id, { ...entry }); return Promise.resolve(); },
        remove: id => { rows.delete(id); return Promise.resolve(); },
        takeOlder: before => {
            const old = [...rows.values()].filter(r => r.createdAt < before);
            old.forEach(r => rows.delete(r.id));
            return Promise.resolve(old);
        },
    };
    const transport = {
        supports: () => true,
        send: entry => { sent.push(entry.payload.text); return Promise.resolve(answer); },
        classify: () => verdict,
        readError: () => Promise.resolve(''),
        backoffFor: () => 1000,
        checkSession: () => Promise.resolve(true),
    };
    const kept = [];
    const rejected = { add: (entry, message, saved) => kept.push({ message, saved }), current: () => kept };
    const window = { blocwerkOfflineRejected: rejected, blocwerkOfflineDb: db, blocwerkOfflineTransport: transport, addEventListener: () => {} };
    const document = { body: { dataset: { bwUser: 'u1' } }, addEventListener: () => {}, dispatchEvent: () => {}, visibilityState: 'visible' };
    vm.runInNewContext(source, {
        window, document, navigator: { onLine: true }, crypto: { randomUUID: () => `id-${nextId}` },
        CustomEvent: class { constructor(type, init) { this.type = type; this.detail = init && init.detail; } },
        setInterval: () => 0, setTimeout, clearTimeout, console, Date, Promise,
    });

    /** Holds the next db.all() until the returned function is called. */
    function holdNextRead() {
        const waiting = [];
        gates.push(waiting);
        return () => waiting.forEach(answer => answer());
    }

    return { queue: window.blocwerkOfflineQueue, db, sent, rows, kept, holdNextRead };
}

test('a note on a saved entry is kept, and an answer whose body never comes still clears the entry', async () => {
    const noted = load({ ok: true, json: () => Promise.resolve({ result: { notice: 'saved as 6B+' } }) });
    const stuck = load({ ok: true, json: () => new Promise(() => undefined) });
    for (const { queue } of [noted, stuck]) {
        await queue.enqueue('boulder', { text: 'b' });
        await queue.flush();
    }
    await settle();

    assert.deepEqual([noted.rows.size, stuck.rows.size], [0, 0]);
    assert.deepEqual(noted.kept, [{ message: 'saved as 6B+', saved: true }]);
    assert.deepEqual(stuck.kept, []);
});

const settle = () => new Promise(resolve => setTimeout(resolve, 20));

test('an action queued while a flush is running is sent by a second pass, not left for the next trigger', async () => {
    const { queue, sent, rows, holdNextRead } = load();
    await settle();
    const release = holdNextRead();
    const running = queue.flush();
    await settle(); // The flush has asked for the entries by now, and its answer is held.

    await queue.enqueue('comment', { boulderId: 'b', text: 'right after load' });
    release();
    await running;
    await settle();

    assert.deepEqual(sent, ['right after load']);
    assert.equal(rows.size, 0);
});

test('without anything new, a flush runs once', async () => {
    const { queue, sent } = load();
    await queue.enqueue('comment', { boulderId: 'b', text: 'one' });
    await settle();
    await queue.flush();
    await settle();

    assert.deepEqual(sent, ['one']);
});

const DAY = 24 * 60 * 60 * 1000;
const comment = (text, owner, days) => ({
    kind: 'comment', queuedForUserId: owner, payload: { text }, createdAt: Date.now() - days * DAY, attempts: 0, nextAttemptAt: 0,
});
const texts = rows => [...rows.values()].map(r => r.payload.text);

test('after 7 days an action goes whoever is signed in; only its own person is told, and nobody else sends it', async () => {
    const { queue, db, sent, rows, kept } = load();
    await settle();
    for (const entry of [comment('theirs, old', 'u2', 8), comment('theirs, young', 'u2', 6), comment('mine, old', 'u1', 8), comment('mine, young', 'u1', 6)]) {
        await db.add(entry);
    }

    const summary = await queue.flush();

    assert.deepEqual(texts(rows), ['theirs, young']);
    assert.deepEqual(sent, ['mine, young']);
    assert.equal(kept.length, 1);
    assert.match(kept[0].message, /expired after 7 days/);
    assert.deepEqual([summary.sent, summary.dropped, summary.held, summary.remaining], [1, 1, 1, 1], 'the summary counts what this person lost');
});

test('a queue that waits for a new sign-in drops what is too old as well', async () => {
    const { queue, db, sent, rows } = load({ ok: false }, 'pause');
    await queue.enqueue('comment', { boulderId: 'b', text: 'mine' });
    await settle();
    assert.equal(queue.state().paused, true);
    const before = sent.length;
    await db.add(comment('theirs, old', 'u2', 8));

    await queue.flush();

    assert.deepEqual(texts(rows), ['mine']);
    assert.equal(sent.length, before);
    assert.deepEqual([queue.state().count, queue.state().held], [1, 0]);
});

test('when the last action of a waiting queue goes, nobody is asked to sign in for it any more', async () => {
    const { queue, rows } = load({ ok: false }, 'pause');
    await queue.enqueue('comment', { boulderId: 'b', text: 'mine' });
    await settle();
    [...rows.values()][0].createdAt -= 8 * DAY;

    await queue.flush();

    const { count, paused, lastError } = queue.state();
    assert.deepEqual([count, paused, lastError], [0, false, null]);
});

test('an action that is not due yet goes after 7 days, too', async () => {
    const { queue, db, rows } = load();
    await settle();
    await db.add({ ...comment('parked', 'u1', 8), nextAttemptAt: Date.now() + DAY });

    await queue.flush();

    assert.equal(rows.size, 0);
});
