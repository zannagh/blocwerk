// "Blocwerk is updating soon" (update-soon.js): run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const updateSoon = require('../../src/Blocwerk.Web/wwwroot/js/update-soon.js');

// A test clock: timers fire only when advance() passes them.
function harness() {
    const clock = { now: 0, timers: new Map(), next: 1, changes: 0 };
    const state = updateSoon.create({
        now: () => clock.now,
        setTimer: (fn, ms) => { const id = clock.next++; clock.timers.set(id, { fn, at: clock.now + ms }); return id; },
        clearTimer: (id) => clock.timers.delete(id),
        changed: () => { clock.changes++; }
    });
    const calls = [];
    const circuit = { up: true, invokeMethodAsync: (name) => { calls.push(name); return circuit.up ? Promise.resolve(1) : Promise.reject(new Error('down')); } };
    async function advance(ms) {
        clock.now += ms;
        for (const [id, t] of [...clock.timers]) {
            if (t.at <= clock.now) {
                clock.timers.delete(id);
                t.fn();
            }
        }
        await new Promise((r) => setImmediate(r));
    }
    return { clock, state, calls, circuit, advance };
}

test('the notice shows at once and saves the open edits three minutes later, not before', async () => {
    const { state, calls, circuit, advance } = harness();
    state.attach(circuit);
    state.fromAlive({ instanceId: 'a', maintenance: false, updateSoon: true, saveInSeconds: 180 });

    assert.equal(state.view().label, 'Blocwerk is updating soon, save your work');
    assert.match(state.view().detail, /in about 3 min/);

    await advance(179000);
    assert.deepEqual(calls, []);

    await advance(1000);
    assert.deepEqual(calls, ['SaveNow']);
    assert.equal(state.saved(), true);
    assert.match(state.view().detail, /were saved/);
});

test('a later poll never pushes the save back, an earlier save time pulls it forward', async () => {
    const { state, calls, circuit, advance } = harness();
    state.attach(circuit);
    state.note(180);
    await advance(60000);
    state.note(180);
    await advance(120000);
    assert.deepEqual(calls, ['SaveNow']);

    const second = harness();
    second.state.attach(second.circuit);
    second.state.note(180);
    second.state.note(10);
    await second.advance(10000);
    assert.deepEqual(second.calls, ['SaveNow']);
});

test('a save the circuit could not take runs again once it is back, and only once', async () => {
    const { state, calls, circuit, advance } = harness();
    state.attach(circuit);
    state.note(180);
    circuit.up = false;
    await advance(180000);
    assert.equal(state.saved(), false);

    circuit.up = true;
    state.reconnected();
    await advance(0);
    state.reconnected();
    await advance(0);
    assert.deepEqual(calls, ['SaveNow', 'SaveNow']);
    assert.equal(state.saved(), true);
});

test('a beacon without the notice clears it and its pending save', async () => {
    const { state, calls, circuit, advance } = harness();
    state.attach(circuit);
    state.note(180);
    state.fromAlive({ instanceId: 'a', maintenance: false, updateSoon: false });
    assert.equal(state.view(), null);
    await advance(600000);
    assert.deepEqual(calls, []);
});

test('the updating page covers the page only while an announced update runs and the circuit is down', () => {
    const announced = { phase: 'watching', reason: 'announced' };
    assert.equal(updateSoon.showsPage('reconnecting', announced), true);
    assert.equal(updateSoon.showsPage('rejected', announced), true);
    assert.equal(updateSoon.showsPage('connected', announced), false);
    assert.equal(updateSoon.showsPage('rejected', { phase: 'watching', reason: 'rejected' }), false, 'a lost session is not an update');
    assert.equal(updateSoon.showsPage('reconnecting', { phase: 'ready', reason: 'announced' }), false, 'the new build is up');
    assert.equal(updateSoon.showsPage('reconnecting', { phase: 'idle', reason: null }), false);
});
