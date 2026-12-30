import { expect } from '@playwright/test';

// What the canvas of a gym's page shows of a floor of 26 x 20 with its outline from 1,1 to 25,19.

// What the map leaves free over the canvas (top, right, bottom, left), as gym-map.js says it on the stage.
export async function freeOf(page) {
    const stage = page.locator('.gym-map-stage');
    await expect(stage).toHaveAttribute('data-free', /\d/); // not there before the map is laid out
    return (await stage.getAttribute('data-free')).split(' ').map(Number);
}

// The gym's page shows the outline (1,1 to 25,19) in what the legend, the floating buttons and the sheet leave free, as gym-map.js fits it.
export async function onPage(page, x, y) {
    const box = await page.locator('.gym-map canvas').boundingBox();
    const [top, right, bottom, left] = await freeOf(page);
    const [w, h] = [box.width - left - right, box.height - top - bottom];
    const s = Math.min(w / 24, h / 18, 60);
    return [box.x + left + (w - 24 * s) / 2 + (x - 1) * s, box.y + top + (h - 18 * s) / 2 + (y - 1) * s];
}

// How far the canvas's pixel at a spot of the floor is from these variables painted over each other.
export async function offColour(page, spot, ...names) {
    const at = await onPage(page, ...spot);
    return page.locator('.gym-map canvas').evaluate((c, [[px, py], variables]) => {
        const box = c.getBoundingClientRect();
        const k = c.width / c.clientWidth;
        const drawn = c.getContext('2d').getImageData(Math.round((px - box.left) * k), Math.round((py - box.top) * k), 1, 1).data;
        const g = Object.assign(document.createElement('canvas'), { width: 1, height: 1 }).getContext('2d');
        for (const name of variables) {
            g.fillStyle = getComputedStyle(c.closest('.gym-map')).getPropertyValue(name).trim();
            g.fillRect(0, 0, 1, 1);
        }
        const wanted = g.getImageData(0, 0, 1, 1).data;
        return Math.max(...[0, 1, 2, 3].map(i => Math.abs(drawn[i] - wanted[i])));
    }, [at, names]);
}

// The middle of the salmon dot, the section's one boulder, on the page; null while none is drawn.
export const salmon = page => page.locator('.gym-map canvas').evaluate(c => {
    const { data } = c.getContext('2d').getImageData(0, 0, c.width, c.height);
    const found = [];
    for (let i = 0; i < data.length; i += 4) {
        if (Math.abs(data[i] - 240) < 6 && Math.abs(data[i + 1] - 138) < 6 && Math.abs(data[i + 2] - 112) < 6) {
            found.push([(i / 4) % c.width, Math.floor(i / 4 / c.width)]);
        }
    }
    const box = c.getBoundingClientRect();
    const k = c.width / c.clientWidth;
    const middle = n => (Math.min(...found.map(p => p[n])) + Math.max(...found.map(p => p[n]))) / 2 / k;
    return found.length ? [box.left + middle(0), box.top + middle(1)] : null;
});
