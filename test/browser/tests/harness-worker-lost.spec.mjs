// The harness itself: in WebKit a page whose worker never gets ready (its networking process crashed while the page
// loaded) is reloaded once by `controlled`, instead of being asked until the page reloads itself and the test fails.
// Elsewhere, and for the test of the first install, a missing worker fails: it may be the app's own fault.
// On a stand-in for the page, so that no real crash can come in between.
import { test, expect } from '@playwright/test';
import { controlled } from '../harness/worker.mjs';
import { StandInPage, loggedBy } from '../harness/stand-in-page.mjs';

const isWebKit = () => test.info().project.name === 'webkit';

// Long enough for a stand-in, whose worker is ready at once or never.
const readyMs = 200;

/** A page whose worker does not get ready on its first `loads` loads. */
const withoutWorkerFor = loads => new StandInPage(load => ({ ready: load > loads }));

test('in WebKit a page that lost its worker while loading is reloaded once', async () => {
    test.skip(!isWebKit(), 'the crash is WebKit\'s');
    const page = withoutWorkerFor(1);

    const lines = await loggedBy(() => controlled(page, { readyMs }));

    expect(page.loads).toBe(2);
    expect(lines).toEqual([expect.stringMatching(/^\[worker lost\] no worker ready in time/)]);
});

test('in WebKit a page that has no worker after the reload either fails', async () => {
    test.skip(!isWebKit(), 'the crash is WebKit\'s');
    const page = withoutWorkerFor(99);

    await expect(loggedBy(() => controlled(page, { readyMs }))).rejects.toThrow('a worker is ready after a reload');

    expect(page.loads).toBe(2);
});

// The worker behind the controller answers nothing on the first load, as after the crash: the page's guard reloads the
// page, and its answer to the harness comes just before that or is lost with the page.
for (const [name, sign, line] of [
    ['with a sign of the crash', 'UnknownError: An internal error was encountered in the Indexed Database server', '[guard reload] after a crash of WebKit'],
    ['without one', '', '[guard reload] no crash sign']
]) {
    for (const answers of [true, false]) {
        test(`in WebKit a page whose worker went silent is ready only after its own reload, ${name}, ${answers ? 'announced' : 'at once'}`, async () => {
            test.skip(!isWebKit(), 'the crash is WebKit\'s');
            const guard = Promise.withResolvers();
            const page = new StandInPage(load => ({ ready: true, guard: load === 1 ? guard.promise : undefined }));
            if (sign) {
                page.says(sign);
            }
            setTimeout(() => {
                if (answers) {
                    guard.resolve('reloading');
                }
                setTimeout(() => page.reloadsItself(), answers ? 100 : 0);
            }, 300);

            const lines = await loggedBy(() => controlled(page, { readyMs }));

            expect(page.loads).toBe(2);
            expect(lines).toEqual([line]);
        });
    }
}

test('a worker missing on the first load fails in Chromium, and in WebKit where the test asks for it', async () => {
    const page = withoutWorkerFor(1);

    const options = isWebKit() ? { reloadIfLost: false, readyMs } : { readyMs };
    await expect(controlled(page, options)).rejects.toThrow('a worker is ready on the first load');

    expect(page.loads).toBe(1);
});
