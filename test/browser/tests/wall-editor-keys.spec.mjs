// The wall editor's keys, on Pam's Busy wall and on Wes's Large wall: every key the help
// page lists is pressed and does what it says there, and every key a tool's button names is on the help page. The keys are
// read from that page, so a new row without a check here fails. The update wizard's keys, on the same page, are not its subject.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';
import { showLayers, startEditing } from '../harness/wall-wide.mjs';

const EDITORS = [
    // The border is edited on a wall without panels only: EditorKeysTests.cs presses its key. A panel has no border to show.
    { name: "on Pam's Busy wall", user: 'pam', wall: 'busy', holds: '[data-hold]', without: ['b', 'o'] },
    { name: 'on the Large wall', user: 'wes', wall: 'large', holds: '[data-hold-on]', without: ['b', 'o'] },
];

const TOOLS = ['a', 'm', 's', 'p', 'e', 'n', 'd', 't', 'w', 'k', 'j', 'c', 'x', 'f', 'v'];

test.afterEach(({ page }) => leaveEditors(page));

/** The editor's keys as the help page lists them; one that belongs to a tool has its name in front: "Paint 3". */
async function keysOfTheHelpPage(page) {
    await page.goto('/help/keyboard');
    return page.locator('.keyshort-section').filter({ has: page.getByRole('heading', { name: 'Wall editor', exact: true }) })
        .locator('.keyshort-row').evaluateAll(rows => rows.flatMap(row => {
            const keys = [...row.querySelectorAll('dt kbd')].map(k => k.textContent.trim());
            const tool = /(\w+) tool only/.exec(row.querySelector('dd').textContent)?.[1];
            const all = row.querySelector('dt .keyshort-plus') ? [keys.join('+')]
                : row.querySelector('dt').textContent.includes('–')
                    ? Array.from({ length: Number(keys[1]) - Number(keys[0]) + 1 }, (_, i) => String(Number(keys[0]) + i))
                    : keys;
            return all.map(k => (tool ? `${tool} ${k}` : k));
        }));
}

const button = (page, key) => page.locator(`.bw-toolbar button[title$="(${key.toUpperCase()})"]`);
/** The new editor's rail shows the tool in use of each group only. */
const railButton = (page, key) => page.locator(`.wall-tools .wall-tool[title$="(${key.toUpperCase()})"][aria-pressed="true"]`);
const swatch = (page, i) => page.locator('.bw-toolbar-row .color-swatch').nth(i);
const zoom = page => page.locator('.editing .photo-viewport').evaluate(v =>
    Number(v.firstElementChild.style.getPropertyValue('--zoom') || 1));
const tapAHold = page => page.locator('.editing svg.hold-overlay > [data-hold]').first().dispatchEvent('click');

async function changesASwitch(page, key, on) {
    const before = await on();
    await page.keyboard.press(key);
    await expect.poll(on, { message: key }).not.toBe(before);
    await page.keyboard.press(key);
    await expect.poll(on, { message: `${key} again` }).toBe(before);
}

