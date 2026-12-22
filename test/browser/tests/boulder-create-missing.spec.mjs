// A new boulder's buttons are disabled until it has a name (draft) and a hold (publish); the line under them says which.
import { test, expect, signIn, leaveEditors } from '../harness/fixtures.mjs';

test.afterEach(({ page }) => leaveEditors(page));

test('the line under the disabled buttons says what is missing', async ({ page, world }) => {
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}/boulders/create`);
    const missing = page.locator('#boulder-missing');
    const draft = page.getByRole('button', { name: 'Save as Draft' });
    const publish = page.getByRole('button', { name: /^Publish/ });
    const name = page.locator('#bw-boulder-name');

    // The page suggests a name of its own; emptied again until the page is live and takes it.
    await expect(async () => {
        await name.fill('');
        await name.blur();
        await expect(missing).toHaveText('Give it a name to save it, and choose at least one hold to publish it.', { timeout: 1000 });
    }).toPass({ timeout: 30000 });
    await expect(draft).toBeDisabled();
    await expect(draft).toHaveAccessibleDescription(/Give it a name/);

    await name.fill('Traverse');
    await name.blur();
    await expect(missing).toHaveText('Choose at least one hold to publish it.');
    await expect(draft).toBeEnabled();
    await expect(publish).toBeDisabled();
});
