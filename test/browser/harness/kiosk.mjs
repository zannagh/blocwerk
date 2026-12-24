// The kiosk steps the browser tests share: registering the context as the seeded wall's tablet, and acting as a member.
import { expect, test } from './fixtures.mjs';
import { crashSeen, isCrash } from './worker.mjs';

export async function registerKiosk(page, token) {
    await page.goto('/oauth-select');
    await page.getByText('Register this device as a wall kiosk').click();
    await page.getByLabel('Kiosk key').fill(token);
    await page.getByRole('button', { name: 'Register kiosk' }).click();
    await page.waitForURL(/\/walls\/[0-9a-f-]{36}/);
}

/**
 * Opens a page on the resting tablet. When WebKit's networking process crashes right then, the navigation itself fails with
 * its internal error. The tablet's own cookie is a lasting one and survives, so the page is opened once more, only in WebKit
 * and only after that error; the log says so (flaky-report.mjs counts it).
 */
export async function openOnTablet(page, url) {
    try {
        await page.goto(url);
    } catch (e) {
        if (test.info().project.name !== 'webkit' || !isCrash(e)) {
            throw e;
        }
        console.log(`[page lost] a crash of WebKit, opening the page once more: ${url}`);
        await page.goto(url);
    }
}

// The act-as form POST, with the antiforgery token of the member's own kiosk page (a member without a PIN gets a
// confirm form; the numpad form would only add `pin`). `formLoaded` is told the cookie the form is checked with.
async function actAs(page, user, formLoaded) {
    await page.goto(`/kiosk/users/${user.id}`);
    const form = page.locator('form[action="/kiosk/act-as"]').first();
    await form.waitFor({ state: 'attached', timeout: 15000 });
    formLoaded(await cookie(page, FORM));
    const antiforgery = await form.locator('input[name="__RequestVerificationToken"]').inputValue();
    const response = await page.request.post('/kiosk/act-as', {
        form: { userId: user.id, pin: '', __RequestVerificationToken: antiforgery }
    });
    expect(response.ok()).toBe(true);
}

const TABLET = 'blocwerk-kiosk';
const MEMBER = '.AspNetCore.Cookies';
const FORM = '.AspNetCore.Antiforgery';

/** The value of the first cookie whose name begins like this; undefined without one or when the jar cannot be read. */
async function cookie(page, name) {
    const jar = await page.context().cookies().catch(() => []);
    return jar.find(c => c.name.startsWith(name))?.value;
}

/**
 * Whether the tablet kept its own, lasting cookie and lost the session cookie `needed` names, in a page that showed a sign
 * of a crash of WebKit. The form's cookie is lost too when the server has handed out another since the form was read. The sign
 * may come a little later: around a crash the page stands still for about 2 s.
 */
async function lostByCrash(page, needed) {
    if (test.info().project.name !== 'webkit') {
        return false;
    }
    const now = await cookie(page, needed.name);
    const replaced = needed.name === FORM && needed.value !== undefined && now !== needed.value;
    if (await cookie(page, TABLET) === undefined || (now !== undefined && !replaced)) {
        return false;
    }
    for (const until = Date.now() + 5000; !crashSeen(page) && Date.now() < until;) {
        await new Promise(resolve => setTimeout(resolve, 100));
    }
    return crashSeen(page);
}

/**
 * Acts as a member and opens a page with `open`, for a test that then relies on the member.
 *
 * When WebKit's networking process crashes, it takes the cookies without a lifetime: the acted-as sign-in, which must not
 * outlive the session on a shared tablet, and the one the act-as form is checked with. The tablet then rests again, as it
 * should, and the test would fail for nothing. So both steps are done once more, but only in WebKit, only when that cookie
 * is gone AND the page showed a sign of the crash, and only once; the log says so (flaky-report.mjs counts it). A member
 * lost without a sign may be the app's fault: nothing is repeated, and the test fails.
 */
export async function actAsAt(page, user, open) {
    for (let again = false; ; again = true) {
        let needed = { name: FORM };
        let failure = null;
        try {
            await actAs(page, user, value => { needed.value = value; });
            needed = { name: MEMBER };
            await open();
        } catch (e) {
            failure = e;
        }
        if (!again && await lostByCrash(page, needed)) {
            console.log(`[member lost] after a crash of WebKit, acting as the member once more: ${page.url()}`);
            continue;
        }
        if (failure) {
            throw failure;
        }
        return;
    }
}
