// By design nobody scrolls sideways inside the app: no page and no container (a table, a tab row, a toolbar) is wider
// than the screen at phone and tablet width. Content wraps, stacks or reflows. This visits the app's pages as a signed-in
// user and as the admin and fails on any element that scrolls sideways (overflow-x auto/scroll with more content than
// room), on a page that does, and on any visible element that reaches past the right edge of the screen (content
// clipped by an overflow-x: hidden ancestor). A page counts only if it rendered: its own URL, a main or h1, some text.
//
// Not counted, because panning is the gesture there: the swipe carousels and the zoomed photo and scan viewers (see
// NAVIGATION below).
import { test, expect, signIn, clickUntil, leaveCircuit, leaveEditors } from '../harness/fixtures.mjs';
import { liveWall } from '../harness/box.mjs';
import { setTimeout as sleep } from 'node:timers/promises';

// The create, revise and update pages hold an edit lease. Each is left in its circuit before the next full page load,
// which would abandon the circuit with its lease held, and the gate is idle again before the next spec.
test.afterEach(({ page }) => leaveEditors(page));

const WIDTHS = [375, 768];

// Navigation gestures: elements that scroll or pan sideways on purpose. Each entry is a selector for the element
// itself; what is inside it (a slide's own content) is still checked.
// The viewers pan only once zoomed (the hold picker scales its photo with --zoom, the scale picker's image is 300% wide
// only with .scale-tap-zoomed, the photo viewport is moved by the zoom layers), so their entries below end in a
// zoomed-state test: an unzoomed viewer that overflows still counts.
const NAVIGATION = [
    '.wall-carousel', // the panel carousel on a wall page: a swipe between photos
    '.beta-strip', // the beta-video strip on a boulder page: a swipe between clips
    '.photo-viewport', // the zoomable wall photo: panning inside the photo
    '.picker-viewport:has(.photo-picker[style*="--zoom"])', // the hold picker, once zoomed
    '.scale-tap-frame.scale-tap-zoomed' // the scale picker's photo, once zoomed
];

/** Pages as `[name, path(world), who]`. `who` is a user key of the seed. Every one is read-only. */
const PAGES = [
    ['about', () => '/about', 'alice'],
    ['walls', () => '/walls', 'alice'],
    ['wall-alpha', w => `/walls/${w.walls.alpha.id}`, 'alice'],
    ['wall-beta (long boulder list)', w => `/walls/${w.walls.beta.id}`, 'alice'],
    ['wall-model 3d', w => `/walls/${w.walls.model.id}/3d`, 'theo'],
    ['wall-alpha 3d', w => `/walls/${w.walls.alpha.id}/3d`, 'alice'],
    ['wall-alpha boulder', w => `/walls/${w.walls.alpha.id}/boulders/${w.walls.alpha.boulder}`, 'alice'],
    ['wall-alpha boulder variants', w => `/walls/${w.walls.alpha.id}/boulders/${w.walls.alpha.boulder}/variants`, 'alice'],
    ['wall-alpha boulder revise', w => `/walls/${w.walls.alpha.id}/boulders/${w.walls.alpha.boulder}/revise`, 'alice'],
    ['wall-alpha create boulder', w => `/walls/${w.walls.alpha.id}/boulders/create`, 'alice'],
    ['wall-alpha update', w => `/walls/${w.walls.alpha.id}/update`, 'alice'],
    ['wall-alpha look-over', w => `/walls/${w.walls.alpha.id}/look-over`, 'alice'],
    ['wall-alpha markers plan', w => `/walls/${w.walls.alpha.id}/markers/plan`, 'alice'],
    ['wall-alpha shared', w => `/walls/${w.walls.alpha.id}/shared/${w.shareToken}`, 'alice'],
    ['wall-wide boulder (two panels)', w => `/walls/${w.multiPanel.wallId}/boulders/${w.multiPanel.boulder}`, 'pia'],
    ['wall-styled', w => `/walls/${w.walls.styled.id}`, 'stella'],
    ['wall-members', w => `/walls/${w.walls.members.id}`, 'rhea'],
    ['wall-social', w => `/walls/${w.walls.social.id}`, 'erin'],
    ['wall-landing', w => `/walls/${w.walls.landing.id}`, 'lena'],
    ['create wall', () => '/walls/create', 'alice'],
    ['profile', () => '/profile', 'alice'],
    ['profile of another user', w => `/profile/${w.users.carol.id}`, 'alice'],
    ['activity', () => '/activity', 'erin'],
    ['session', () => '/session', 'alice'],
    ['api keys', () => '/settings/api-keys', 'alice'],
    ['delete account', () => '/settings/delete-account', 'alice'],
    ['guides', () => '/guides', 'alice'],
    ['guide angle wedge', () => '/guides/homewalls/angle-wedge', 'alice'],
    ['guide volumes', () => '/guides/homewalls/volumes', 'alice'],
    ['keyboard help', () => '/help/keyboard', 'alice'],
    ['tools', () => '/tools', 'alice'],
    ['hangboard', () => '/training/hangboard', 'alice'],
    ['pull-ups', () => '/training/pullups', 'alice'],
    ['whats new', () => '/whats-new', 'alice'],
    ['privacy', () => '/privacy', 'alice'],
    ['kiosk users', () => '/kiosk/users', 'alice'],
    ['kiosk pair', () => '/kiosk/pair', 'alice'],
    ['device link', () => '/device-link', 'alice'],
    ['gyms', () => '/gyms', 'alice'],
    ['add a gym', () => '/gyms/create', 'tara'],
    ['administration', () => '/administration', 'tara'],
    ['administration db stats', () => '/administration/db-stats', 'tara'],
    ['administration earlier photos', () => '/administration/earlier-photos', 'tara'],
    ['administration jobs', () => '/administration/jobs', 'tara'],
    ['administration runners', () => '/administration/runners', 'tara'],
    ['administration wall training', () => '/administration/wall-training', 'tara'],
    ['wall training', () => '/wall-training', 'tara']
];

