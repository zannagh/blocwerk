// The new wall editor on a phone, for its specs: opening it, its controls, and what is wrong with their places.
import { expect, signIn, clickUntil } from './fixtures.mjs';

export const PHONES = [{ width: 375, height: 667 }, { width: 390, height: 844 }, { width: 393, height: 852 }, { width: 430, height: 932 }];

/** The bar's tools with what each offers, as WallEditorGroups.cs has them: the row's label, then the word in the bar. */
export const GROUPS = {
    Add: [['Add hold', 'Add'], ['Delete hold', 'Delete'], ['Make a virtual hold actual', 'Make real'], ['Join duplicate virtual holds', 'Join']],
    Shape: [['Edit hold shape', 'Shape'], ['Tilt hold shape', 'Tilt'], ['Split a hold in two', 'Split'], ['Merge two holds into one', 'Merge']],
    Colour: [['Paint colour', 'Colour'], ['Pipette', 'Copy look']],
    Mark: [['Mark a hold changed', 'Changed'], ['Mark a hold unchanged', 'Unchanged'], ['Name hold', 'Name'], ['Pull direction', 'Pull']],
};

export async function openPhoneEditor(page, world, size, user = world.users.wes, wall = world.walls.large) {
    await page.setViewportSize(size);
    await signIn(page, user, `/walls/${wall.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});       // the cookie note
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.wall-top')).toBeVisible({ timeout: 1500 }));
    if (wall === world.walls.large) {
        await expect(page.locator('.editing svg.hold-overlay [data-hold-on]').first()).toBeAttached();
    }

    await expect(tool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');
}

export const tool = (page, group) => page.locator(`.wall-tool[data-group="${group}"]`);
export const sheet = page => page.locator('.wall-sheet');
export const layersButton = page => page.locator('.wall-float[aria-label="Layers and highlights"]');
export async function closeMenu(page) {
    const menu = page.locator('.wall-sheet, .wall-layers.is-open');
    await menu.getByRole('button', { name: 'Close' }).click();
    await expect(menu).toHaveCount(0);
}

/** The relatives of a tool: a tap on it picks it, one more opens them. */
export async function openGroup(page, group) {
    if (await tool(page, group).getAttribute('aria-pressed') !== 'true') {
        await tool(page, group).click();
        await expect(tool(page, group)).toHaveAttribute('aria-pressed', 'true');
    }

    await tool(page, group).click();
    await expect(sheet(page)).toBeVisible();
}

export async function pickFrom(page, group, label) {
    await openGroup(page, group);
    await sheet(page).getByRole('button', { name: label }).click();
    await expect(sheet(page)).toHaveCount(0);
}

/** The card of a picked hold, and its button for all fields. */
export const card = page => page.locator('.wall-hold-card');
export const cardButton = (page, name) => card(page).locator('.wall-hold-acts').getByRole('button', { name, exact: true });

/**
 * A hold as a tap picks it, without scrolling to it; answers its id. By its id, or by a number, which means another hold
 * once marks or names were added: a hold's marks have its id too, after its outline.
 */
export async function pickHold(page, which) {
    const all = page.locator('.editing svg.hold-overlay > [data-hold]');
    const id = typeof which === 'string' ? which : await all.nth(which).getAttribute('data-hold');
    await page.locator(`.editing svg.hold-overlay > [data-hold="${id}"]:not([pointer-events="none"])`).first().dispatchEvent('click');
    await expect(page.locator(`.editing svg.hold-overlay > [data-hold="${id}"][stroke="#ffffff"]`).first()).toBeAttached();
    await expect(card(page)).toBeVisible();
    return id;
}

/** A change to the picked hold: a hand hold becomes a foot hold, or the other way round. */
export async function changeType(page) {
    if (await cardButton(page, 'More').count()) {
        await cardButton(page, 'More').click();
    }

    await card(page).locator('.opt-btn:not(.active)').filter({ hasText: /^(Hand|Foot)$/ }).click();
}

export async function showChanges(page) {
    await layersButton(page).click();
    await page.getByRole('radio', { name: 'Changes' }).check();
    await closeMenu(page);
    await expect(page.locator('.wall-chips')).toBeVisible();
}

/** The photo's box on the screen, and what of the photo it shows. */
export const photo = page => page.locator('.editing .photo-viewport').evaluate(v => {
    const b = v.getBoundingClientRect(), i = v.querySelector('img.wall-photo').getBoundingClientRect();
    return { box: [b.x, b.y, b.width, b.height].map(Math.round), shown: [i.x, i.y, i.width, i.height].map(Math.round) };
});

/**
 * What is wrong with the controls on the screen, one line each: outside it, too small, covered, over another. One that is
 * scrolled out of its list, or lies on the photo under an open menu, is not on the screen.
 */
export const wrongPlaces = page => page.evaluate(() => {
    const shell = document.querySelector('.wall-phone'), found = [], seen = [];
    const menu = shell.querySelector('.wall-sheet, .wall-layers.is-open');
    const name = e => (e.getAttribute('aria-label') || e.title || e.textContent || e.className).trim().slice(0, 40);
    if (document.scrollingElement.scrollWidth > innerWidth || shell.scrollWidth > innerWidth) {
        found.push('something makes the page wider than the screen');
    }

    for (const e of shell.querySelectorAll('button, select, a[href], input:not(label input), label:has(input)')) {
        const r = e.getBoundingClientRect(), x = r.x + (r.width / 2), y = r.y + (r.height / 2);
        if (!e.checkVisibility({ visibilityProperty: true }) || r.width === 0 || e.closest('svg')) {
            continue;
        }

        const list = e.closest('.bw-toolbar-row, .wall-sheet, .wall-layers')?.getBoundingClientRect();
        const under = menu && !menu.contains(e) && y > menu.getBoundingClientRect().top && y < menu.getBoundingClientRect().bottom;
        if (under || (list && (r.top < list.top - 1 || r.bottom > list.bottom + 1))) {
            continue;
        }

        if (r.left < -0.5 || r.top < -0.5 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5) {
            found.push(`${name(e)} is outside: ${[r.left, r.top, r.right, r.bottom].map(Math.round)}`);
        }

        // A colour has 36 px and 4 around it, so that a finger's 44 are its own.
        if (Math.round(r.height) < (e.matches('.color-swatch') ? 36 : 44) || Math.round(r.width) < (e.matches('.color-swatch') ? 36 : 44)) {
            found.push(`${name(e)} is too small: ${Math.round(r.width)} x ${Math.round(r.height)}`);
        }

        if (!e.contains(document.elementFromPoint(x, y))) {
            found.push(`${name(e)} is under ${document.elementFromPoint(x, y)?.className}`);
        }

        for (const [other, o] of seen) {
            if (!other.contains(e) && r.left < o.right - 1 && o.left < r.right - 1 && r.top < o.bottom - 1 && o.top < r.bottom - 1) {
                found.push(`${name(e)} lies over ${name(other)}`);
            }
        }

        seen.push([e, r]);
    }

    return seen.length < 8 ? [...found, `only ${seen.length} controls are on the screen`] : found;
});
