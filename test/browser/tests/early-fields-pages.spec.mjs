// The forms outside of a boulder's page can be typed into as soon as they show, before they are live. What was entered then
// is still there afterwards, and the page knows it: each test ends with an answer the page gives only if it does.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { openFirstHtml, goLive } from '../harness/going-live.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });

// Types into each field in turn, lets the page go live, and looks that everything is still there, the cursor included.
async function enterEarly(page, url, fields) {
    await openFirstHtml(page, url);
    for (const [field, value] of fields) {
        await page.locator(field).fill(value);
    }
    await goLive(page);
    for (const [field, value] of fields) {
        await expect(page.locator(field)).toHaveValue(value);
    }
    await expect(page.locator(fields.at(-1)[0])).toBeFocused();
}

test('signing up keeps what was entered before the page was live', async ({ page }) => {
    await openFirstHtml(page, '/signup');
    const send = button(page, 'Send verification code');
    await expect(send).toBeDisabled();
    await page.locator('#su-username').fill('early.climber');
    await page.locator('#su-email').fill('early@example.org');
    await page.locator('.signup-terms input').check();
    await page.locator('#su-password').fill('short');

    await goLive(page);
    await expect(page.locator('#su-username')).toHaveValue('early.climber');
    await expect(page.locator('#su-email')).toHaveValue('early@example.org');
    await expect(page.locator('.signup-terms input')).toBeChecked();
    await expect(page.locator('#su-password')).toHaveValue('short');
    // The page asks for one thing after the other: name, password, address, rules.
    await send.click();
    await expect(page.getByRole('alert')).toHaveText('Password must be at least 8 characters.');
    await page.locator('#su-password').fill('long enough now');
    await page.locator('.signup-terms input').uncheck();
    await send.click();
    await expect(page.getByRole('alert')).toHaveText('Please agree to the community rules to create an account.');
});

test('a forgotten password: the address typed early is kept', async ({ page }) => {
    await enterEarly(page, '/forgot-password', [['#fp-email', 'early@example.org']]);
    await expect(button(page, 'Send reset code')).toBeEnabled();
});

test('a new password: what was entered before the page was live counts', async ({ page }) => {
    await enterEarly(page, '/reset-password', [['#rp-email', 'early@example.org'], ['#rp-code', '123456'], ['#rp-password', 'short']]);
    await button(page, 'Reset password').click();
    await expect(page.getByRole('alert')).toHaveText('Password must be at least 8 characters.');
});

test('an invite pasted before the page was live is read', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/activity');
    await enterEarly(page, '/walls', [['.join-input', 'https://example.org/not-an-invite']]);
    await button(page, 'Join').click();
    await expect(page.locator('.error-toast')).toContainText("That isn't an invite link for this site or an invite token.");
});

test('a gym searched before the page was live is searched for', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/activity');
    await enterEarly(page, '/gyms', [['.join-input >> nth=0', 'Nowhere to be found']]);
    await expect(page.getByText('No gym matches. You can suggest it.')).toBeVisible();
    // The page's own list, read at the same time, does not come over it.
    await page.waitForTimeout(500);
    await expect(page.getByText('No gym matches. You can suggest it.')).toBeVisible();
});

test('a new gym keeps what was entered before the page was live', async ({ page, world }) => {
    await signIn(page, world.users.tara, '/activity');
    await enterEarly(page, '/gyms/create', [['#gym-name', 'Early Block'], ['#gym-street', 'Musterstr. 1'], ['#gym-town', 'Freiburg']]);
    await button(page, 'Continue').click();
    await expect(button(page, 'Add the gym')).toBeEnabled();
});

test('a new API key is made as it was entered before the page was live', async ({ page, world }, testInfo) => {
    // For an administrator changing walls is ticked at first: taken away early, it stays away.
    await signIn(page, world.users.tara, '/activity');
    const name = `Early ${testInfo.project.name} ${testInfo.retry}${testInfo.repeatEachIndex}`;
    const [walls, climbs] = ['Allow this key to change walls', 'Allow this key to log climbs by grade'].map(text => page.locator('.apikey-create').getByLabel(text));
    await openFirstHtml(page, '/settings/api-keys');
    await expect(button(page, 'Documentation')).toBeDisabled();
    await expect(walls).toBeChecked();
    await walls.uncheck();
    await climbs.check();
    await page.locator('#apikey-name').fill(name);

    await goLive(page);
    await expect(button(page, 'Create key')).toBeEnabled();
    await expect(page.locator('#apikey-name')).toHaveValue(name);
    await expect(walls).not.toBeChecked();
    await expect(climbs).toBeChecked();
    await button(page, 'Create key').click();
    const row = page.locator('.apikey-row', { hasText: name });
    await expect(row).toBeVisible();
    await expect(row.locator('.apikey-scope')).toHaveCount(0);
    await expect(row.getByLabel('Log climbs by grade')).toBeChecked();
});
