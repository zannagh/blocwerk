// The Account tab of the own profile: the password card keeps what is entered before the page is live, and a sharing switch
// is off until then: it is saved at the tap, so it must not look as if it were saved by a page that is not there yet.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

test('the password card keeps what was entered before the page was live', async ({ page, world }) => {
    await signIn(page, world.users.uma, '/activity');
    await openFirstHtml(page, '/profile?tab=account');
    const card = page.locator('#password-section');
    await card.locator('> summary').click();
    const save = card.locator('.btn-primary');
    await expect(save).toBeDisabled();
    // Two that differ: the page's answer shows that it knows both, and nothing is stored.
    const entered = { '#login-username': 'early.climber', '#login-current-password': 'not mine', '#login-password': 'long enough 1', '#login-password-confirm': 'long enough 2' };
    for (const [field, value] of Object.entries(entered)) {
        await page.locator(field).fill(value);
    }

    await goLive(page);
    await expect(card).toHaveAttribute('open');
    for (const [field, value] of Object.entries(entered)) {
        await expect(page.locator(field)).toHaveValue(value);
    }
    await expect(page.locator('#login-password-confirm')).toBeFocused();
    await save.click();
    await expect(card.getByRole('alert')).toHaveText("The passwords don't match.");
});

test('the sharing switches and the sign-out are off until the page is live', async ({ page, world }) => {
    await signIn(page, world.users.erin, '/activity');
    await openFirstHtml(page, '/profile?tab=account');
    const waiting = [page.locator('#gym-sharing-section input'), page.getByLabel('Allow sharing my info on public walls'),
        page.locator('#sign-out-everywhere button'), page.locator('.profile-tab').first()];
    for (const control of waiting) {
        await expect(control).toBeDisabled();
    }
    await goLive(page);
    for (const control of waiting) {
        await expect(control).toBeEnabled();
    }
});
