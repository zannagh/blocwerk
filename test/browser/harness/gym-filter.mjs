// The filter a person leaves on a gym's map is remembered for them, and several specs use the same person on the same gym:
// a spec that opens that map and expects no filter forgets what an earlier one left, first.
import { expect, clickUntil } from './fixtures.mjs';

export async function forgetFilter(page) {
    const clear = page.locator('.gym-map-clear');
    if (await clear.count() > 0) {
        await clickUntil(clear, () => expect(clear).toHaveCount(0, { timeout: 1000 }));
    }
}
