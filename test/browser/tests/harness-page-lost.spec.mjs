// The harness itself: when WebKit crashes while a page opens, `page.goto` opens it once more (goto-again.mjs). Any other
// failure, any failure in Chromium, and a second crash fail the test: they may be the app's own fault.
// On a stand-in for a page, so that no real crash can come in between.
import { test, expect } from '@playwright/test';
import { gotoAgainAfterCrash } from '../harness/goto-again.mjs';
import { StandInTablet, loggedBy } from '../harness/stand-in-page.mjs';

const CRASH = 'page.goto: WebKit encountered an internal error';
const LINE = '[page lost] a crash of WebKit, opening the page once more';
const isWebKit = () => test.info().project.name === 'webkit';

/** Opens a page whose first `failures` navigations fail with `message`; tells the tries, the lines logged and the error. */
async function open(message, failures) {
    const tablet = new StandInTablet();
    const goto = tablet.goto.bind(tablet);
    const seen = { tries: 0, error: null };
    tablet.goto = async url => {
        if (++seen.tries <= failures) {
            throw new Error(message);
        }
        await goto(url);
    };
    gotoAgainAfterCrash(tablet, test.info().project.name);
    const lines = await loggedBy(() => tablet.goto('/walls/1').catch(e => { seen.error = e.message; }));
    return { ...seen, lines };
}

test('a crash while the page opens: once more in WebKit, never in Chromium', async () => {
    expect(await open(CRASH, 1)).toEqual(isWebKit()
        ? { tries: 2, error: null, lines: [LINE] }
        : { tries: 1, error: CRASH, lines: [] });
});

test('a second crash fails the test', async () => {
    test.skip(!isWebKit(), 'the crash is WebKit\'s');
    expect(await open(CRASH, 2)).toEqual({ tries: 2, error: CRASH, lines: [LINE] });
});

test('another failure is not repeated', async () => {
    const refused = 'page.goto: Could not connect to the server.';
    expect(await open(refused, 1)).toEqual({ tries: 1, error: refused, lines: [] });
});
