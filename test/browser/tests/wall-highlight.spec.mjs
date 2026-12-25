// The new wall editor's highlight "Changes" on Wes's Large wall: chosen in the Layers panel, narrowed by a chip, walked
// through hold by hold. Choosing sends nothing to the server; only a step does, which selects the hold there.
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { openPhoneEditor, closeMenu, pickHold, card, cardButton, showChanges } from '../harness/wall-phone.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const canvas = page => page.locator('.editing .wall-dark');
const chip = (page, kind) => page.locator(`.wall-chip[data-only="${kind}"]`);
const walk = page => page.locator('.wall-walk');
const place = page => walk(page).locator('b');           // compared whole: '18 of 20' contains '8 of 20'
const kindsOf = page => canvas(page).evaluate(c => JSON.parse(c.dataset.kinds));

const openEditor = async (page, world, size) => {
    const sent = [];
    // Without pings, and without the note that somebody is active, which goes out with the first press after a pause, whatever is pressed.
    page.on('websocket', ws => ws.on('framesent', f => {
        const text = f.payload.toString('latin1').replace(/[^ -~]+/g, ' ');
        if (f.payload.length > 3 && !text.includes(' OnUserInput ')) {
            sent.push(text);
        }
    }));
    await page.setViewportSize(size);
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
    await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
    return sent;
};

/** In the toolbar, or on a phone the round button on the photo, which is away while the panel is open. */
const layersButton = page => page.locator('[title="Layers and highlights"], .wall-float[aria-label="Layers and highlights"]').filter({ visible: true });

const openLayers = async page => {
    // From 1000 px on they are always there.
    if (await layersButton(page).count() > 0) {
        await layersButton(page).click();
    }

    await expect(page.locator('.wall-layers')).toBeVisible();
};

const closeLayers = async page => {
    if (await page.locator('.wall-layers.is-open').count() === 0) {
        return;
    }

    const cross = page.locator('.wall-layers').getByRole('button', { name: 'Close' });
    await (await cross.isVisible() ? cross : layersButton(page)).click();
    await expect(page.locator('.wall-layers.is-open')).toHaveCount(0);
};

/** How far the middle of a hold is from the middle of the photo's box, as a share of the box. */
const offCentre = (page, id) => page.locator('.editing .photo-viewport').evaluate((v, hold) => {
    const r = v.querySelector(`svg.hold-overlay [data-hold="${hold}"]`).getBoundingClientRect(), b = v.getBoundingClientRect();
    return Math.max(Math.abs(r.x + (r.width / 2) - b.x - (b.width / 2)) / b.width, Math.abs(r.y + (r.height / 2) - b.y - (b.height / 2)) / b.height);
}, id);

for (const size of [{ width: 390, height: 844 }, { width: 1280, height: 900 }]) {
    test(`the changes are highlighted, narrowed and walked through (${size.width}px)`, async ({ page, world }) => {
        const sent = await openEditor(page, world, size);
        const kinds = await kindsOf(page);
        expect(kinds.moved).toHaveLength(20);
        expect(kinds.lost).toHaveLength(16);
        const total = Object.values(kinds).flat().length;
        const lost = page.locator(`.editing svg.hold-overlay [data-aside][data-hold="${kinds.lost[0]}"]`).first();
        await expect(lost).toBeHidden();
        await expect(chip(page, 'new')).toBeHidden();

        await openLayers(page);
        // Until the opening of the editor has said all it says.
        await expect.poll(async () => {
            const n = sent.length;
            await page.waitForTimeout(700);
            return sent.length - n;
        }).toBe(0);
        const before = sent.length;
        await page.getByRole('radio', { name: 'Changes' }).check();
        await expect(canvas(page)).toHaveAttribute('data-highlight', 'new moved changed lost');
        await expect(lost).toBeVisible();
        await expect(walk(page)).toContainText(`${total} holds changed`);
        await chip(page, 'moved').click();
        await expect(canvas(page)).toHaveAttribute('data-highlight', 'moved');
        await expect(chip(page, 'moved')).toHaveAttribute('aria-pressed', 'true');
        await expect(walk(page)).toContainText('20 holds moved');
        await expect(lost).toBeHidden();
        await page.waitForTimeout(500);
        expect(sent.slice(before), 'a highlight is the browser\'s own').toEqual([]);

        await closeLayers(page);
        await page.getByTitle('Next hold').click();
        await expect(place(page)).toHaveText('1 of 20');
        await expect(walk(page)).toContainText('Moved 6 cm');
        const picked = page.locator('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]').first();
        await expect(picked).toBeVisible();
        const id = await picked.getAttribute('data-hold');
        expect(kinds.moved).toContain(id);
        await page.getByTitle('Next hold').click();
        await expect(place(page)).toHaveText('2 of 20');
        await expect(page.locator(`.editing svg.hold-overlay [data-hold="${id}"][stroke="#ffffff"]`)).toHaveCount(0);
        await page.getByTitle('Previous hold').click();
        await page.getByTitle('Previous hold').click();
        await expect(place(page)).toHaveText('20 of 20');

        await page.getByRole('button', { name: 'Stop highlighting' }).click();
        await expect(canvas(page)).not.toHaveAttribute('data-highlight');
        await expect(walk(page)).toBeHidden();
        expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(1);
    });
}

