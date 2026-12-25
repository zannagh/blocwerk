// Leaving the wall editor with unsaved hold changes asks first, in today's editor (Alice's wall) and in the new one (Wes's
// Large wall): by its cross, a link, the browser's back button and a reload. Without changes nothing asks.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { pickTool, discardChanges, leaveEditor } from '../harness/wall-wide.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const question = page => page.getByRole('dialog', { name: 'Discard unsaved hold changes?' });
const toolbar = page => page.locator('.bw-toolbar');
const unsaved = page => page.locator('.batch-save');
const stay = page => question(page).getByRole('button', { name: 'Cancel' }).click();
const go = page => question(page).getByRole('button', { name: 'Discard & leave' }).click();

/** From the list of walls, so that there is a page to go back to; the editor open. */
const openEditor = async (page, user, wall) => {
    await signIn(page, user, '/walls');
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    const card = page.locator(`a[href="/walls/${wall.id}"]`).first();
    await clickUntil(card, () => expect(page).toHaveURL(new RegExp(`/walls/${wall.id}`), { timeout: 1500 }));
    await clickUntil(page.getByTitle('Edit wall'), () => expect(toolbar(page)).toBeVisible({ timeout: 1500 }));
};

/** A new hold in the working copy only; no test here saves it. The browser guards it once it has the second entry. */
const change = async page => {
    const entries = await page.evaluate(() => history.length);
    const add = page.locator('.bw-toolbar button[title="Add hold (A)"]');
    // The editor opens with this tool until the browser has said that none is stored; a click before that puts it away.
    await expect(add).not.toHaveClass(/is-active/);
    await pickTool(page, 'Add hold');
    await page.locator('.editing svg.hold-overlay').evaluate(svg => {
        const b = svg.getBoundingClientRect();
        svg.dispatchEvent(new MouseEvent('click', { bubbles: true, clientX: b.x + (b.width * 0.5), clientY: b.y + (b.height * 0.5) }));
    });
    await expect(unsaved(page)).toContainText('(1)');
    await expect.poll(() => page.evaluate(() => history.length)).toBe(entries + 1);
};

const still = async (page, wall) => {
    await expect(question(page)).toHaveCount(0);
    await expect(page).toHaveURL(new RegExp(`/walls/${wall.id}`));
    await expect(unsaved(page)).toContainText('(1)');
};

/** Follows a link of the app, as a click on it does. */
const follow = (page, href) => page.evaluate(to => {
    const link = document.createElement('a');
    link.href = to;
    document.body.append(link);
    link.click();
    link.remove();
}, href);

for (const [face, user, wall] of [['today\'s editor', 'alice', 'alpha'], ['the new editor', 'wes', 'large']]) {
    test(`${face}: the cross, a link and the back button ask before they drop changes`, async ({ page, world }) => {
        const place = world.walls[wall];
        await openEditor(page, world.users[user], place);
        await change(page);

        await leaveEditor(page);
        await stay(page);
        await still(page, place);

        await follow(page, '/walls');
        await stay(page);
        await still(page, place);

        await page.evaluate(() => history.back());
        await stay(page);
        await still(page, place);

        // Once more while the question is open: it is still one question.
        await page.evaluate(() => history.back());
        await expect(question(page)).toBeVisible();
        await page.evaluate(() => history.back());
        await page.waitForTimeout(300);
        await expect(question(page)).toHaveCount(1);
        await go(page);
        await expect(page).toHaveURL(/\/walls\/?$/);
        await expect(toolbar(page)).toHaveCount(0);
    });

    test(`${face}: a reload asks`, async ({ page, world }) => {
        const place = world.walls[wall];
        await openEditor(page, world.users[user], place);
        await change(page);
        const asked = [];
        page.on('dialog', async dialog => {
            asked.push(dialog.type());
            await dialog.dismiss();
        });
        await page.evaluate(() => { setTimeout(() => location.reload(), 0); });
        await expect.poll(() => asked).toEqual(['beforeunload']);
        await still(page, place);

        // Discarded, there is nothing to ask about: the cross leaves at once, a reload loads, and back is one step.
        await discardChanges(page);
        await expect(unsaved(page)).toHaveCount(0);
        await leaveEditor(page);
        await expect(toolbar(page)).toHaveCount(0);
        await page.reload();
        await expect(page.getByTitle('Edit wall')).toBeVisible();
        await page.goBack();
        await expect(page).toHaveURL(/\/walls\/?$/);
        expect(asked).toEqual(['beforeunload']);
    });
}

test('a link followed in spite of it goes there, and back leads to the wall in one step', async ({ page, world }) => {
    const wall = world.walls.alpha;
    await openEditor(page, world.users.alice, wall);
    await change(page);
    await follow(page, '/activity');
    await go(page);
    await expect(page).toHaveURL(/\/activity/);
    await page.goBack();
    await expect(page).toHaveURL(new RegExp(`/walls/${wall.id}`));
    await page.goBack();
    await expect(page).toHaveURL(/\/walls\/?$/);
});

test('a link followed right after the changes were discarded stays where it leads', async ({ page, world }) => {
    const wall = world.walls.alpha;
    await openEditor(page, world.users.alice, wall);
    await change(page);
    // In the page, so that nothing lies between the two. afterEach asks whether the editor's session has ended.
    await page.evaluate(() => new Promise(done => {
        new MutationObserver((_, seen) => {
            if (!document.querySelector('.batch-save')) {
                seen.disconnect();
                const link = document.createElement('a');
                link.href = '/activity';
                document.body.append(link);
                setTimeout(() => { link.click(); link.remove(); done(); }, 0);
            }
        }).observe(document.body, { childList: true, subtree: true });
        document.querySelector('.batch-discard').click();
    }));
    await expect(page).toHaveURL(/\/activity/);
    await page.waitForTimeout(700);
    await expect(page).toHaveURL(/\/activity/);
    await expect(toolbar(page)).toHaveCount(0);
});

test('the cross leaves once the changes are discarded in the question', async ({ page, world }) => {
    await openEditor(page, world.users.alice, world.walls.alpha);
    await change(page);
    await page.getByTitle('Exit edit mode').click();
    await go(page);
    await expect(toolbar(page)).toHaveCount(0);
    await expect(page).toHaveURL(new RegExp(`/walls/${world.walls.alpha.id}`));

    // What was thrown away is gone, and the next visit to the editor asks about nothing.
    await page.getByTitle('Edit wall').click();
    await expect(toolbar(page)).toBeVisible();
    await expect(unsaved(page)).toHaveCount(0);
    await follow(page, '/walls');
    await expect(page).toHaveURL(/\/walls\/?$/);
});
