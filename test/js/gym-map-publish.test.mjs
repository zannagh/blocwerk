// gym-map-publish.js: publishing with a connection that breaks, and what is said before going back. Run by `node --test test/js/`.
import { test, mock } from 'node:test';
import assert from 'node:assert/strict';
import { goneSince, Publishing } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-publish.js';

test('gym-map-publish: the sections that do not come back are named, a long list is cut', () => {
    assert.equal(goneSince([]), null);
    assert.equal(goneSince(['Old wall']), 'Old wall was removed since and does not come back.');
    assert.equal(goneSince(['Old wall', 'Barn', 'Cave']), 'Old wall, Barn and Cave were removed since and do not come back.');
    assert.equal(goneSince(['A', 'B', 'C', 'D']), 'A, B and 2 more sections were removed since and do not come back.');
});

/* The bars and cards stand still; `answers` gives what the server says to each call, a function that may throw or never end. */
function page(answers) {
    const said = [];
    const draft = { loaded: [], setSections() {}, load(map) { this.loaded.push(map); }, document: { floors: [{ id: 'f1' }] } };
    const saver = { revision: 4, state: 'saved', stale: null, flush: async () => true, adopt(r) { this.revision = r; }, behind(a) { this.stale = a; } };
    const ui = { draft, saver, build: { after() {} }, sheet: null, say: text => said.push(text), render() {}, top() {}, cards() {}, open(sheet) { this.sheet = sheet; } };
    const calls = [];
    const dotnet = { invokeMethodAsync: (name, ...args) => { calls.push(name); return answers[name](...args); } };
    const pub = new Publishing(ui, dotnet, { changes: [{ what: 'Slab' }], publishedNumber: 1 });
    ui.sheet = { is: 'publish' };
    return { pub, ui, saver, said, calls };
}

const never = () => new Promise(() => {});
const server = (publishedNumber, changes = []) => ({ publishedNumber, changes, revision: 9, sections: [], document: { floors: [] } });
const settle = async () => { for (let i = 0; i < 20; i++) { await Promise.resolve(); } };

async function later(ms) {
    await settle();
    mock.timers.tick(ms);
    await settle();
}

test('gym-map-publish: a publish without an answer that did arrive goes on as published', async t => {
    mock.timers.enable({ apis: ['setTimeout'] });
    t.after(() => mock.timers.reset());
    const { pub, ui, saver, said } = page({ Publish: never, Latest: async () => server(2) });
    const done = pub.publish();
    await later(29000);
    assert.equal(pub.busy, true);
    await later(2000);
    await done;
    assert.deepEqual([pub.busy, pub.published, saver.revision, saver.stale, ui.sheet], [false, 2, 9, null, null]);
    assert.deepEqual(said, ['Published. Climbers see it now.']);
});

test('gym-map-publish: one that did not arrive lets go and says so, and nothing goes on before that is known', async t => {
    mock.timers.enable({ apis: ['setTimeout'] });
    t.after(() => mock.timers.reset());
    let reached = false;
    const { pub, said, calls } = page({
        Publish: async () => { throw new Error('gone'); },
        Latest: async () => { if (!reached) { throw new Error('gone'); } return server(1, [{ what: 'Slab' }]); },
    });
    const done = pub.publish();
    await later(3000);
    await later(3000);
    assert.deepEqual([pub.busy, pub.waiting, said.length], [true, true, 0]);
    reached = true;
    await later(3000);
    await done;
    assert.deepEqual([pub.busy, pub.waiting, pub.published], [false, false, 1]);
    assert.deepEqual(said, ['It was not published. Try again.']);
    assert.equal(calls.filter(c => c === 'Publish').length, 1);
});

test('gym-map-publish: the page left while it waits ends the asking', async t => {
    mock.timers.enable({ apis: ['setTimeout'] });
    t.after(() => mock.timers.reset());
    const { pub, calls } = page({ Publish: async () => { throw new Error('gone'); }, Latest: async () => { throw new Error('gone'); } });
    const done = pub.publish();
    await later(3000);
    pub.dispose();
    await later(3000);
    await done;
    const asked = calls.length;
    await later(30000);
    assert.equal(calls.length, asked);
});

test('gym-map-publish: opening the card saves and asks anew, and what changes after that is not published unseen', async () => {
    const { pub, ui, saver, calls } = page({ Changes: async () => [{ what: 'Slab' }, { what: 'Bar' }], Publish: async () => ({ stored: true }) });
    await pub.open();
    assert.deepEqual([pub.changes.length, ui.sheet.asking, ui.sheet.refused], [2, false, undefined]);
    saver.flush = async () => { pub.stored([{ what: 'Slab' }]); return true; };
    await pub.publish();
    assert.equal(ui.sheet.refused, 'Something changed in between. Look at the list again.');
    assert.ok(!calls.includes('Publish'));
});

test('gym-map-publish: giving up a map that was never published keeps the first floor, whose picture stays with it', () => {
    const { pub } = page({});
    assert.equal(pub.empty().floors[0].id, 'f1');
});
