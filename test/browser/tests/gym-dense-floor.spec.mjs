// A floor of 121 boulders as a visitor and a member see it zoomed out (docs/gym-map-density.md): dots that do not chain, pills that
// do not lie over each other. BW_PICTURES names a folder that gets pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { mapReady } from '../harness/gym-pages.mjs';

const live = page => expect(page.locator('.gym-plan-stage > svg')).toHaveAttribute('data-live', 'true');

// What the visitor's drawing shows now: the boxes of the pills' parts and the middle and radius of each dot, on the page.
const shown = page => page.locator('.gym-plan-stage > svg').evaluate(svg => {
    const rects = nodes => nodes.filter(n => getComputedStyle(n).display !== 'none').map(n => n.getBoundingClientRect());
    const pills = [...svg.querySelectorAll('.gym-plan-pill')].map(pill => ({
        name: pill.querySelector('.gym-plan-name')?.textContent,
        boxes: rects([...pill.querySelectorAll('.gym-plan-pill-bg, .gym-plan-count-bg')]).map(r => [r.left, r.top, r.right, r.bottom]),
        count: rects([...pill.querySelectorAll('.gym-plan-count-bg')]).map(r => [r.left, r.top, r.right, r.bottom])[0] ?? null,
        section: (([x, y, u, v], r, b) => [r.left + (x - b.x) * r.width / b.width, r.top + (y - b.y) * r.height / b.height, r.left + (u - b.x) * r.width / b.width, r.top + (v - b.y) * r.height / b.height])(
            pill.dataset.box.split(' ').map(Number), svg.getBoundingClientRect(), svg.viewBox.baseVal),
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
        expect(dots.length).toBeGreaterThan(90);
        // The thin strip on top has its dots, none of them under the next section.
        const strip = pills.find(p => p.name === 'Traversenwand').section;
        expect(dots.filter(([x, y]) => y > strip[1] && y < strip[3] && x > strip[0] && x < strip[2]).length, 'dots on the Traversenwand strip').toBeGreaterThan(15);
        let touching = 0;
        dots.forEach(([x, y, r], i) => {
            // (The seed puts boulders of a section too small for them on the same spot: those are one dot.)
            const near = dots.some(([u, v, q], j) => j !== i && Math.hypot(u - x, v - y) > 0.5 && Math.hypot(u - x, v - y) < r + q - 0.5);
            touching += near ? 1 : 0;
        });
        expect(touching, 'dots lying on another dot').toBeLessThanOrEqual(Math.ceil(dots.length * 0.2));
        expect(Math.min(...dots.map(d => d[2]))).toBeGreaterThanOrEqual(1.4);

        // A section's number stands in or right beside its own section: its middle is within the section's box, a pill's height more.
        for (const { name, count, section } of pills.filter(p => p.count)) {
            const middle = (count[1] + count[3]) / 2;
            expect(middle, `the number of ${name}`).toBeGreaterThan(section[1] - 22);
            expect(middle, `the number of ${name}`).toBeLessThan(section[3] + 22);
        }

        // No part of a pill meets a part of another pill.
        const all = pills.flatMap(p => p.boxes.map(box => ({ name: p.name, box })));
        const clashes = all.flatMap((a, i) => all.slice(i + 1).filter(b => b.name !== a.name && meet(a.box, b.box)).map(b => `${a.name} / ${b.name}`));
        expect(clashes).toEqual([]);
    });
}

// Zoomed in on the dense floor the dots grow and carry their grades, whatever the floor's density.
for (const width of [390, 1280]) {
    test(`zoomed in on a floor of 121 boulders the visitor's dots carry their grades at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
        await page.goto(`/public/gyms/${world.mapGyms.dense.id}`);
        await live(page);
        const svg = page.locator('.gym-plan-stage > svg');
        await expect(svg).not.toHaveAttribute('data-large', '');
        await expect(page.locator('.gym-plan-dot-grade:visible')).toHaveCount(0);

        // Ctrl and the wheel, as a pinch on a touchpad, until the drawing is at 2.3 times the whole floor's scale (at most 80 px per
        // unit; the map's most is 90). The Blockhaus has boulders 0.2 apart: the room for a grade comes only at 140 px per unit.
        const scale = () => svg.evaluate(el => el.getBoundingClientRect().width / el.viewBox.baseVal.width);
        // The drawing is sized in the frame after the observer sees the stage: the whole floor's scale is read once it holds still.
        let last = 0;
        await expect.poll(async () => {
            const now = await scale();
            const still = Math.abs(now - last) < 0.01;
            last = now;
            return still;
        }).toBe(true);
        const goal = Math.max(25, Math.min(80, 2.3 * last));
        const at = await svg.boundingBox();
        await page.mouse.move(at.x + at.width / 2, at.y + at.height / 2);
        await page.keyboard.down('Control');
        await expect.poll(async () => {
            await page.mouse.wheel(0, -60);
            return (await scale()) >= goal;
        }, { intervals: [100] }).toBe(true);
        await page.keyboard.up('Control');
        await expect(svg).toHaveAttribute('data-large', '', { timeout: 10000 });
        await expect.poll(() => page.locator('.gym-plan-dot-grade:visible').count(), 'grades showing on the zoomed-in floor').toBeGreaterThan(0);
        // The dots there are the large ones.
        const radii = await page.locator('.gym-plan-dot').evaluateAll(cs => cs.map(c => c.getBoundingClientRect().width / 2));
        expect(Math.max(...radii)).toBeGreaterThan(11);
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
            await mapReady(page);
            await page.waitForTimeout(800);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `member-${width}-${colorScheme}.png`) });

            // Zoomed in on the floor's middle with ctrl and the wheel: the dots grow and carry their grades.
            const canvas = page.locator('.gym-map canvas');
            const box = await canvas.boundingBox();
            await page.mouse.move(box.x + box.width * (width === 390 ? 0.3 : 0.5), box.y + box.height * (width === 390 ? 0.55 : 0.4));
            await page.keyboard.down('Control');
            for (let i = 0; i < 24; i++) {
                await page.mouse.wheel(0, -60);
                await page.waitForTimeout(60);
            }
            await page.keyboard.up('Control');
            await page.waitForTimeout(900);
            await page.screenshot({ path: path.join(process.env.BW_PICTURES, `member-zoomed-${width}-${colorScheme}.png`) });
        });
    }
}
