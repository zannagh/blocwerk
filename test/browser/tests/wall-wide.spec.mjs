// The new wall editor on a wide screen, on Wes's Large wall: it fills the window, its tools stand in a rail at the left with
// their relatives beside them, and every control lies on the screen and is met by a press, in a low window, with large
// letters and on a phone held sideways too. A picked hold's fields stand at the right, from 1000 px on with the layers below. Above all Done, Save and the question about unsaved changes.
// BW_PICTURES names a folder that gets the pictures, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { GROUPS } from '../harness/wall-phone.mjs';
import { openWideEditor, startEditing, top, rail, railTool, menu, save, done, wallMenu, showLayers, pickWide } from '../harness/wall-wide.mjs';

test.afterEach(({ page }) => leaveEditors(page));

const SIZES = [{ width: 1280, height: 900 }, { width: 1728, height: 1000 }, { width: 1000, height: 700 }, { width: 721, height: 900 }, { width: 1280, height: 420 }, { width: 844, height: 390 }];
const question = page => page.getByRole('dialog', { name: 'Discard unsaved hold changes?' });

const picture = async (page, name) => {
    if (process.env.BW_PICTURES) {
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `wide-${name}-${test.info().project.name}.png`) });
    }
};

/** What is wrong with the controls, one line each: outside the window, covered, too small. What is scrolled out of its list is reached by scrolling. */
const wrong = page => page.evaluate(() => {
    const found = [], shell = document.querySelector('.wall-phone'), all = shell.getBoundingClientRect();
    if (Math.round(all.width) !== innerWidth || Math.round(all.height) !== innerHeight || all.x !== 0 || all.y !== 0) {
        found.push(`the editor does not fill the window: ${[all.x, all.y, all.width, all.height]}`);
    }

    const open = shell.querySelector('.wall-sheet, .wall-layers.is-open'), o = open?.getBoundingClientRect();
    let seen = 0;
    for (const e of shell.querySelectorAll('button, select, a[href], input:not(label input), label:has(input)')) {
        const r = e.getBoundingClientRect(), x = r.x + (r.width / 2), y = r.y + (r.height / 2);
        if (!e.checkVisibility({ visibilityProperty: true }) || r.width === 0 || e.closest('svg')) {
            continue;
        }

        const list = (e.closest('.bw-toolbar:has(.wall-hold-card)') ?? e.closest('.bw-toolbar-row, .wall-sheet, .wall-layers, .wall-tools'))?.getBoundingClientRect();
        const under = open && !open.contains(e) && x > o.left - 1 && x < o.right + 1 && y > o.top - 1 && y < o.bottom + 1;
        if (under || (list && (r.top < list.top - 1 || r.bottom > list.bottom + 1))) {
            continue;
        }

        seen++;
        const name = (e.getAttribute('aria-label') || e.title || e.textContent).trim().slice(0, 40);
        if (r.left < -0.5 || r.top < -0.5 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5) {
            found.push(`${name} is outside: ${[r.left, r.top, r.right, r.bottom].map(Math.round)}`);
        } else if (!e.contains(document.elementFromPoint(x, y))) {
            found.push(`${name} is under ${document.elementFromPoint(x, y)?.className}`);
        }

        if (r.height < 35.5 || r.width < 35.5) {
            found.push(`${name} is too small: ${Math.round(r.width)} x ${Math.round(r.height)}`);
        }
    }

    return seen < 8 ? [...found, `only ${seen} controls are on the screen`] : found;
});
const fits = (page, what) => expect.soft.poll(() => wrong(page), { message: what, timeout: 3000 }).toEqual([]);

const pickAHold = async page => {
    await pickWide(page, 'Select / Move');
    await page.locator('.editing svg.hold-overlay > [data-hold]').nth(300).dispatchEvent('click');
    await expect(page.locator('.bw-toolbar-row .color-select').first()).toBeVisible();
};

const changeIt = async page => {
    await page.locator('.bw-toolbar-row .opt-btn:not(.active)').filter({ hasText: /^(Hand|Foot)$/ }).click();
    await expect(save(page)).toHaveText('Save 1');
};

const walkThrough = async (page, name) => {
    await fits(page, 'opened');
    await picture(page, `${name}-1-open`);
    for (const [group, tools] of Object.entries(GROUPS)) {
        await railTool(page, group).scrollIntoViewIfNeeded();
        await railTool(page, group).locator('i').click();
        await expect(menu(page).getByRole('button', { name: tools.at(-1)[0] })).toBeAttached();
        await fits(page, `the group ${group}`);
        await picture(page, `${name}-2-${group}`);
        for (const [label] of tools) {
            await menu(page).getByRole('button', { name: label }).scrollIntoViewIfNeeded();
            await expect(menu(page).getByRole('button', { name: label })).toBeInViewport({ ratio: 0.9 });
        }

        await page.keyboard.press('Escape');
        await expect(menu(page)).toHaveCount(0);
    }

    await wallMenu(page).click();
    await expect(menu(page).getByRole('button', { name: 'Discard unsaved changes' })).toBeAttached();
    await fits(page, 'the wall menu');
    await picture(page, `${name}-3-wall`);
    await page.keyboard.press('Escape');
    await expect(menu(page)).toHaveCount(0);
    await showLayers(page);
    await page.getByRole('radio', { name: 'Changes' }).check();
    await fits(page, 'the layers');
    await picture(page, `${name}-4-layers`);
    await showLayers(page, false);
    await pickAHold(page);
    await fits(page, 'a picked hold and the changes');
    await picture(page, `${name}-5-hold`);
};

