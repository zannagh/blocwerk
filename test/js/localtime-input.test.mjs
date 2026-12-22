// The two ends of a datetime-local field: the viewer's local time in, the real instant out, whatever the day's offset.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import vm from 'node:vm';

process.env.TZ = 'Europe/Berlin';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/localtime.js', import.meta.url), 'utf8');
const window = {};
vm.runInThisContext(`(function (window, document) { ${source} })`)(window, { readyState: 'loading', addEventListener() {} });

test('a picked time is the instant of the viewer\'s zone on that day, in winter and in summer', () => {
    assert.equal(window.bwTime.toInstant('2026-12-14T18:00'), '2026-12-14T17:00:00.000Z');
    assert.equal(window.bwTime.toInstant('2026-07-14T18:00'), '2026-07-14T16:00:00.000Z');
});

test('an empty or half-filled field is no time', () => {
    for (const value of [null, undefined, '', '2026-12-14', 'yesterday', '2026-13-40T18:00']) {
        assert.equal(window.bwTime.toInstant(value), null);
    }
});

test('the field starts with the local time that many minutes ago', () => {
    const value = window.bwTime.localInput(90);
    assert.match(value, /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/);
    const age = Date.now() - new Date(window.bwTime.toInstant(value)).getTime();
    assert.ok(age >= 90 * 60000 && age < 92 * 60000, `${age} ms`);
});

test('the viewer\'s zone is told by name, and not at all where the browser does not know it', () => {
    assert.equal(window.bwTime.zone(), 'Europe/Berlin');
    const real = Intl.DateTimeFormat;
    try {
        Intl.DateTimeFormat = () => ({ resolvedOptions: () => ({}) });
        assert.equal(window.bwTime.zone(), null);
    } finally {
        Intl.DateTimeFormat = real;
    }
});
