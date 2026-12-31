// The new wall editor on a wide screen, for its specs: its rail, its menus and its top row.
import { expect, signIn, clickUntil } from './fixtures.mjs';
import { GROUPS } from './wall-phone.mjs';

export const top = page => page.locator('.wall-top');
export const rail = page => page.locator('.wall-tools');
export const railTool = (page, group) => page.locator(`.wall-tool[data-group="${group}"]`);
export const menu = page => page.locator('.wall-sheet');
export const save = page => page.locator('.wall-top-save');
export const done = page => top(page).getByRole('button', { name: 'Done', exact: true });
export const wallMenu = page => top(page).getByRole('button', { name: 'Wall', exact: true });
export const layers = page => page.locator('.wall-float[aria-label="Layers and highlights"]');

/** Waits for the cookie note when the browser has yet to accept it. */
export async function dismissCookieNote(page) {
    if ((await page.context().cookies(page.url())).some(c => c.name === 'cookie_consent')) {
        return;
    }

    const accept = page.locator('.bw-consent-accept');
    await accept.click({ timeout: 15000 });
    await expect(accept).toBeHidden();
}

/** Shows the layers, or puts them away: from 1000 px on they are always there. */
export async function showLayers(page, on = true) {
    const button = layers(page);
    if (await button.isVisible() && (await button.getAttribute('aria-expanded') === 'true') !== on) {
        await button.click();
    }

    await (on ? expect(page.locator('.wall-layers')).toBeVisible() : expect(page.locator('.wall-layers.is-open')).toHaveCount(0));
}

/**
 * Opens the editor of the page's wall; the cookie note is out of the way. `holds` is what of the holds to wait for: only the
 * Large wall has holds on others, so elsewhere '[data-hold]', or null for a panel without any.
 */
export async function startEditing(page, holds = '[data-hold-on]') {
    await dismissCookieNote(page);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(top(page)).toBeVisible({ timeout: 1500 }));
    if (holds) {
        await expect(page.locator(`.editing svg.hold-overlay ${holds}`).first()).toBeAttached();
    }

    // Before the photo is there it has another shape, and so other places.
    await expect.poll(() => page.locator('.editing img.wall-photo').first().evaluate(i => i.complete && i.naturalWidth > 0
        && i.closest('.photo-viewport').style.getPropertyValue('--fit-aspect') !== '')).toBe(true);
    // The editor picks it itself when it has opened; a press on it at the same moment would be the second one, which puts it away.
    await expect(railTool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');
}

export async function openWideEditor(page, world, size = { width: 1280, height: 900 }) {
    await page.setViewportSize(size);
    await signIn(page, world.users.wes, `/walls/${world.walls.large.id}`);
    await startEditing(page);
}

/** Picks a tool by its name in the menus ("Pull direction"), "Select / Move" or "Edit wall border": in the rail, then in its group. */
export async function pickWide(page, label) {
    const group = Object.keys(GROUPS).find(g => GROUPS[g].some(([name]) => name === label));
    if (!group) {
        const single = page.locator(`.wall-tool[title^="${label}"]`);
        if (await single.getAttribute('aria-pressed') !== 'true') {
            await single.click();
        }

        await expect(single).toHaveAttribute('aria-pressed', 'true');
        return;
    }

    await railTool(page, group).locator('i').click();
    await menu(page).getByRole('button', { name: label }).click();
    await expect(menu(page)).toHaveCount(0);
    await expect(railTool(page, group)).toHaveAttribute('aria-pressed', 'true');
    await expect(railTool(page, group)).toHaveAttribute('title', new RegExp(`^${label}`));
}

// For the specs that do the same in the old editor and in the new one. Whether it is the new one is seen on the page.
const isNew = async page => await page.locator('.wall-tools').count() > 0;

/** Picks a tool by its label without the key. */
export async function pickTool(page, label) {
    if (await isNew(page)) {
        await pickWide(page, label);
        return;
    }

    const button = page.locator(`.bw-toolbar button[title^="${label}"]`);
    if (!/is-active/.test(await button.getAttribute('class'))) {
        await button.click();
    }

    await expect(button).toHaveClass(/is-active/);
}

export async function discardChanges(page) {
    if (await isNew(page)) {
        await wallMenu(page).click();
        await menu(page).getByRole('button', { name: 'Discard unsaved changes' }).click();
    } else {
        await page.locator('.batch-discard').click();
    }
}

export const saveChanges = async page => (await isNew(page) ? save(page) : page.locator('.batch-save')).click();
export const leaveEditor = async page => (await isNew(page) ? done(page) : page.getByTitle('Exit edit mode')).click();
