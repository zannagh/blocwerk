// The pages of a gym (info, map, sections): turned on a phone, side by side in a wide window.
import { expect, clickUntil } from './fixtures.mjs';

/** The map is laid out and drawn; its script says so on the stage. */
export const mapReady = page => expect(page.locator('.gym-map-stage')).toHaveAttribute('data-free', /\d/);

/** Which page fills the screen, by where the track rests; null while it moves, or where the pages stand side by side. */
export const pageAtRest = page => page.evaluate(() => {
    const track = document.querySelector('.gym-pages .wall-carousel:not(.carousel-pending)');
    if (!track?._bwCarousel || getComputedStyle(track).display === 'grid') {
        return null;
    }
    const at = track.scrollLeft / track.clientWidth;
    return Math.abs(at - Math.round(at)) < 0.01 ? track.children[Math.round(at)].className.match(/gym-(\w+)-page/)[1] : null;
});

/** Turns to a page by its name above the pages; does nothing where they all show at once. */
export async function turnTo(page, name) {
    await expect(page.locator('.gym-pages .wall-carousel:not(.carousel-pending)')).toBeVisible();
    const tab = page.locator('.gym-pages nav[aria-label="Pages"] > *').filter({ hasText: new RegExp(`^${name}$`), visible: true });
    if (await tab.isVisible()) {
        await clickUntil(tab, () => expect(tab).toHaveAttribute('aria-current', 'page', { timeout: 1000 }));
        const track = page.locator('.gym-pages .wall-carousel');
        if (await track.evaluate(el => getComputedStyle(el).display !== 'grid')) {
            await expect.poll(() => pageAtRest(page)).toBe({ Info: 'info', Map: 'map', Sections: 'list' }[name]);
        }
    }
}
