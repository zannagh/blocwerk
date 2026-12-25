// The cookie note, not answered yet, while a wall is edited: on a phone it lies at the bottom of the screen and the
// editor's tools stand on it, with a home indicator and without; on a wide screen too. OK gives the room back. The old
// editor's docked tools are looked at with BW_OLD_EDITOR=true only.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { switchOnTess } from '../harness/wall-training.mjs';

const OLD = process.env.BW_OLD_EDITOR === 'true';
const EDITORS = [
    { name: 'the old editor on a phone', old: true, size: { width: 390, height: 844 }, user: 'alice', wall: 'alpha', tools: '.bw-toolbar.docked-bottom' },
    { name: 'the new editor on a phone', size: { width: 390, height: 844 }, user: 'wes', wall: 'large', tools: '.wall-tools' },
    { name: 'the new editor on a wide screen', size: { width: 1280, height: 900 }, user: 'wes', wall: 'large', tools: '.wall-tools' },
];

test.afterEach(({ page }) => leaveEditors(page));

/** Where the note and the tools are, from the bottom of the screen, and which of the tools a finger does not meet. */
const places = (page, tools) => page.evaluate(selector => {
    const note = document.querySelector('.bw-consent')?.getBoundingClientRect();
    const bar = document.querySelector(selector), r = bar.getBoundingClientRect();
    const covered = [...bar.querySelectorAll('button')].filter(b => {
        const at = b.getBoundingClientRect(), y = at.y + (at.height / 2);
        return b.checkVisibility() && y < r.bottom && y > r.top && !b.contains(document.elementFromPoint(at.x + (at.width / 2), y));
    });
    return {
        noteBottom: note ? Math.round(innerHeight - note.bottom) : null,
        // The script rounds the note's height up: less than a pixel is no gap.
        betweenThem: note ? Math.floor(note.top - r.bottom + 0.01) : null,
        toolsBottom: Math.round(innerHeight - r.bottom),
        padding: parseFloat(getComputedStyle(bar).paddingBottom),
        covered: covered.map(b => (b.getAttribute('aria-label') || b.title || b.textContent).trim()),
    };
}, tools);

for (const { name, old = false, size, user, wall, tools } of EDITORS) {
    test(`the cookie note covers none of the tools of ${name}`, async ({ page, world }) => {
        test.skip(old !== OLD, old ? 'only the old editor, BW_OLD_EDITOR=true' : 'only the new editor');
        await page.setViewportSize(size);
        await signIn(page, world.users[user], `/walls/${world.walls[wall].id}`);
        const note = page.locator('.bw-consent');
        await expect(note).toBeVisible();
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator(tools)).toBeVisible({ timeout: 1500 }));

        // Playwright has no home indicator: its height is given through the token that carries it.
        for (const indicator of [0, 34]) {
            await page.evaluate(px => document.documentElement.style.setProperty('--bw-safe-bottom', `${px}px`), indicator);
            // Polled: bottom-banners.js measures the note a moment after it appears.
            await expect.soft.poll(() => places(page, tools), { message: `an indicator of ${indicator} px`, timeout: 5000 })
                .toMatchObject({ noteBottom: 8 + indicator, betweenThem: 0, covered: [] });
            expect.soft((await places(page, tools)).padding, 'the tools keep no room for an indicator below the note').toBeLessThanOrEqual(8);
        }

        await note.getByRole('button', { name: 'OK' }).click();
        await expect(note).toBeHidden();
        await expect.poll(() => places(page, tools)).toMatchObject({ toolsBottom: 0, covered: [] });
        expect((await places(page, tools)).padding, 'without the note the tools keep clear of the indicator').toBeGreaterThanOrEqual(34);
    });
}

test("the last button of a training photo's page can be pressed above the docked tools, with the note and without", async ({ page, world }) => {
    // In the new editor nothing is docked on that page: its tools are in the window.
    test.skip(!OLD, 'only the old editor, BW_OLD_EDITOR=true');
    await page.setViewportSize({ width: 390, height: 664 });
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: 'Seeded photo' }).click();
    await expect(page.locator('.bw-toolbar.docked-bottom')).toBeVisible();
    const note = page.locator('.bw-consent');
    await expect(note).toBeVisible();
    // The page's last button: measured below, so it has to be there.
    await expect(page.getByRole('button', { name: 'Delete project' })).toBeVisible();
    for (const shown of [true, false]) {
        if (!shown) {
            await note.getByRole('button', { name: 'OK' }).click();
            await expect(note).toHaveCount(0);
        }

        // Above the tools, and not in a gap somewhere below them.
        await expect.poll(() => page.evaluate(() => {
            window.scrollTo(0, document.documentElement.scrollHeight);
            const last = [...document.querySelectorAll('.wall-training button')].at(-1);
            const tools = document.querySelector('.bw-toolbar.docked-bottom');
            // Not there, as while the page is drawn anew: asked again, where an error would end the test.
            return last && tools ? tools.getBoundingClientRect().top - last.getBoundingClientRect().bottom : -1;
        }), { message: `room above the tools, note ${shown ? 'shown' : 'answered'}` }).toBeGreaterThan(8);
        await page.getByRole('button', { name: 'Delete project' }).click({ timeout: 5000 });
        await page.getByRole('button', { name: 'Cancel', exact: true }).click({ timeout: 5000 });
        await expect(page.getByRole('button', { name: 'Delete project' })).toBeVisible();
    }
});
