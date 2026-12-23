// The harness itself: when a crash of WebKit takes the member a tablet acts as, `actAsAt` acts as them once more. A member
// lost without a sign of the crash, or in Chromium, stays lost and fails the test: it may be the app's own fault.
// On a stand-in for the tablet's page, so that no real crash can come in between.
import { test, expect } from '@playwright/test';
import { actAsAt } from '../harness/kiosk.mjs';
import { StandInTablet, loggedBy } from '../harness/stand-in-page.mjs';

// What the console showed in the crashes that took a member.
const SIGNS = [
    "[offline copy] the browser's storage failed (get): UnknownError: An internal error was encountered in the Indexed Database server",
    'Failed to load resource: WebKit encountered an internal error',
    '[blocwerk-pwa] service worker registration failed TypeError: Internal error'
];
const [SIGN] = SIGNS;
// What a page says that is left while its storage is busy, without any crash.
const CLOSING = "[offline copy] the browser's storage failed (all): InvalidStateError: Failed to execute 'transaction' on 'IDBDatabase': The database connection is closing.";
const LINE = '[member lost] after a crash of WebKit, acting as the member once more';
const CAROL = { id: 'carol' };

const isWebKit = () => test.info().project.name === 'webkit';

/** Runs `actAsAt` with what happens to the tablet after each opening; tells the openings, the lines logged, and who is there. */
async function openAsCarol(tablet, afterwards = () => {}) {
    let opened = 0;
    const lines = await loggedBy(() => actAsAt(tablet, CAROL, async () => {
        opened++;
        await tablet.goto('/walls/1');
        await afterwards(opened);
    }));
    return { opened, lines, member: tablet.member === CAROL.id };
}

for (const sign of SIGNS) {
    test(`a member lost is picked once more in WebKit, never in Chromium, after "${sign.slice(0, 60)}"`, async () => {
        const tablet = new StandInTablet();
        const seen = await openAsCarol(tablet, opened => {
            if (opened === 1) {
                tablet.loseMember();
                tablet.says(sign);
            }
        });

        expect(seen).toEqual(isWebKit()
            ? { opened: 2, lines: [LINE], member: true }
            : { opened: 1, lines: [], member: false });
    });
}

test('a sign that comes three seconds after the loss still counts', async () => {
    test.skip(!isWebKit(), 'the crash is WebKit\'s');
    const tablet = new StandInTablet();
    const seen = await openAsCarol(tablet, opened => {
        if (opened === 1) {
            tablet.loseMember();
            setTimeout(() => tablet.says(SIGN), 3000);
        }
    });

    expect(seen).toEqual({ opened: 2, lines: [LINE], member: true });
});

test('a member lost without a sign of the crash stays lost', async () => {
    const tablet = new StandInTablet();
    const seen = await openAsCarol(tablet, () => tablet.loseMember());

    expect(seen).toEqual({ opened: 1, lines: [], member: false });
});

test('a member lost while the storage only says that it is closing stays lost', async () => {
    const tablet = new StandInTablet();
    const seen = await openAsCarol(tablet, () => {
        tablet.loseMember();
        tablet.says(CLOSING);
    });

    expect(seen).toEqual({ opened: 1, lines: [], member: false });
});

test('a sign of the crash alone repeats nothing', async () => {
    const tablet = new StandInTablet();
    const seen = await openAsCarol(tablet, () => tablet.says(SIGN));

    expect(seen).toEqual({ opened: 1, lines: [], member: true });
});

test('a member lost again after the second time stays lost', async () => {
    test.skip(!isWebKit(), 'the crash is WebKit\'s');
    const tablet = new StandInTablet();
    const seen = await openAsCarol(tablet, () => {
        tablet.loseMember();
        tablet.says(SIGN);
    });

    expect(seen).toEqual({ opened: 2, lines: [LINE], member: false });
});

test('the member\'s page failing once, with a sign of the crash but every cookie there, repeats nothing', async () => {
    const tablet = new StandInTablet();
    await tablet.goto('/kiosk/users/somebody');
    const goto = tablet.goto.bind(tablet);
    tablet.goto = async () => {
        tablet.goto = goto;
        tablet.says(SIGN);
        throw new Error('the page did not open');
    };

    await expect(openAsCarol(tablet)).rejects.toThrow('the page did not open');
});

// The act-as form is checked with a session cookie of its own: without it, or with another one, the post is refused.
for (const change of ['lost', 'replaced']) {
    for (const sign of [true, false]) {
        test(`the form's cookie ${change} before the form is sent, ${sign ? 'with' : 'without'} a sign of the crash`, async () => {
            const tablet = new StandInTablet();
            tablet.beforeForm = () => {
                if (change === 'lost') {
                    tablet.loseForm();
                } else {
                    tablet.replaceForm();
                }
                if (sign) {
                    tablet.says(SIGN);
                }
            };
            const opening = openAsCarol(tablet);

            if (sign && isWebKit()) {
                expect(await opening).toEqual({ opened: 1, lines: [LINE], member: true });
            } else {
                await expect(opening).rejects.toThrow('toBe');
            }
        });
    }
}