/** Dialogs as `[name, path(world), who, open(page)]`: the page, then what opens the dialog. */
const DIALOGS = [
    ['score info', () => '/activity', 'erin', page => clickUntil(
        page.getByRole('button', { name: /How the boulder score/ }), () => expect(page.getByRole('dialog')).toBeVisible({ timeout: 1500 }))],
    ['where are you climbing', () => '/activity', 'erin', async page => {
        await clickUntil(page.locator('.btn-add-training'), () => expect(page.locator('.training-dropdown')).toBeVisible({ timeout: 1500 }));
        await page.getByRole('button', { name: 'Start session' }).click();
        await expect(page.getByRole('dialog')).toBeVisible();
    }],
    ['kiosk mode on a wall', w => `/walls/${w.walls.beta.id}`, 'alice', page => clickUntil(
        page.getByRole('button', { name: /Use Kiosk mode on this wall/ }), () => expect(page.getByRole('dialog')).toBeVisible({ timeout: 1500 }))]
];

// Pages that still scroll sideways at one of the widths, to be fixed: the test is skipped (not hidden) until then.
// `name -> why`. Empty means the app is clean.
const KNOWN = {};

/** Everything on the page that scrolls sideways, as `selector (scrollWidth > clientWidth)`, plus the page itself. */
function findOverflow(navigation) {
    const describe = el => {
        const id = el.id ? `#${el.id}` : '';
        const cls = typeof el.className === 'string' ? el.className.trim().split(/\s+/).filter(Boolean).slice(0, 3).map(c => `.${c}`).join('') : '';
        return `${el.tagName.toLowerCase()}${id}${cls}`;
    };
    const found = [];
    const root = document.scrollingElement;
    if (root.scrollWidth - root.clientWidth > 1) {
        found.push(`PAGE (scrollWidth ${root.scrollWidth} > ${root.clientWidth})`);
    }
    for (const el of document.querySelectorAll('body *')) {
        if (el.matches(navigation.join(','))) {
            continue;
        }
        const style = getComputedStyle(el);
        const scrolls = ['auto', 'scroll', 'overlay'].includes(style.overflowX);
        if (scrolls && el.scrollWidth - el.clientWidth > 1 && el.clientWidth > 0 && style.visibility !== 'hidden') {
            found.push(`${describe(el)} (scrollWidth ${el.scrollWidth} > ${el.clientWidth})`);
        }
    }
    // Visible spill: something drawn past the right edge, which an overflow-x: hidden ancestor may be clipping. What sits
    // inside a navigation element (a carousel's other slides) is meant to be off screen.
    const nav = navigation.join(',');
    for (const el of document.querySelectorAll('body *')) {
        if (el.closest(nav) || !el.checkVisibility({ visibilityProperty: true, opacityProperty: true })) {
            continue;
        }
        const r = el.getBoundingClientRect();
        const fixedOrOffCanvas = getComputedStyle(el).position === 'fixed';
        if (r.width > 0 && r.height > 0 && r.right > window.innerWidth + 1 && !fixedOrOffCanvas) {
            found.push(`${describe(el)} spills (right ${Math.round(r.right)} > ${window.innerWidth})`);
        }
    }
    return found;
}

