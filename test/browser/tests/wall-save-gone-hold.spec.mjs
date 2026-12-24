// Two people edit one wall. One deletes holds the other has changed, marked and deleted: the other's Save says so, saves
// everything else and leaves the editor open. In today's editor (Alice's Alpha wall) and in the new one (Wes's Large wall).
import { test, expect, signIn, clickUntil, leaveEditors, leaveCircuit } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const HOLDS = '.editing svg.hold-overlay > [data-hold]';
const ids = page => page.locator(HOLDS).evaluateAll(all => [...new Set(all.map(e => e.dataset.hold))]);
const unsaved = page => page.locator('.batch-save');

const openEditor = async (page, wall) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto(`/walls/${wall.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await expect(page.locator(HOLDS).first()).toBeAttached();
    // The editor opens with a tool until the browser has said which one is stored; a click before that puts it away.
    await expect(page.getByTitle('Add hold (A)')).not.toHaveClass(/is-active/);
};

const pick = async (page, title) => {
    const tool = page.getByTitle(title);
    if (!/is-active/.test(await tool.getAttribute('class'))) {
        await tool.click();
    }

    await expect(tool).toHaveClass(/is-active/);
};

const tap = (page, id) => page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]:not([pointer-events="none"])`).first().dispatchEvent('click');
const save = page => page.getByRole('button', { name: /^Save Changes/ }).click();

/** Holds of this test alone, saved; answers their ids. */
const addHolds = async (page, count) => {
    const before = await ids(page);
    await pick(page, 'Add hold (A)');
    for (let i = 0; i < count; i++) {
        await page.locator('.editing svg.hold-overlay').evaluate((svg, x) => {
            const b = svg.getBoundingClientRect();
            svg.dispatchEvent(new MouseEvent('click', { bubbles: true, clientX: b.x + (b.width * x), clientY: b.y + (b.height * 0.012) }));
        }, 0.2 + (i * 0.15));
        await expect(unsaved(page)).toContainText(`(${i + 1})`);
    }

    await save(page);
    await expect(unsaved(page)).toHaveCount(0);
    await expect.poll(async () => (await ids(page)).filter(id => !before.includes(id)).length).toBe(count);
    return (await ids(page)).filter(id => !before.includes(id));
};

const remove = async (page, holds) => {
    await pick(page, 'Delete hold (D)');
    for (const id of holds) {
        await tap(page, id);
        await expect(page.locator(`.editing [data-hold="${id}"]`)).toHaveCount(0);
    }
};

const kind = (page, name) => page.locator('.bw-toolbar-row .opt-btn').filter({ hasText: new RegExp(`^${name}$`) });

for (const [face, user, wall] of [["today's editor", 'alice', 'alpha'], ['the new editor', 'wes', 'large']]) {
    test(`${face}: holds somebody else removed do not keep the rest from being saved`, async ({ page, world }) => {
        test.slow();
        const place = world.walls[wall];
        await signIn(page, world.users[user], '/walls');
        await openEditor(page, place);
        const [changed, marked, deleted, kept] = await addHolds(page, 4);

        const other = await page.context().newPage();
        await openEditor(other, place);
        await remove(other, [changed, marked, deleted]);
        await save(other);
        await expect(unsaved(other)).toHaveCount(0);
        await leaveCircuit(other);
        await expect(other).toHaveURL(/\/walls$/);
        await other.close();

        await pick(page, 'Select / Move (M)');
        await tap(page, changed);
        await kind(page, 'Foot').click();
        await tap(page, marked);
        await page.getByTitle(/^Flag this hold as changed/).click();
        await tap(page, kept);
        await kind(page, 'Foot').click();
        await remove(page, [deleted]);
        await expect(unsaved(page)).toContainText('(4)');
        await save(page);

        await expect(page.locator('.toast-msg')).toContainText(
            '3 holds without a name were removed by someone else meanwhile, so your changes to them are gone.');
        await expect(unsaved(page)).toHaveCount(0);
        const left = await ids(page);
        expect(left).toContain(kept);
        expect(left.filter(id => [changed, marked, deleted].includes(id))).toEqual([]);

        // The change to the hold that is still there was saved, and the editor goes on.
        await openEditor(page, place);
        await pick(page, 'Select / Move (M)');
        await tap(page, kept);
        await expect(kind(page, 'Foot')).toHaveClass(/active/);
        await remove(page, [kept]);
        await save(page);
        await expect(unsaved(page)).toHaveCount(0);
    });
}