/** Every key with its check, in the order they are pressed. */
function checks(page, isNew) {
    const press = key => page.keyboard.press(key);
    const all = {};
    for (const key of TOOLS) {
        all[key] = async () => {
            if (isNew) {
                await expect(railButton(page, key)).toHaveCount(0);
                await press(key);
                await expect(railButton(page, key), key).toHaveCount(1);
                return;
            }

            await expect(button(page, key)).not.toHaveClass(/is-active/);
            await press(key);
            await expect(button(page, key), key).toHaveClass(/is-active/);
        };
    }

    for (let n = 1; n <= 9; n++) {
        all[`Paint ${n}`] = async () => {
            await press('p');
            await press(String(n));
            await expect(swatch(page, n - 1), `colour ${n}`).toHaveClass(/active/);
        };
    }

    all['Paint ['] = async () => {
        await press('2');
        await press('[');
        await expect(swatch(page, 0)).toHaveClass(/active/);
    };
    all['Paint ]'] = async () => {
        await press(']');
        await expect(swatch(page, 1)).toHaveClass(/active/);
    };
    for (const n of ['2', '3', '1']) {
        all[`Shape ${n}`] = async () => {
            if (!await page.locator('.shape-stroke-tools').isVisible()) {
                await press('s');
                await tapAHold(page);
                await expect(page.locator('.shape-stroke-tools')).toBeVisible();
            }

            await press(n);
            await expect(page.locator(`.shape-stroke-tools button[title$="(${n})"]`)).toHaveClass(/active/);
        };
    }

    all.l = async () => {
        if (!isNew) {
            return changesASwitch(page, 'l', () => button(page, 'l').getAttribute('aria-pressed'));
        }

        // The new editor has this switch in its layers.
        await showLayers(page);
        await changesASwitch(page, 'l', () => page.getByRole('checkbox', { name: 'Hold names' }).isChecked());
        await showLayers(page, false);
    };
    all.o = () => changesASwitch(page, 'o', () => button(page, 'o').getAttribute('aria-pressed'));
    // In the new editor it is a highlight.
    const highlighted = key => () => page.locator('.editing .wall-dark').evaluate((c, k) => (c.getAttribute('data-highlight') || '').includes(k), key);
    // Whether it is on, not what is lit: no boulder uses a hold of the Busy wall.
    const usage = () => page.locator('.wall-highlight input[value="usage"]').evaluate(i => i.checked);
    all.u = () => changesASwitch(page, 'u', isNew ? usage : () => button(page, 'u').getAttribute('aria-pressed'));
    all.i = async () => {
        if (isNew) {
            return changesASwitch(page, 'i', highlighted('nc'));
        }

        // Off, no colour, no colour or grip, and off again.
        const on = page.getByTitle('Highlight incomplete holds', { exact: true });
        for (const pressed of ['true', 'true', 'false']) {
            await press('i');
            await expect(on).toHaveAttribute('aria-pressed', pressed);
        }
    };
    all.r = async () => {
        await press('r');
        await expect(page.locator('.toast-msg')).toContainText('Re-detect is switched off');
    };
    all['+'] = async () => {
        await press('+');
        await expect.poll(() => zoom(page)).toBeGreaterThan(1.2);
        await press('+');
        await expect.poll(() => zoom(page)).toBeGreaterThan(1.5);
    };
    all['-'] = async () => {
        await press('-');
        await expect.poll(() => zoom(page)).toBeLessThan(1.3);
    };
    all['0'] = async () => {
        await press('0');
        await expect.poll(() => zoom(page)).toBe(1);
    };
    all.Esc = async () => {
        await press('w');
        await page.locator('.editing [data-pull-dot]').first().dispatchEvent('click');
        await expect(page.locator('.editing .hold-pull-dot.chosen')).toHaveCount(1);
        // Again until it is let go: the editor takes the key only a moment after the dot is drawn.
        await expect(async () => {
            if (await page.locator('.editing .hold-pull-dot.chosen').count() > 0) {
                await press('Escape');
            }

            await expect(page.locator('.editing .hold-pull-dot.chosen')).toHaveCount(0, { timeout: 2000 });
        }).toPass();
    };
    // Only the new editor has these two. The slider that made the edit still has the focus: the keys count there too.
    const undone = () => expect(page.locator('.wall-top-save')).toHaveText('Saved');
    all['Ctrl+Z'] = async () => {
        await press('m');
        // The Shape tool has given a round hold an outline to work on: that is taken back first.
        await expect(async () => {
            if (await page.locator('.wall-top-save').textContent() !== 'Saved') {
                await press('Control+z');
            }

            await expect(page.locator('.wall-top-save')).toHaveText('Saved', { timeout: 2000 });
        }).toPass();
        await tapAHold(page);
        const size = page.locator('.option-group', { hasText: 'Size:' }).locator('input[type="range"]');
        await size.focus();
        await size.press('ArrowRight');
        await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
        // Held: it undoes once, and the browser gets none of the repeats (Safari would bring back a closed tab).
        await page.evaluate(() => {
            window.heldZ = [];
            window.addEventListener('keydown', e => e.key === 'z' && window.heldZ.push([e.repeat, e.defaultPrevented]));
        });
        await page.keyboard.down('Control');
        await page.keyboard.down('z');
        await page.keyboard.down('z');
        await page.keyboard.up('z');
        await page.keyboard.up('Control');
        expect(await page.evaluate(() => window.heldZ), 'repeat, kept from the browser').toEqual([[false, true], [true, true]]);
        await undone();
    };
    all['Ctrl+Shift+Z'] = async () => {
        await press('Control+Shift+z');
        await expect(page.locator('.wall-top-save')).toHaveText('Save 1');
        await press('Control+z');
        await undone();
        await tapAHold(page);
    };
    all['Ctrl+S'] = async () => {
        await press('m');
        await tapAHold(page);
        // Twice, so that the wall is as it was for the other specs.
        for (let i = 0; i < 2; i++) {
            await page.locator('.bw-toolbar-row .opt-btn:not(.active)').filter({ hasText: /^(Hand|Foot)$/ }).click();
            // The new editor keeps the old bar in the page, hidden.
            const unsaved = expect(page.locator('.batch-save'));
            await (isNew ? unsaved.toHaveCount(1) : unsaved.toBeVisible());
            // Again until it is saved: the editor takes the key only a moment after the button is drawn.
            await expect(async () => {
                if (await page.locator('.batch-save').count() > 0) {
                    await press('Control+s');
                }

                await expect(page.locator('.batch-save')).toHaveCount(0, { timeout: 2000 });
            }).toPass();
            if (!await page.locator('.bw-toolbar-row .opt-btn').filter({ hasText: /^Hand$/ }).isVisible()) {
                await tapAHold(page);
            }
        }
    };
    return all;
}

