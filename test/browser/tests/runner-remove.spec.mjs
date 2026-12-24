// An administrator removes a revoked 3D runner with two taps; its name and failures stay under "Removed runners".
// Pictures at phone size, light and dark, in BW_PICTURES.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

test('an administrator removes a revoked 3D runner', async ({ page, world, browserName }) => {
    test.skip(browserName !== 'chromium', 'the removal changes the seeded runners');
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, world.users.tara, '/administration/runners');
    const picture = pictures(page, 390);
    const listed = page.locator('.runners > .runner-list > li');
    const old = listed.filter({ hasText: 'Old GPU' });
    const removed = page.locator('.runner-removed');
    // The list is read once the page is live, so a runner on it means the buttons answer.
    await expect(old).toBeVisible({ timeout: 60000 });
    await expect(listed.filter({ hasText: 'Garage PC' }).getByRole('button', { name: 'Revoke' })).toBeVisible();
    await expect(listed.filter({ hasText: 'Garage PC' }).getByRole('button', { name: 'Remove' })).toHaveCount(0);

    await old.getByRole('button', { name: 'Remove' }).click();
    await expect(old).toContainText('Its name and its failures stay readable below, under Removed runners.');
    await old.scrollIntoViewIfNeeded();
    await picture('runner-remove-question', { screen: true });
    await old.getByRole('button', { name: 'Really remove?' }).click();

    await expect(old).toHaveCount(0);
    await expect(removed.locator('summary')).toHaveText('Removed runners (1)');
    await expect(removed).toHaveJSProperty('open', false);
    await removed.locator('summary').click();
    const entry = removed.locator('li');
    await expect(entry).toContainText('Old GPU');
    await expect(entry).toContainText(/owned by Rudi · removed \d{1,2} \w{3} \d{4}/);
    await expect(entry).toContainText('out of memory');
    await removed.scrollIntoViewIfNeeded();
    await picture('runner-removed-opened', { screen: true });

    await page.reload();
    await expect(removed.locator('summary')).toHaveText('Removed runners (1)', { timeout: 60000 });
    await expect(old).toHaveCount(0);
    await removed.locator('summary').click();
    await expect(entry).toContainText('out of memory');
});
