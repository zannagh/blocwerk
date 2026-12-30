// The filter of a gym's map, set and forgotten as a person does it.
import { expect, clickUntil } from './fixtures.mjs';
import { mapReady } from './gym-pages.mjs';

const soon = { timeout: 1000 };
const card = page => page.locator('.gym-map-sheet');

/** The button over the map; the list has one of its own. */
export const filterButton = page => page.locator('.gym-map-float .gym-map-filter');

/** The filter's pickers in the map's card. */
export async function openFilter(page) {
    await mapReady(page);
    await clickUntil(filterButton(page), () => expect(card(page).locator('.gym-map-title h2')).toHaveText('Filter', soon));
}

/** Leaves the one salmon boulder, whose dot is then tappable zoomed out, and closes the filter. */
export async function onlySalmon(page) {
    await openFilter(page);
    await card(page).getByRole('button', { name: 'Salmon', exact: true }).click();
    await card(page).getByRole('button', { name: 'Show 1 boulder', exact: true }).click();
    await expect(page.locator('.gym-map[data-card]')).toHaveCount(0);
    await expect(filterButton(page)).toHaveAttribute('aria-pressed', 'true');
}

/**
 * The filter is remembered for its person, and several specs use the same person on the same gym: a spec that opens that map
 * and expects no filter forgets what an earlier one left, first. Closes the map's card when one is open.
 */
export async function forgetFilter(page) {
    await mapReady(page);
    const close = card(page).locator('.gym-map-close');
    await clickUntil(close, () => expect(close).toHaveCount(0, soon));
    if (await filterButton(page).getAttribute('aria-pressed') !== 'true') {
        return;
    }
    await openFilter(page);
    const clear = card(page).getByRole('button', { name: 'Clear', exact: true });
    await clickUntil(clear, () => expect(clear).toBeDisabled(soon));
    await clickUntil(close, () => expect(close).toHaveCount(0, soon));
    await expect(filterButton(page)).toHaveAttribute('aria-pressed', 'false');
}
