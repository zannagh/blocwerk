// Every button and field that can be used in the first HTML of a boulder's page, a gym section's page and Activity has
// somebody who answers it. The rest is off until the page is live (UntilLive): a tap on it would be lost. A wall's page has
// none: it says "Loading..." until it is live.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { registerKiosk } from '../harness/kiosk.mjs';
import { openFirstHtml, holdAt } from '../harness/going-live.mjs';

// Who answers before the page is live. Add to this only what works there, with a test that says so.
const ANSWERED = [
    '[data-bw-action]', // logging, marks, stars, comments: offline-actions.js, begun-tap.js
    '.attempt-section select', // the laps, read by the logging buttons and carried over
    '.comment-input', // carried over, read by its button
    '.boulder-focus-tool', // boulder-focus.js alone
    '[data-bw-carry] input', // carried over: early-fields.js, early-fields-pages.spec.mjs
    'form[method="post"] button', // a plain form, sent by the browser
].join(', ');

const unanswered = page => page.locator('.content').evaluate((content, answered) => {
    const usable = 'button:enabled, input:enabled, select:enabled, textarea:enabled, [role="button"], a:not([href])';
    const nameOf = control => (control.getAttribute('aria-label') || control.title || control.textContent).trim().slice(0, 40);
    return Array.from(content.querySelectorAll(usable))
        .filter(control => control.type !== 'hidden' && !control.matches(answered))
        .map(control => `${control.tagName.toLowerCase()}.${control.className} "${nameOf(control)}"`);
}, ANSWERED);

const boulder = (wall, id) => `/walls/${wall}/boulders/${id}`;
const inGym = (world, rest) => `/gyms/${world.gym.id}/${rest}`;
const pages = {
    alice: ({ walls, users }) => ['/walls', '/gyms', '/settings/api-keys', '/profile', '/profile?tab=account', `/profile/${users.carol.id}`, boulder(walls.alpha.id, walls.alpha.boulder)],
    erin: ({ social }) => [boulder(social.wallId, social.live), boulder(social.wallId, social.draft), boulder(social.wallId, social.archived)],
    carol: ({ walls }) => ['/activity', boulder(walls.alpha.id, walls.alpha.boulder)],
    noor: ({ walls }) => [boulder(walls.compare.id, '0b1d0000-0000-4000-8000-00000000f402')],
    hugo: world => ['/activity', `/gyms/${world.gym.id}`, inGym(world, `sections/${world.gym.sections.Slab}`), inGym(world, `sections/${world.gym.sections.Slab}?archive=true`),
        inGym(world, `boulders/${world.gym.boulders.fresh}`), inGym(world, `boulders/${world.gym.boulders.fresh}/edit`), inGym(world, `boulders/${world.gym.boulders.climbed}`)],
    finn: world => [inGym(world, `sections/${world.gym.sections.Slab}`), inGym(world, `boulders/${world.gym.boulders.climbed}`)],
};

async function expectAnswered(page, urls) {
    for (const url of urls) {
        await openFirstHtml(page, url);
        await expect(page.locator('.content .loading'), url).toHaveCount(0);
        await expect(page.getByText("This profile isn't available."), url).toHaveCount(0);
        expect.soft(await unanswered(page), url).toEqual([]);
    }
}

for (const [user, urls] of Object.entries(pages)) {
    test(`every control of the first HTML is answered or off (${user})`, async ({ page, world }) => {
        test.setTimeout(90000);
        await signIn(page, world.users[user], '/walls');
        await expectAnswered(page, urls(world));
    });
}

test('every control of the first HTML is answered or off (wall tablet)', async ({ page, world }) => {
    const { wallId, live, kioskToken } = world.social;
    await registerKiosk(page, kioskToken);
    await expectAnswered(page, [boulder(wallId, live)]);
});

test('every control of the first HTML is answered or off (share link)', async ({ page, world }) => {
    const { id, boulder: shown } = world.walls.alpha;
    await expectAnswered(page, [`${boulder(id, shown)}/shared/${world.shareToken}`]);
});

// What differs between a control's look while it is off and its look once it is on, for all that only wait for the page.
const lookDiffers = page => page.evaluate(() => {
    const looks = ['opacity', 'color', 'backgroundColor', 'backgroundImage', 'borderColor', 'boxShadow', 'filter', 'transform', 'webkitTextFillColor'];
    const groups = Array.from(document.querySelectorAll('.until-live:disabled'));
    const controls = groups.flatMap(g => Array.from(g.querySelectorAll('button, input, select, textarea')))
        // The browser draws a tick box or a radio button paler at once.
        .filter(c => !c.hasAttribute('disabled') && c.checkVisibility() && !['checkbox', 'radio'].includes(c.type));
    const read = () => controls.map(c => { const style = getComputedStyle(c); return looks.map(look => style[look]); });
    const off = read();
    groups.forEach(g => { g.disabled = false; });
    const on = read();
    return { count: controls.length, differ: controls.flatMap((c, i) => looks.flatMap((look, j) => (off[i][j] === on[i][j] ? []
        : [`${c.className} ${look}: ${off[i][j]} -> ${on[i][j]}`]))).slice(0, 10) };
});

async function expectLook(page, url) {
    await openFirstHtml(page, url);
    await page.addStyleTag({ content: '* { transition: none !important; }' });
    // Nothing runs in a part that is closed, so nothing there has a look yet.
    await page.locator('details:has(.until-live)').evaluateAll(all => all.forEach(part => { part.open = true; }));
    if (await page.locator('.until-live:disabled button:not([disabled]):visible').count() === 0) {
        return;
    }
    await holdAt(page, 600);
    const dimmed = await page.locator('.until-live:disabled button:not([disabled], .dot):visible').evaluateAll(all => all.map(b => getComputedStyle(b).opacity));
    expect.soft([...new Set(dimmed)], url).toEqual(['0.6']);
    await holdAt(page, 100);
    const { count, differ } = await lookDiffers(page);
    expect.soft(count, url).toBeGreaterThan(0);
    expect.soft(differ, url).toEqual([]);
}

for (const colorScheme of ['light', 'dark']) {
    test(`what is off until the page is live looks as ever for half a second, then dims (${colorScheme})`, async ({ page, world }) => {
        test.setTimeout(120000);
        await page.emulateMedia({ colorScheme });
        // Erin's draft has no holds, so its Publish is off for a reason of its own. This one only waits for the page. First,
        // because its list comes with the live page, and from the first expectLook on no page goes live.
        await signIn(page, world.users.vera, `/walls/${world.walls.variants.id}?view=boulders&style=all`);
        await page.locator('.boulder-card', { hasText: 'Family draft' }).first().click();
        await expect(page.locator('.btn-publish')).toBeEnabled();
        await expectLook(page, page.url());
        for (const user of ['alice', 'erin', 'hugo']) {
            await signIn(page, world.users[user], '/walls');
            for (const url of pages[user](world)) {
                await expectLook(page, url);
            }
        }
        await expectLook(page, '/session/past');
    });

    test(`the pages before the sign-in look as ever for half a second too, then dim (${colorScheme})`, async ({ page }) => {
        await page.emulateMedia({ colorScheme });
        for (const url of ['/signup', '/forgot-password', '/reset-password']) {
            await expectLook(page, url);
            await expect(page.locator('.until-live button'), url).toHaveCount(1);
        }
    });
}
