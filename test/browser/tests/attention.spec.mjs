// "Needs your attention" at phone width (seed/SeedAttention.cs): the red count on Profile without covering its icon,
// the row under the name, one answer on the page, and then nothing left anywhere.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { box } from '../harness/box.mjs';

test.use({ viewport: { width: 390, height: 844 } });

test('the count leads to the page, and an answer clears both', async ({ page, world, browserName }) => {
    // Each engine answers its own request: the run shares one seed.
    const owner = world.users[browserName === 'webkit' ? 'nandoWebkit' : 'nandoChromium'];
    await signIn(page, owner, '/profile');
    await page.goto('/profile');
    const tab = page.locator('.bw-tabbar a[href="/profile"]');
    const badge = tab.locator('.attention-count');
    await expect(badge).toHaveText('1');
    const [icon, count] = await Promise.all([box(tab.locator(':scope > svg')), box(badge)]);
    expect(count.left >= icon.right - 4 || count.bottom <= icon.top + 4).toBe(true);

    const row = page.locator('.attention-row');
    await expect(row).toContainText('Needs your attention');
    await expect(row.locator('.attention-count')).toHaveText('1');
    await row.click();

    const entry = page.locator('.attention-entry');
    await expect(entry).toContainText('wants to join Waiting');
    // A tap before the page is live does nothing; repeated until the entry is gone.
    await expect(async () => {
        const approve = entry.getByRole('button', { name: 'Approve as member' });
        if (await approve.count() > 0) {
            await approve.click({ timeout: 1000 });
        }
        await expect(page.locator('.attention-empty')).toContainText('Nothing waits for you', { timeout: 2000 });
    }).toPass();
    await expect(tab.locator('.attention-count')).toHaveCount(0);
});