const leavesOnlyWhenAsked = async (page, name) => {
    await changeIt(page);
    await fits(page, 'a change');
    await done(page).click();
    await expect(question(page).getByRole('button', { name: 'Discard & leave' })).toBeInViewport({ ratio: 1 });
    await expect(question(page).getByRole('button', { name: 'Cancel' })).toBeInViewport({ ratio: 1 });
    await picture(page, `${name}-6-question`);
    await question(page).getByRole('button', { name: 'Cancel' }).click();
    await expect(save(page)).toHaveText('Save 1');
    await done(page).click();
    await question(page).getByRole('button', { name: 'Discard & leave' }).click();
    await expect(top(page)).toHaveCount(0);
    await expect(page.getByTitle('Edit wall')).toBeVisible();
};

for (const size of SIZES) {
    test(`every control has its place, and Done asks (${size.width}x${size.height})`, async ({ page, world }) => {
        test.slow();
        await openWideEditor(page, world, size);
        await walkThrough(page, `${size.width}x${size.height}`);
        await leavesOnlyWhenAsked(page, `${size.width}x${size.height}`);
    });
}

for (const size of [{ width: 1280, height: 900 }, { width: 900, height: 420 }]) {
    test(`with letters twice as large too (${size.width}x${size.height})`, async ({ page, world }) => {
        test.slow();
        await openWideEditor(page, world, size);
        await page.addStyleTag({ content: 'html { font-size: 200% !important; }' });
        await walkThrough(page, `large-${size.width}x${size.height}`);
        await leavesOnlyWhenAsked(page, `large-${size.width}x${size.height}`);
    });
}

test('in the dark', async ({ page, world }) => {
    await page.emulateMedia({ colorScheme: 'dark' });
    await openWideEditor(page, world);
    await walkThrough(page, 'dark-1280x900');
});

for (const width of [1280, 1000, 900, 721]) {
    test(`a menu and the picked hold's card do not cover each other (${width} px)`, async ({ page, world }) => {
        await openWideEditor(page, world, { width, height: 900 });
        await pickAHold(page);
        const apart = async what => {
            await fits(page, what);
            const [card, open] = await Promise.all(['.bw-toolbar', '.wall-sheet, .wall-layers.is-open'].map(css => page.locator(css).first().boundingBox()));
            expect(open.x + open.width, `${what} ends before the card`).toBeLessThanOrEqual(card.x + 1);
        };
        for (const group of Object.keys(GROUPS)) {
            await railTool(page, group).locator('i').click();
            await expect(menu(page)).toBeVisible();
            await apart(`the menu ${group}`);
            await page.keyboard.press('Escape');
            await expect(menu(page)).toHaveCount(0);
        }

        await wallMenu(page).click();
        await expect(menu(page)).toBeVisible();
        await apart('the wall menu');
        await picture(page, `menu-and-card-${width}`);
        await page.keyboard.press('Escape');
        await expect(menu(page)).toHaveCount(0);
        if (width < 1000) {
            await showLayers(page);
            await apart('the layers');
            await picture(page, `layers-and-card-${width}`);
        }
    });
}

test('every tool is picked from the rail, and the options never move the photo', async ({ page, world }) => {
    test.slow();
    await openWideEditor(page, world);
    const photo = () => page.locator('.editing .photo-viewport').evaluate(v => JSON.stringify(v.getBoundingClientRect()));
    const place = await photo();
    for (const [group, tools] of Object.entries(GROUPS)) {
        for (const [label, word] of tools) {
            await pickWide(page, label);
            await expect(railTool(page, group)).toContainText(word);
            await expect(page.locator('.bw-toolbar-row')).toHaveText(/\w/);
            expect(await photo(), label).toBe(place);
        }
    }

    await pickAHold(page);
    expect(await photo(), 'a picked hold').toBe(place);
});

