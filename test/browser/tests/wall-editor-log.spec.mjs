// What fails in the browser while a wall is edited stands in the server's log: in today's editor (Alice's wall) and in the
// new one (Wes's Large wall).
import fs from 'node:fs';
import path from 'node:path';
import { test, expect, signIn, clickUntil, leaveEditors } from '../harness/fixtures.mjs';
import { outDir } from '../harness/environment.mjs';

test.afterEach(({ page }) => leaveEditors(page));

/** The lines of the log that hold `text`. */
const lines = text => fs.readFileSync(path.join(outDir, 'app.log'), 'utf8').split('\n').filter(line => line.includes(text));
const vanished = (face, wall) => lines(`The page of the ${face} wall editor on wall ${wall.id} was gone`).length;

const openEditor = async (page, user, wall) => {
    await signIn(page, user, `/walls/${wall.id}`);
    await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
};

for (const [face, user, wall] of [['old', 'alice', 'alpha'], ['new', 'wes', 'large']]) {
    test(`a script that fails in the ${face} editor is in the log, and so is a page that vanished`, async ({ page, world }) => {
        const place = world.walls[wall];
        // Letters only: the log keeps no long numbers and nothing that looks like a key.
        const mark = `probe ${Array.from({ length: 12 }, () => 'abcdefghij'[Math.floor(Math.random() * 10)]).join('')}`;
        await openEditor(page, world.users[user], place);
        const known = vanished(face, place);
        // The editor is watched a moment after it shows; the same error is told once.
        await expect.poll(async () => {
            await page.evaluate(text => {
                setTimeout(() => { throw new Error(`${text} thrown`); }, 0);
                Promise.reject(new Error(`${text} rejected "Anna Example" https://host.example/v/somekey`));
            }, mark);
            await page.waitForTimeout(200);
            return [lines(`${mark} thrown`).length, lines(`${mark} rejected`).length];
        }).toEqual([1, 1]);
        for (const line of lines(mark)) {
            expect(line).toContain(`A script failed in the ${face} wall editor on wall ${place.id}: `);
            expect(line).not.toMatch(/Anna|somekey/);
        }

        // Left in the ordinary way, it did not vanish.
        await page.reload();
        await clickUntil(page.getByTitle('Edit wall'), () => expect(page.locator('.bw-toolbar')).toBeVisible({ timeout: 1500 }));
        await expect.poll(() => page.evaluate(() => sessionStorage.getItem('bwEditorOpen'))).toBe(place.id);
        expect(vanished(face, place)).toBe(known);

        // A tab the browser ends says no goodbye: what the tab had stored is still there at the next load.
        await page.evaluate(id => window.addEventListener('pagehide', () => sessionStorage.setItem('bwEditorOpen', id)), place.id);
        await page.reload();
        await expect.poll(() => vanished(face, place)).toBe(known + 1);
    });
}
