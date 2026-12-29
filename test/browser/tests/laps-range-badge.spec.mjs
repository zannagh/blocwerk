// A circuit's range beside a long name on a phone: the badge stays on one line, and the name is cut instead.
import { test, expect, signIn, settled, workerKnows } from '../harness/fixtures.mjs';

// Both texts are set and measured in one go, so nothing the page draws later can come between.
const measure = page => page.locator('.title-row').evaluate(row => {
    const name = row.querySelector('h1');
    const badge = row.querySelector('.grade-badge');
    const [oldName, oldGrade] = [name.textContent, badge.textContent];
    name.textContent = 'Round the whole wall and back again';
    badge.textContent = '5';
    const single = badge.getBoundingClientRect().height;
    badge.textContent = '6A+–7B+';
    const { height, right } = badge.getBoundingClientRect();
    [name.textContent, badge.textContent] = [oldName, oldGrade];
    return height > 0 ? { oneLine: Math.abs(height - single) < 1, inside: right <= innerWidth } : null;
});

for (const [where, path] of [['wall app', '/walls'], ['offline client', '/v/walls']]) {
    test(`a range beside a long name stays on one line on a phone (${where})`, async ({ page, world }) => {
        const wall = world.walls.busy;
        await signIn(page, world.users.pam, `/walls/${wall.id}/boulders/${wall.boulder}`);
        await settled(page); // the offline client shows only what the wall app has saved
        await workerKnows(page); // and only once the worker has asked whose copy it is
        await page.goto(`${path}/${wall.id}/boulders/${wall.boulder}`);
        await expect(page.locator('.title-row .grade-badge')).toHaveText('5–6B', { timeout: 30000 });

        for (const width of [390, 360]) {
            await page.setViewportSize({ width, height: 844 });
            // Polled: the live page replaces the row, and a row that is gone has no height.
            await expect.poll(() => measure(page), { message: `${width} px` }).toEqual({ oneLine: true, inside: true });
        }
    });
}
