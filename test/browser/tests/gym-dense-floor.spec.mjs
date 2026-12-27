// A floor of 121 boulders as a visitor and a member see it zoomed out (docs/gym-map-density.md): dots that do not chain, pills that
// do not lie over each other. BW_PICTURES names a folder that gets pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const live = page => expect(page.locator('.gym-plan-stage > svg')).toHaveAttribute('data-live', 'true');

// What the visitor's drawing shows now: the boxes of the pills' parts and the middle and radius of each dot, on the page.
const shown = page => page.locator('.gym-plan-stage > svg').evaluate(svg => {
    const rects = nodes => nodes.filter(n => getComputedStyle(n).display !== 'none').map(n => n.getBoundingClientRect());
    const pills = [...svg.querySelectorAll('.gym-plan-pill')].map(pill => ({
        name: pill.querySelector('.gym-plan-name')?.textContent,
        boxes: rects([...pill.querySelectorAll('.gym-plan-pill-bg, .gym-plan-count-bg')]).map(r => [r.left, r.top, r.right, r.bottom]),
    }));
    const dots = [...svg.querySelectorAll('.gym-plan-dot')].map(c => {
        const r = c.getBoundingClientRect();
        return [r.left + r.width / 2, r.top + r.height / 2, r.width / 2];
    });
    return { pills, dots, large: svg.hasAttribute('data-large') };
});

// Pills keep 2 px apart.
const meet = (a, b) => a[0] - 2 < b[2] && a[2] + 2 > b[0] && a[1] - 2 < b[3] && a[3] + 2 > b[1];

for (const width of [390, 1280]) {
    test(`on a floor of 121 boulders the visitor's dots stay apart and no pill covers another at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
        await page.goto(`/public/gyms/${world.mapGyms.dense.id}`);
        await live(page);
        await expect.poll(async () => (await shown(page)).pills.length).toBeGreaterThan(5);
        await page.waitForTimeout(300);
        const { pills, dots, large } = await shown(page);

        // Zoomed out the dots are marks without grades, as large as their room allows.
        expect(large).toBe(false);
        // 121 boulders; one in seven has no place on the floor, and a thin section has room for fewer than it has.
        expect(dots.length).toBeGreaterThan(75);
        let touching = 0;
        dots.forEach(([x, y, r], i) => {
            // (The seed puts boulders of a section too small for them on the same spot: those are one dot.)
            const near = dots.some(([u, v, q], j) => j !== i && Math.hypot(u - x, v - y) > 0.5 && Math.hypot(u - x, v - y) < r + q - 0.5);
            touching += near ? 1 : 0;
        });
        expect(touching, 'dots lying on another dot').toBeLessThanOrEqual(Math.ceil(dots.length * 0.2));
        expect(Math.min(...dots.map(d => d[2]))).toBeGreaterThanOrEqual(1.4);

        // No part of a pill meets a part of another pill.
        const all = pills.flatMap(p => p.boxes.map(box => ({ name: p.name, box })));
        const clashes = all.flatMap((a, i) => all.slice(i + 1).filter(b => b.name !== a.name && meet(a.box, b.box)).map(b => `${a.name} / ${b.name}`));
        expect(clashes).toEqual([]);
    });
}

for (const width of [390, 1280]) {
    for (const colorScheme of ['light', 'dark']) {
        test(`pictures of the dense floor, visitor and member, at ${width}, ${colorScheme}`, async ({ page, world }) => {
            test.skip(!process.env.BW_PICTURES, 'BW_PICTURES names no folder');
            await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
            await page.emulateMedia({ colorScheme });
            const gym = world.mapGyms.dense;
            await page.goto(`/public/gyms/${gym.id}`);
            await live(page);
            await page.waitForTimeout(500);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `visitor-${width}-${colorScheme}.png`) });

            await signIn(page, world.users.finn, `/gyms/${gym.id}`);
            const cookies = page.getByRole('button', { name: 'OK', exact: true });
            await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
            await page.waitForSelector('.gym-map-sheet[data-at]');
            await page.waitForTimeout(800);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `member-${width}-${colorScheme}.png`) });
        });
    }
}
