// Two holds overlap, the small one saved first and the large one last: the small one lies on top, so a tap picks it. In
// today's editor (Pam's Busy wall) and in the new one (Wes's Large wall). The order itself is in HoldStackOrderTests.cs.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const HOLDS = '.editing svg.hold-overlay > [data-hold]';
const AT = { x: 0.52, y: 0.3 };
const ids = page => page.locator(HOLDS).evaluateAll(all => [...new Set(all.map(e => e.dataset.hold))]);
const shape = (page, id) => page.locator(`${HOLDS}[data-hold="${id}"]:not([pointer-events="none"])`).first();
const unsaved = page => page.locator('.batch-save');

const openEditor = async (page, wall) => {
    await page.goto(`/walls/${wall.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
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

const save = async page => {
    await page.getByRole('button', { name: /^Save Changes/ }).click();
    await expect(unsaved(page)).toHaveCount(0);
};

/** Saves the one new hold; answers the id it has from then on, which is another than before. */
const saveNew = async (page, before) => {
    await save(page);
    const added = async () => (await ids(page)).filter(id => !before.includes(id));
    await expect.poll(async () => (await added()).length).toBe(1);
    return (await added())[0];
};

/** A new hold of that size (thousandths of the photo) at the test's place; answers its id. Not saved yet. */
const addHold = async (page, size) => {
    const before = await ids(page);
    await pick(page, 'Add hold (A)');
    await page.locator('.editing svg.hold-overlay').evaluate((svg, at) => {
        const b = svg.getBoundingClientRect();
        svg.dispatchEvent(new MouseEvent('click', { bubbles: true, clientX: b.x + (b.width * at.x), clientY: b.y + (b.height * at.y) }));
    }, AT);
    await expect(unsaved(page)).toContainText('(1)');
    const [id] = (await ids(page)).filter(other => !before.includes(other));
    await pick(page, 'Select / Move (M)');
    await shape(page, id).dispatchEvent('click');
    await expect(shape(page, id)).toHaveAttribute('stroke', '#ffffff');
    await page.locator('.option-group', { hasText: 'Size:' }).locator('input[type="range"]').fill(String(size));
    return id;
};

/** The hold the browser meets at the middle of a hold. */
const met = (page, id) => shape(page, id).evaluate(e => {
    e.scrollIntoView({ block: 'center' });
    const r = e.getBoundingClientRect();
    return document.elementFromPoint(r.x + (r.width / 2), r.y + (r.height / 2))?.dataset.hold;
});

for (const [face, user, wall] of [["today's editor", 'pam', 'busy'], ['the new editor', 'wes', 'large']]) {
    test(`${face}: a small hold under a large one that was saved later is the one a tap picks`, async ({ page, world }) => {
        test.slow();
        await page.setViewportSize({ width: 1280, height: 900 });
        await signIn(page, world.users[user], '/walls');
        await openEditor(page, world.walls[wall]);
        const first = await ids(page);
        const small = await saveNew(page, [...first, await addHold(page, 5)]);
        const second = await ids(page);
        const unsavedLarge = await addHold(page, 40);
        expect(await met(page, small), 'a new hold is on top until it is saved').toBe(unsavedLarge);
        const large = await saveNew(page, [...second, unsavedLarge]);
        await expect.poll(() => met(page, small), 'saved, it goes to its place').toBe(small);

        await openEditor(page, world.walls[wall]);
        await pick(page, 'Select / Move (M)');
        expect(await met(page, small)).toBe(small);
        const box = await shape(page, small).boundingBox();
        await page.mouse.click(box.x + (box.width / 2), box.y + (box.height / 2));
        await expect(shape(page, small)).toHaveAttribute('stroke', '#ffffff');
        await expect(shape(page, large)).not.toHaveAttribute('stroke', '#ffffff');

        await pick(page, 'Delete hold (D)');
        for (const id of [small, large]) {
            await shape(page, id).dispatchEvent('click');
            await expect(page.locator(`.editing [data-hold="${id}"]`)).toHaveCount(0);
        }

        await save(page);
    });
}