test('the rail that is there first is the one that stays: a press right after the opening meets it', async ({ page, world }) => {
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await page.evaluate(() => {
        window.railsSeen = new Set();
        new MutationObserver(() => document.querySelectorAll('.wall-tools').forEach(e => window.railsSeen.add(e))).observe(document.body, { childList: true, subtree: true });
    });
    await startEditing(page);
    await expect(railTool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');
    expect(await page.evaluate(() => window.railsSeen.size)).toBe(1);
});

test('Select pressed in the moment before the editor turns it on by itself stays on; a press on a lit one puts it away', async ({ page, world }) => {
    // What the server says after it asked the browser for the opening is held back: it has turned Select on, the screen does not know.
    const held = [];
    let holding = false;
    await page.routeWebSocket(/\/_blazor\?id=/, ws => {
        const server = ws.connectToServer();
        server.onMessage(message => {
            if (holding) {
                held.push(() => ws.send(message));
                return;
            }

            ws.send(message);
            holding = Buffer.isBuffer(message) && message.includes('bwWallPhone.open');
        });
    });
    // Not startEditing: that waits until Select is on, to keep clear of this very moment.
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    await clickUntil(page.getByTitle('Edit wall'), () => expect(top(page)).toBeVisible({ timeout: 1500 }));
    const select = railTool(page, 'Select');
    await expect.poll(() => holding && held.length > 0).toBe(true);
    await page.waitForTimeout(500);
    await expect(select).toHaveAttribute('aria-pressed', 'false');
    await select.click();
    await page.waitForTimeout(500);
    holding = false;
    held.splice(0).forEach(send => send());

    await expect(select).toHaveAttribute('aria-pressed', 'true');
    await page.waitForTimeout(500);
    await expect(select).toHaveAttribute('aria-pressed', 'true');
    await expect(page.locator('.editing [data-hold-drag]')).toHaveCount(1);
    await select.click();
    await expect(select).toHaveAttribute('aria-pressed', 'false');
    await expect(page.locator('.editing [data-hold-drag]')).toHaveCount(0);
});

test('the toolbar at the side, from the profile, changes nothing here', async ({ page, world }) => {
    await openWideEditor(page, world);
    const places = () => page.evaluate(() => ['.wall-top', '.wall-tools', '.bw-toolbar', '.editor-stage', '.editing .photo-viewport']
        .map(css => { const r = document.querySelector(css).getBoundingClientRect(); return [css, r.x, r.y, r.width, r.height].join(' '); }));
    const above = await places();
    await page.evaluate(() => window.bwPrefs.setToolbarPlacement('sidebar'));
    await page.reload();
    await startEditing(page);
    await expect.poll(places).toEqual(above);
    await expect(rail(page)).toBeVisible();
});

test('a picked hold has all its fields at the right, and nothing moves the photo', async ({ page, world }) => {
    await openWideEditor(page, world);
    const box = css => page.locator(css).first().boundingBox();
    const photo = await box('.editing .photo-viewport'), card = page.locator('.wall-hold-card');
    await expect(railTool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByRole('checkbox', { name: 'Heat map' })).toBeVisible();
    await pickAHold(page);
    await expect(page.locator('.wall-side-hint')).toBeInViewport({ ratio: 1 });
    await expect(page.getByRole('checkbox', { name: 'Heat map' })).toBeAttached();
    const side = await box('.bw-toolbar'), below = await box('.wall-layers');
    expect(side.x, 'beside the photo').toBeGreaterThanOrEqual(photo.x + photo.width - 1);
    expect(below.y, 'the layers begin where the card ends').toBeGreaterThanOrEqual(side.y + side.height - 1);
    for (const field of ['Name:', 'Type:', 'Kickboard:', 'Material:', 'Colour:', 'Size:', 'Sits on:']) {
        await expect(card.getByText(field, { exact: true })).toBeVisible();
    }

    expect(await box('.editing .photo-viewport'), 'the photo').toEqual(photo);

    // Its line lies over all holds, round the hold itself, and a highlight does not take it away.
    const line = () => page.locator('.wall-picked').evaluate(g => {
        const hold = document.querySelector(`svg.hold-overlay > [data-hold="${g.dataset.hold}"]`).getBBox(), own = g.getBBox();
        const after = [...g.parentElement.children].slice([...g.parentElement.children].indexOf(g) + 1);
        return {
            colours: [...g.children].map(e => getComputedStyle(e).stroke), covered: after.some(e => e.matches('[data-hold]')),
            off: Math.round(1000 * Math.max(...['x', 'y', 'width', 'height'].map(k => Math.abs(hold[k] - own[k])))) / 1000,
        };
    });
    const drawn = { colours: ['rgba(10, 10, 20, 0.85)', 'rgb(255, 255, 255)', 'rgb(255, 47, 85)'], covered: false, off: 0 };
    expect(await line()).toEqual(drawn);
    await page.getByRole('radio', { name: 'Changes' }).check();
    await expect(page.locator('.editing .wall-dark')).toHaveAttribute('data-highlight', /changed/);
    await expect(page.locator('.wall-picked')).toHaveCount(1);
    expect(await line()).toEqual(drawn);

    // Below 1000 px it lies over the photo, and its cross takes it away.
    await page.setViewportSize({ width: 900, height: 700 });
    await expect(card).toBeVisible();
    await expect(page.locator('.wall-layers')).toBeHidden();
    await card.getByRole('button', { name: 'Let go of this hold' }).click();
    await expect(card).toHaveCount(0);
});
