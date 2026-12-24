// Profile → Account → "Linked accounts": closed as long as there is nothing to say, and open with the answer when somebody
// comes back from linking a login. The way to the provider and back is OAuthFlow's in the unit tests; here the page is
// opened at the address it ends at.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const ANSWERS = {
    linked: 'Account linked.',
    protected: 'sign in to the other one and link this account\'s login there',
    already: 'That account is already linked to this profile.'
};

const section = page => page.locator('#linked-accounts');

// The live page replaces the prerendered one, and the cookie notice comes only with the live one.
const live = page => expect(page.getByRole('button', { name: 'OK', exact: true })).toBeVisible();

test('without an answer it is closed', async ({ page, world }) => {
    await signIn(page, world.users.carol, '/profile?tab=account');
    await expect(section(page)).toBeVisible();
    await expect(section(page)).not.toHaveAttribute('open');
    await live(page);
    await expect(section(page)).toBeVisible();
    await expect(section(page)).not.toHaveAttribute('open');
    await expect(section(page).getByRole('status')).toHaveCount(0);
});

for (const [result, sentence] of Object.entries(ANSWERS)) {
    test(`after "${result}" it is open with the answer`, async ({ page, world }) => {
        await signIn(page, world.users.carol, `/profile?link=${result}`);
        await expect(section(page).getByRole('status')).toBeVisible();
        await expect(section(page).getByRole('status')).toContainText(sentence);
        await live(page);
        await expect(section(page).getByRole('status')).toBeVisible();
        await expect(section(page).getByRole('status')).toContainText(sentence);
    });
}
