// The resume cookie (prefs.js): a boulder page is remembered as the boulder list it was opened from, so coming back lands
// on that list and not on the boulder browser's cards that a bare ?view=boulders opens.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, globSync } from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../../src/Blocwerk.Web/wwwroot/js/prefs.js', import.meta.url), 'utf8');
const WALL = '11111111-1111-1111-1111-111111111111';
const BOULDER = '22222222-2222-2222-2222-222222222222';

const ALICE = 'u-abcdefghijklmnopqrst';

// Loads prefs.js on a page at `path` + `search` of the account `partition` (the bw-partition meta; null: none), and returns
// every last-page cookie it wrote.
function visit(path, search = '', partition = ALICE) {
    const cookies = [];
    const document = {
        readyState: 'complete',
        get cookie() { return ''; },
        set cookie(value) { cookies.push(value); },
        addEventListener() { },
        querySelector: selector => selector === 'meta[name="bw-partition"]' && partition !== null ? { getAttribute: () => partition } : null,
    };
    const window = { addEventListener() { } };
    const location = { pathname: path, search, protocol: 'http:' };
    vm.runInNewContext(source, { window, document, location, setInterval: () => 0, clearInterval() { }, URLSearchParams });
    return cookies.filter(c => c.startsWith('blocwerk-last-page='));
}

// The address remembered on that page, or null.
function lastPage(path, search = '') {
    const written = visit(path, search)[0];
    return written ? decodeURIComponent(written.split(';')[0].slice('blocwerk-last-page='.length)).slice(`${ALICE}:`.length) : null;
}

test('a boulder opened from a hold type list resumes on that list', () => {
    assert.equal(lastPage(`/walls/${WALL}/boulders/${BOULDER}`, '?hold=crimp'), `/walls/${WALL}?view=boulders&hold=crimp`);
});

test('a boulder opened from a style list resumes on that list', () => {
    assert.equal(lastPage(`/walls/${WALL}/boulders/${BOULDER}`, '?style=power'), `/walls/${WALL}?view=boulders&style=power`);
});

test('a boulder opened from the favourites list resumes on that list', () => {
    assert.equal(lastPage(`/walls/${WALL}/boulders/${BOULDER}`, '?mine=favorites'), `/walls/${WALL}?view=boulders&mine=favorites`);
});

test('an unknown own list falls back to the style list, as the page reads it', () => {
    assert.equal(lastPage(`/walls/${WALL}/boulders/${BOULDER}`, '?mine=bogus&style=power'), `/walls/${WALL}?view=boulders&style=power`);
    assert.equal(lastPage(`/walls/${WALL}/boulders/${BOULDER}`, '?mine=Projects'), `/walls/${WALL}?view=boulders&mine=projects`);
});

test('a boulder opened without a list resumes on the whole list, not on the cards', () => {
    assert.equal(lastPage(`/walls/${WALL}/boulders/${BOULDER}`), `/walls/${WALL}?view=boulders&style=all`);
});

test('any other page is remembered as it is', () => {
    assert.equal(lastPage(`/walls/${WALL}`, '?view=boulders&browse=holds'), `/walls/${WALL}?view=boulders&browse=holds`);
});

// The pages that may be reopened. LastPageRedirectTests.cs holds the server to the same list.
const REOPENED = JSON.parse(readFileSync(new URL('./fixtures/last-page-routes.json', import.meta.url), 'utf8'));
const src = new URL('../../src/', import.meta.url).pathname;
const ROUTES = [...new Set(globSync('*/{Pages,Components}/**/*.razor', { cwd: src })
    .flatMap(f => [...readFileSync(src + f, 'utf8').matchAll(/^@page "([^"]+)"/gm)].map(m => m[1])))].sort();
const DETAIL = '/walls/{WallId:guid}/boulders/{BoulderId:guid}'; // remembered as its list, see above
const addressOf = route => route.replace(/\{[^}]*:guid\}/g, WALL).replace(/\{[^}]*\}/g, 'aToken123');

test('only the listed pages are remembered: a new route is not, until somebody puts it on the list', () => {
    assert.ok(ROUTES.includes('/visit/{Token}') && ROUTES.includes('/join/{ShareToken}'), 'the routes were not found');
    assert.deepEqual(ROUTES.filter(r => r !== DETAIL && lastPage(addressOf(r)) !== null), REOPENED);
});

test('an address with a token or a code is never remembered', () => {
    for (const [path, search] of [['/visit/aToken123'], ['/join/aToken123'], ['/kiosk/approve/ABC123'], ['/signing-in', '?state=s&code=c'],
        ['/device-link', '?code_challenge=c'], ['/reset-password', '?email=a@b.c'], [`/walls/${WALL}/shared/aToken123`], [`/walls/${WALL}/shared/aToken123/3d`]]) {
        assert.equal(lastPage(path, search), null, path);
    }
});

test('of the query only what the pages themselves use is remembered', () => {
    assert.equal(lastPage('/walls', '?code=secret&returnUrl=%2Fjoin%2Fx'), '/walls');
    assert.equal(lastPage(`/walls/${WALL}`, '?view=boulders&token=secret'), `/walls/${WALL}?view=boulders`);
});

test('nothing is remembered on a page that belongs to no signed-in account', () => {
    for (const partition of ['anon', 'none', 'k-abcdefghijklmnopqrst', 'unknown', 'offline', '', null]) {
        assert.deepEqual(visit(`/walls/${WALL}`, '', partition), [], String(partition));
    }
});

test('the address is kept with the account it belongs to', () => {
    const [written] = visit('/walls', '', 'u-bbbbbbbbbbbbbbbbbbbb');
    assert.match(written, /^blocwerk-last-page=u-bbbbbbbbbbbbbbbbbbbb%3A%2Fwalls;path=\/;max-age=31536000;SameSite=Lax$/);
});
