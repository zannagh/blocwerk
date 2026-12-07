// By design nobody scrolls sideways inside the app: no page and no container (a table, a tab row, a toolbar) is wider
// than the screen at phone and tablet width. Content wraps, stacks or reflows. This visits the app's pages as a signed-in
// user and as the admin and fails on any element that scrolls sideways (overflow-x auto/scroll with more content than
// room) and on a page that does.
//
// Not counted, because panning is the gesture there: the swipe carousels and the zoomed photo and scan viewers (see
// NAVIGATION below).
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { setTimeout as sleep } from 'node:timers/promises';

const WIDTHS = [375, 768];

// Navigation gestures: elements that scroll or pan sideways on purpose. Each entry is a selector for the element
// itself; what is inside it (a slide's own content) is still checked.
const NAVIGATION = [
    '.wall-carousel', // the panel carousel on a wall page: a swipe between photos
    '.beta-strip', // the beta-video strip on a boulder page: a swipe between clips
    '.photo-viewport', '.picker-viewport', '.scale-tap-frame' // zoomed photo viewers: panning inside the photo
];

/** Pages as `[name, path(world), who]`. `who` is a user key of the seed. Every one is read-only. */
const PAGES = [
    ['home', () => '/home', 'alice'],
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
    ['wall-alpha enhance', w => `/walls/${w.walls.alpha.id}/enhance`, 'alice'],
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
    ['profile of another user', w => `/profile/${w.users.bob.id}`, 'alice'],
    ['activity', () => '/activity', 'erin'],
    ['session', () => '/session', 'alice'],
    ['api keys', () => '/settings/api-keys', 'alice'],
    ['delete account', () => '/settings/delete-account', 'alice'],
    ['guides', () => '/guides', 'alice'],
    ['guide angle wedge', () => '/guides/homewalls/angle-wedge', 'alice'],
    ['guide volumes', () => '/guides/homewalls/volumes', 'alice'],
    ['keyboard help', () => '/help/keyboard', 'alice'],
    ['tools', () => '/tools', 'alice'],
    ['image stitcher', () => '/tools/image-stitcher', 'alice'],
    ['hangboard', () => '/training/hangboard', 'alice'],
    ['pull-ups', () => '/training/pullups', 'alice'],
    ['whats new', () => '/whats-new', 'alice'],
    ['privacy', () => '/privacy', 'alice'],
    ['kiosk users', () => '/kiosk/users', 'alice'],
    ['kiosk pair', () => '/kiosk/pair', 'alice'],
    ['device link', () => '/device-link', 'alice'],
    ['administration', () => '/administration', 'tara'],
    ['administration db stats', () => '/administration/db-stats', 'tara'],
    ['administration jobs', () => '/administration/jobs', 'tara'],
    ['administration runners', () => '/administration/runners', 'tara'],
    ['administration wall training', () => '/administration/wall-training', 'tara'],
    ['wall training', () => '/wall-training', 'tara']
];

/** Dialogs as `[name, path(world), who, open(page)]`: the page, then what opens the dialog. */
const DIALOGS = [
    ['score info', () => '/activity', 'erin', page => clickUntil(
        page.getByRole('button', { name: /How the boulder score/ }), () => expect(page.getByRole('dialog')).toBeVisible({ timeout: 1500 }))],
    ['which wall are you on', () => '/activity', 'erin', async page => {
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
    return found;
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
        await signIn(page, world.users[who], path);
        const offenders = [];
        for (const width of WIDTHS) {
            await page.setViewportSize({ width, height: 800 });
            await page.goto(path);
            await settle(page);
            for (const found of await page.evaluate(findOverflow, NAVIGATION)) {
                offenders.push(`${width}px ${found}`);
            }
        }
        expect(offenders, `${path} scrolls sideways`).toEqual([]);
    });
}

for (const [name, pathOf, who, open] of DIALOGS) {
    test(`no sideways scrolling: dialog ${name}`, async ({ page, world }) => {
        test.fixme(`dialog ${name}` in KNOWN, KNOWN[`dialog ${name}`]);
        const path = pathOf(world);
        await signIn(page, world.users[who], path);
        const offenders = [];
        for (const width of WIDTHS) {
            await page.setViewportSize({ width, height: 800 });
            await page.goto(path);
            await settle(page);
            await open(page);
            for (const found of await page.evaluate(findOverflow, NAVIGATION)) {
                offenders.push(`${width}px ${found}`);
            }
        }
        expect(offenders, `${name} scrolls sideways`).toEqual([]);
    });
}
