// edit-guard.js holdFor(): a hold that ends by itself (the hangboard's unsaved sets), so a forgotten page can reload again.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const MINUTE = 60 * 1000;

function guard() {
    const it = { now: 0, resyncs: 0 };
    const window = { bwEditPresence: { resync: () => { it.resyncs++; } } };
    vm.runInNewContext(readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/edit-guard.js', import.meta.url), 'utf8'), { window, Date: { now: () => it.now } });
    return Object.assign(it, { guard: window.bwEditGuard });
}

test('it holds until its time is over, and each call starts the time afresh', () => {
    const it = guard();
    it.guard.holdFor('hangboard', 30 * MINUTE);
    it.now = 29 * MINUTE;
    assert.equal(it.guard.isEditing(), true);
    it.guard.holdFor('hangboard', 30 * MINUTE);
    it.now = 58 * MINUTE;
    assert.equal(it.guard.isEditing(), true);
    it.now = 59 * MINUTE;
    assert.equal(it.guard.isEditing(), false);
});

test('letGo ends it at once, and leaves the other editors alone', () => {
    const it = guard();
    it.guard.enter('boulder-edit');
    it.guard.holdFor('hangboard', 30 * MINUTE);
    it.guard.letGo('hangboard');
    assert.equal(it.guard.isEditing(), true);
    it.guard.exit('boulder-edit');
    assert.equal(it.guard.isEditing(), false);
    it.guard.letGo('hangboard');
    assert.equal(it.guard.isEditing(), false);
});

test('it hands over the presence handle, so taps in the page reach the lease', () => {
    const it = guard();
    const handle = {};
    it.guard.holdFor('hangboard', MINUTE, handle);
    assert.equal(it.guard.presence(), handle);
    assert.equal(it.resyncs, 1);
});
