// The harness itself: when a crash of WebKit takes the member a tablet acts as, `actAsAt` acts as them once more. A member
// lost without a sign of the crash, or in Chromium, stays lost and fails the test: it may be the app's own fault.
import { test, expect } from '../harness/fixtures.mjs';
import { registerKiosk, actAsAt } from '../harness/kiosk.mjs';

const SIGN = 'UnknownError: An internal error was encountered in the Indexed Database server';
const LINE = '[member lost] after a crash of WebKit, acting as the member once more';

const loseMember = page => page.context().clearCookies({ name: '.AspNetCore.Cookies' });
const showSign = page => page.evaluate(text => console.warn(text), SIGN);

/** Runs `actAsAt` with what happens to the browser after each opening; tells the openings, the lines logged, and who is there. */
async function openAsCarol(page, world, afterwards) {
    const wall = `/walls/${world.walls.alpha.id}`;
    await registerKiosk(page, world.kioskToken);
    const lines = [];
    const log = console.log;
    console.log = text => lines.push(String(text).split(':')[0]);
    let opened = 0;
    try {
        await actAsAt(page, world.users.carol, async () => {
            opened++;
            await page.goto(wall);
            await afterwards(opened);
        });
    } finally {
        console.log = log;
    }
    await page.goto(wall);
    const member = await page.evaluate(id => document.body.dataset.bwUser === id, world.users.carol.id);
    return { opened, lines, member };
}

test('a member lost with a sign of the crash is picked once more in WebKit, never in Chromium', async ({ page, world, browserName }) => {
    const seen = await openAsCarol(page, world, async opened => {
        if (opened === 1) {
            await loseMember(page);
            await showSign(page);
        }
    });

    expect(seen).toEqual(browserName === 'webkit'
        ? { opened: 2, lines: [LINE], member: true }
        : { opened: 1, lines: [], member: false });
});

test('a member lost without a sign of the crash stays lost', async ({ page, world }) => {
    const seen = await openAsCarol(page, world, () => loseMember(page));

    expect(seen).toEqual({ opened: 1, lines: [], member: false });
});

test('a sign of the crash alone repeats nothing', async ({ page, world }) => {
    const seen = await openAsCarol(page, world, () => showSign(page));

    expect(seen).toEqual({ opened: 1, lines: [], member: true });
});

test('a member lost again after the second time stays lost', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'webkit', 'the crash is WebKit\'s');
    const seen = await openAsCarol(page, world, async () => {
        await loseMember(page);
        await showSign(page);
    });

    expect(seen).toEqual({ opened: 2, lines: [LINE], member: false });
});

test('the member\'s page failing once, with a sign of the crash but every cookie there, repeats nothing', async ({ page, world }) => {
    const goto = page.goto.bind(page);
    page.goto = async (url, ...rest) => {
        if (!url.startsWith('/kiosk/users/')) {
            return goto(url, ...rest);
        }
        page.goto = goto;
        await showSign(page);
        throw new Error('the page did not open');
    };

    await expect(openAsCarol(page, world, async () => {})).rejects.toThrow('the page did not open');
});

// The act-as form is checked with a session cookie of its own: without it, or with another one, the post is refused.
for (const change of ['lost', 'replaced']) {
    for (const sign of [true, false]) {
        test(`the form's cookie ${change} before the form is sent, ${sign ? 'with' : 'without'} a sign of the crash`, async ({ page, world, browserName }) => {
            const context = page.context();
            const request = page.request;
            const post = request.post.bind(request);
            request.post = async (...args) => {
                request.post = post;
                const own = (await context.cookies()).find(c => c.name.includes('Antiforgery'));
                await context.clearCookies({ name: own.name });
                if (change === 'replaced') {
                    await context.addCookies([{ ...own, value: 'another' }]);
                }
                if (sign) {
                    await showSign(page);
                }
                return post(...args);
            };
            const opening = openAsCarol(page, world, async () => {});

            if (sign && browserName === 'webkit') {
                expect(await opening).toEqual({ opened: 1, lines: [LINE], member: true });
            } else {
                await expect(opening).rejects.toThrow('toBe');
            }
        });
    }
}
