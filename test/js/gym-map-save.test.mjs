// gym-map-save.js with a server that is answered by hand, on the test's clock.
import { test, mock } from 'node:test';
import assert from 'node:assert/strict';
import { Saver } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-save.js';

const settle = () => new Promise(done => setImmediate(done));

function saving(t) {
    mock.timers.enable({ apis: ['setTimeout'] });
    t.after(() => mock.timers.reset());
    const calls = [];
    const told = [];
    const saver = new Saver({
        revision: 1,
        send: revision => new Promise((answer, fail) => calls.push({ revision, answer, fail })),
        tell: state => told.push(state),
    });
    const after = async ms => {
        mock.timers.tick(ms);
        await settle();
    };
    const answer = async (more = {}) => {
        const call = calls.at(-1);
        call.answer({ stored: true, revision: call.revision + 1, ...more });
        await settle();
    };
    return { saver, calls, told, after, answer };
}

test('gym-map-save: 800 ms after the last change, one at a time, with the revision', async t => {
    const { saver, calls, told, after, answer } = saving(t);
    saver.changed();
    await after(500);
    saver.changed();
    await after(799);
    assert.equal(calls.length, 0);
    await after(1);
    saver.changed();
    await after(800);
    assert.deepEqual(calls.map(c => c.revision), [1], 'the second waits for the first');
    await answer();
    await after(800);
    assert.deepEqual(calls.map(c => c.revision), [1, 2]);
    await answer();
    assert.deepEqual(told, ['saving', 'saved']);
});

test('gym-map-save: a server out of reach, or silent, is tried again and said once', async t => {
    const { saver, calls, told, after, answer } = saving(t);
    saver.changed();
    await after(800);
    calls[0].fail(new Error('gone'));
    await settle();
    await after(3000);
    await after(20000);
    saver.changed();
    await after(800);
    await answer();
    assert.deepEqual([calls.length, told], [3, ['saving', 'retry', 'saved']]);
});

test('gym-map-save: somebody else first stores nothing until mine or theirs is picked', async t => {
    const { saver, calls, told, after, answer } = saving(t);
    saver.changed();
    await after(800);
    await answer({ stored: false, revision: 5 });
    saver.changed();
    await after(5000);
    assert.equal(await saver.flush(), false);
    assert.equal(calls.length, 1);
    saver.keepMine();
    assert.equal(calls[1].revision, 5);
    await answer();
    saver.changed();
    await after(800);
    await answer({ stored: false, revision: 9 });
    saver.adopt(9);
    assert.equal(await saver.flush(), true);
    assert.deepEqual(told, ['saving', 'stale', 'saving', 'saved', 'saving', 'stale', 'saved']);
});

test('gym-map-save: a refusal is told and stays unsaved; the next change is tried', async t => {
    const { saver, calls, told, after, answer } = saving(t);
    saver.changed();
    await after(800);
    await answer({ stored: false, refused: 'No.' });
    await after(60000);
    assert.equal(calls.length, 1);
    saver.changed();
    await after(800);
    await answer();
    assert.deepEqual(told, ['saving', 'refused', 'saving', 'saved']);
});