for (const { name, user, wall, holds, without } of EDITORS) {
    test(`every key of the help page works ${name}`, async ({ page, world }) => {
        test.slow();
        await page.setViewportSize({ width: 1280, height: 900 });
        await signIn(page, world.users[user], '/walls');
        const listed = await keysOfTheHelpPage(page);
        await page.goto(`/walls/${world.walls[wall].id}`);
        await startEditing(page, holds);

        const named = await page.locator('.bw-toolbar button[title]').evaluateAll(all =>
            all.map(b => /\(([A-Z])\)$/.exec(b.title)?.[1].toLowerCase()).filter(Boolean));
        expect(named).toContain('w');
        expect(named.filter(k => !listed.includes(k)), 'keys on buttons that the help page does not list').toEqual([]);

        const all = checks(page, await page.locator('.editing .wall-dark').count() > 0);
        expect([...listed].sort(), 'the keys of the help page, and those pressed here').toEqual([...Object.keys(all), 'b'].sort());
        for (const [key, check] of Object.entries(all).filter(([k]) => !without.includes(k))) {
            await test.step(key, check);
        }
    });
}

test('the arrows page through the wall, and ? opens the help page in a new tab', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    const at = () => page.locator('.carousel-dots .dot').evaluateAll(dots => dots.findIndex(d => d.classList.contains('active')));
    await expect.poll(at).toBeGreaterThan(0);
    const first = await at();
    await expect(async () => {
        await page.keyboard.press('ArrowLeft');
        await expect.poll(at, { timeout: 1500 }).toBeLessThan(first);
    }).toPass();
    const left = await at();
    await page.keyboard.press('ArrowRight');
    await expect.poll(at).toBe(left + 1);

    const [help] = await Promise.all([page.context().waitForEvent('page'), page.keyboard.press('?')]);
    await expect(help).toHaveURL(/\/help\/keyboard$/);
});
