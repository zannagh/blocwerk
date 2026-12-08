// "Blocwerk is updating soon" (update-soon.js): run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const updateSoon = require('../../src/Blocwerk.Web/wwwroot/js/update-soon.js');

// A test clock: timers fire only when advance() passes them.
function harness() {
    const clock = { now: 0, timers: new Map(), next: 1 };
    const state = updateSoon.create({
        now: () => clock.now,
        setTimer: (fn, ms) => { const id = clock.next++; clock.timers.set(id, { fn, at: clock.now + ms }); return id; },
        clearTimer: (id) => clock.timers.delete(id),
        changed: () => {}
    });
    const calls = [];
    const circuit = {
        up: true,
        result: { saved: 1, keptOnDevice: 0, notSaved: 0 },
        invokeMethodAsync: (name) => { calls.push(name); return circuit.up ? Promise.resolve(circuit.result) : Promise.reject(new Error('down')); }
    };
    async function advance(ms) {
        const until = clock.now + ms;
        for (;;) {
            const next = [...clock.timers].filter(([, t]) => t.at <= until).sort((a, b) => a[1].at - b[1].at)[0];
            if (!next) {
                break;
            }
            clock.timers.delete(next[0]);
            clock.now = next[1].at;
            next[1].fn();
            await new Promise((r) => setImmediate(r));
        }
        clock.now = until;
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
    assert.equal(state.due(), false);

    await advance(1000);
    assert.deepEqual(calls, ['SaveNow']);
    assert.equal(state.due(), true);
    assert.match(state.view().detail, /^1 open edit was saved\./);
});

test('the pill says plainly what was kept on the device and what could not be saved', async () => {
    const { state, circuit, advance } = harness();
    circuit.result = { saved: 0, keptOnDevice: 1, notSaved: 2 };
    state.attach(circuit);
    state.note(0);
    await advance(0);

    const view = state.view();
    assert.match(view.detail, /1 edit was kept on this device until after the update\./);
    assert.match(view.detail, /2 edits could not be saved: save or copy them yourself now\./);
    assert.doesNotMatch(view.detail, /were saved/);
    assert.equal(view.tone, 'warn');
});

test('a page opened after the save time saves at once, says nothing was saved, and keeps saving every minute', async () => {
    const { state, calls, circuit, advance } = harness();
    circuit.result = { saved: 0, keptOnDevice: 0, notSaved: 0 };
    state.attach(circuit);
    state.note(0);
    await advance(0);
    assert.deepEqual(calls, ['SaveNow']);
    assert.match(state.view().detail, /^Nothing open needed saving\. Edits you make now are saved again within a minute\./);

    circuit.result = { saved: 1, keptOnDevice: 0, notSaved: 0 };
    await advance(60000);
    assert.deepEqual(calls, ['SaveNow', 'SaveNow']);
    assert.match(state.view().detail, /^1 open edit was saved\./);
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
    assert.equal(state.report(), null);
    assert.equal(state.view().detail, 'Saving your open edits…');

    circuit.up = true;
    state.reconnected();
    await advance(0);
    state.reconnected();
    await advance(0);
    assert.deepEqual(calls, ['SaveNow', 'SaveNow']);
    assert.deepEqual(state.report(), { saved: 1, keptOnDevice: 0, notSaved: 0 });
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

test('the updating page needs the update due and the circuit down for a while; a blip keeps the reconnect wording', () => {
    const down = updateSoon.DOWN_MS;
    const idle = { phase: 'idle', reason: null };
    const announced = { phase: 'watching', reason: 'announced' };
    assert.equal(updateSoon.showsPage('reconnecting', idle, true, down), true, 'save time passed, down long enough');
    assert.equal(updateSoon.showsPage('reconnecting', announced, false, down), true, 'announced, down long enough');
    assert.equal(updateSoon.showsPage('reconnecting', idle, true, down - 1), false, 'a blip');
    assert.equal(updateSoon.showsPage('reconnecting', idle, false, 10 * down), false, 'notice not due yet: reconnect wording');
    assert.equal(updateSoon.showsPage('connected', announced, true, down), false);
    assert.equal(updateSoon.showsPage('rejected', { phase: 'watching', reason: 'rejected' }, false, down), false, 'a lost session is not an update');
    assert.equal(updateSoon.showsPage('reconnecting', { phase: 'ready', reason: 'announced' }, false, down), false, 'the new build is up');
});