test('a step brings the hold to the middle, and a tapped hold is where the walk goes on', async ({ page, world }) => {
    await openEditor(page, world, { width: 1280, height: 900 });
    const { moved } = await kindsOf(page);
    await openLayers(page);
    await page.getByRole('radio', { name: 'Changes' }).check();
    await closeLayers(page);
    await chip(page, 'moved').click();
    for (let i = 0; i < 8; i++) {
        await page.getByTitle('Next hold').click();         // to the middle of the wall: a hold at its edge cannot be centred
    }

    await expect(place(page)).toHaveText('8 of 20');
    const at = page.locator('.editing svg.hold-overlay > [data-hold][stroke="#ffffff"]').first();
    await expect(at).toBeVisible();
    let id;
    await expect(async () => {
        id = await at.getAttribute('data-hold');        // the server marks it a moment after the card has counted
        expect(await offCentre(page, id)).toBeLessThan(0.5);
    }).toPass({ timeout: 5000 });
    expect(moved).toContain(id);

    await page.locator('.editing .photo-viewport').evaluate(v => v._bwModel.centerOn(0.5, 0.5, 1));
    const other = moved.find(m => m !== id);
    await page.locator(`.editing svg.hold-overlay > [data-hold="${other}"]`).first().dispatchEvent('click');
    await expect(place(page)).not.toHaveText('8 of 20');
    await expect(place(page)).toHaveText(/^\d+ of 20$/);
});

for (const colorScheme of ['light', 'dark']) {
    test(`on a phone the pressed chip stands out from the others and from the dark photo (${colorScheme})`, async ({ page, world }) => {
        await page.emulateMedia({ colorScheme });
        await openEditor(page, world, { width: 390, height: 844 });
        await openLayers(page);
        await page.getByRole('radio', { name: 'Changes' }).check();
        await closeLayers(page);
        await chip(page, 'moved').click();
        await expect(chip(page, 'moved')).toHaveAttribute('aria-pressed', 'true');
        const contrast = await chip(page, 'moved').evaluate(e => {
            const light = colour => {
                const [r, g, b] = colour.match(/[\d.]+/g).map(v => v / 255).map(v => v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
                return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
            };
            const own = light(getComputedStyle(e).backgroundColor), other = light(getComputedStyle(document.querySelector('.wall-chip[data-only="new"]')).backgroundColor);
            // The brightest the photo can be under the dark layer: white with 0.62 of black over it.
            return [other, light('rgb(97, 97, 97)')].map(l => (Math.max(own, l) + 0.05) / (Math.min(own, l) + 0.05));
        });
        // WCAG asks 3:1 for the outline of a control.
        expect(Math.min(...contrast), contrast.join()).toBeGreaterThanOrEqual(3);
    });
}

test('under a highlight only the highlighted holds and the one in hand keep their names', async ({ page, world }) => {
    await openPhoneEditor(page, world, { width: 390, height: 844 });
    const kinds = await kindsOf(page), changed = Object.values(kinds).flat();
    const all = await page.locator('.editing svg.hold-overlay > [data-hold]').evaluateAll(list => list.map(e => e.getAttribute('data-hold')));
    const moved = kinds.moved[0], plain = all.find(id => !changed.includes(id));
    const name = id => page.locator(`.editing svg.hold-overlay > foreignObject[data-hold="${id}"]`);
    const letGo = async () => {
        await card(page).getByRole('button', { name: 'Let go of this hold' }).click();
        await expect(card(page)).toHaveCount(0);
    };
    for (const [id, word] of [[moved, 'The moved one'], [plain, 'The plain one']]) {
        await pickHold(page, id);
        await cardButton(page, 'More').click();
        const field = card(page).getByRole('textbox', { name: 'Name' });
        await field.fill(word);
        await field.press('Enter');
        await expect(card(page).locator('.wall-hold-head b')).toHaveText(word);
        await letGo();
    }

    await layersButton(page).click();
    await page.getByRole('checkbox', { name: 'Hold names' }).check();
    await closeMenu(page);
    await expect(name(moved)).toBeVisible();
    await expect(name(plain)).toBeVisible();

    await showChanges(page);
    await expect(name(plain)).toBeHidden();
    await expect(name(moved)).toBeVisible();
    await pickHold(page, plain);
    await expect(name(plain)).toBeVisible();
    await chip(page, 'lost').click();
    await expect(name(moved)).toBeHidden();
    await expect(name(plain)).toBeVisible();
    await chip(page, 'lost').click();
    await pickHold(page, moved);        // beside the walk the card has no button to let go
    await expect(name(plain)).toBeHidden();
    await expect(name(moved)).toBeVisible();

    await page.getByRole('button', { name: 'Stop highlighting' }).click();
    await expect(name(moved)).toBeVisible();
    await expect(name(plain)).toBeVisible();
});
