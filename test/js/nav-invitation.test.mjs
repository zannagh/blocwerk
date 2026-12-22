// An invitation link opened again in the same tab: nav.js starts the page again, and only that page.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import vm from 'node:vm';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/nav.js', import.meta.url), 'utf8');

function reloadsAt(pathname) {
    const listeners = {};
    let reloads = 0;
    const location = { pathname, search: '', hash: '', href: `https://site.test${pathname}`, origin: 'https://site.test', reload: () => { reloads += 1; } };
    const document = { readyState: 'loading', addEventListener() {}, documentElement: { classList: { toggle() {} } } };
    const window = { location, document, addEventListener: (type, run) => { (listeners[type] ??= []).push(run); } };
    vm.runInNewContext(source, { window, document, location, localStorage: { getItem: () => null, setItem() {} }, setInterval, clearInterval, console });
    for (const run of listeners.hashchange ?? []) {
        run();
    }

    return reloads;
}

test('a new token behind the # starts the invitation page again', () => {
    assert.equal(reloadsAt('/gyms/invitation'), 1);
});

test('another page keeps its place when only the part behind the # changes', () => {
    assert.equal(reloadsAt('/gyms/1'), 0);
    assert.equal(reloadsAt('/guides'), 0);
});