/** Fails unless the page rendered: its own URL (not a sign-in or error page), a main or h1 in view, and real content. */
async function expectRendered(page, path) {
    expect(new URL(page.url()).pathname, 'the page stayed on its URL').toBe(path.split('?')[0]);
    const read = () => page.evaluate(() => {
        const head = document.querySelector('main, h1');
        const heading = document.querySelector('h1');
        return {
            headVisible: !!head && head.checkVisibility(),
            heading: heading ? heading.textContent.trim() : '',
            text: (document.querySelector('main') ?? document.body).innerText.trim().length
        };
    });
    // A wall's page is filled by the live page, which a slow start brings late: that is what is waited for.
    if (/^\/walls\/[0-9a-f-]{36}$/.test(path)) {
        await liveWall(page);
    }
    // Other pages fill in after their circuit connects too, so the content is waited for, a few seconds at most.
    await expect.poll(async () => (await read()).text, { message: 'some content on the page', timeout: 8000 }).toBeGreaterThan(20);
    const seen = await read();
    expect(seen.headVisible, 'a main or h1 is visible').toBe(true);
    expect(seen.heading, 'an error or sign-in heading').not.toMatch(/not found|404|access denied|sign in|error/i);
}

async function settle(page) {
    await page.waitForLoadState('load');
    await page.waitForLoadState('networkidle').catch(() => undefined);
    await sleep(600);
}

for (const [name, pathOf, who] of PAGES) {
    test(`no sideways scrolling: ${name}`, async ({ page, world }) => {
        test.fixme(name in KNOWN, KNOWN[name]);
        const path = pathOf(world);
        await signIn(page, world.users[who]);
        const offenders = [];
        for (const width of WIDTHS) {
            await page.setViewportSize({ width, height: 800 });
            await page.goto(path);
            await settle(page);
            await expectRendered(page, path);
            for (const found of await page.evaluate(findOverflow, NAVIGATION)) {
                offenders.push(`${width}px ${found}`);
            }
            await leaveCircuit(page);
        }
        expect(offenders, `${path} scrolls sideways`).toEqual([]);
    });
}

for (const [name, pathOf, who, open] of DIALOGS) {
    test(`no sideways scrolling: dialog ${name}`, async ({ page, world }) => {
        test.fixme(`dialog ${name}` in KNOWN, KNOWN[`dialog ${name}`]);
        const path = pathOf(world);
        await signIn(page, world.users[who]);
        const offenders = [];
        for (const width of WIDTHS) {
            await page.setViewportSize({ width, height: 800 });
            await page.goto(path);
            await settle(page);
            await open(page);
            await expectRendered(page, path);
            for (const found of await page.evaluate(findOverflow, NAVIGATION)) {
                offenders.push(`${width}px ${found}`);
            }
            await leaveCircuit(page);
        }
        expect(offenders, `${name} scrolls sideways`).toEqual([]);
    });
}

// The activity graph's cells are about 5 px wide on a phone: a tap on one still opens its day.
test('activity graph: a tap on a cell at 375 px opens that day', async ({ page, world }) => {
    await signIn(page, world.users.erin, '/activity');
    await page.setViewportSize({ width: 375, height: 800 });
    await page.goto('/activity');
    await settle(page);
    const cell = page.locator('.grid-cell:not(.legend-cell)').nth(100);
    await cell.scrollIntoViewIfNeeded();
    const box = await cell.boundingBox();
    expect(box.width, 'a phone cell is still more than 3 px').toBeGreaterThan(3);
    await clickUntil(cell, () => expect(page.locator('.day-summary')).toBeVisible({ timeout: 1500 }));
});

// The check itself: it must see a sideways scroller, a spill clipped by overflow-x: hidden, and skip a navigation element.
test('the check sees scrollers and clipped spill, and skips navigation', async ({ page }) => {
    await page.setViewportSize({ width: 375, height: 800 });
    await page.setContent(`<body style="margin:0"><main><h1>x</h1>
        <div id="scroller" style="overflow-x:auto;width:200px"><div style="width:500px">wide</div></div>
        <div style="overflow-x:hidden;width:200px"><div id="clipped" style="width:200px;margin-left:300px">clipped</div></div>
        <div class="wall-carousel" style="overflow-x:auto;width:200px"><div style="width:500px">slides</div></div></main></body>`);
    const found = (await page.evaluate(findOverflow, NAVIGATION)).join('\n');
    expect(found).toContain('div#scroller');
    expect(found).toContain('div#clipped spills');
    expect(found).not.toContain('wall-carousel');
});
