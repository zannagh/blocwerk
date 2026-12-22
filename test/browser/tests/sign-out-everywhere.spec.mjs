// "Sign out everywhere" on live pages in two browsers: the page that presses it leaves for the signed-out page once and
// stays signed out, and the other browser's open page, which makes no request by itself, leaves at its next click.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const card = page => page.locator('#sign-out-everywhere');
const ask = page => card(page).getByRole('button', { name: 'Sign out everywhere', exact: true });
const confirm = page => card(page).getByRole('button', { name: 'Yes, sign out everywhere' });

// Opens the question, which also proves that the page is connected.
async function openQuestion(page, user) {
    await signIn(page, user, '/profile?tab=account');
    await clickUntil(ask(page), () => expect(confirm(page)).toBeVisible({ timeout: 1000 }));
}

// The paths of the documents the tab loads from now on.
function visits(page) {
    const paths = [];
    page.on('framenavigated', frame => {
        if (frame === page.mainFrame()) {
            paths.push(new URL(frame.url()).pathname);
        }
    });
    return paths;
}

async function expectSignedOut(page) {
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', 'anon');
    await page.waitForLoadState('load');
    await page.goto('/profile?tab=account');
    await expect(page.locator('meta[name="bw-partition"]')).toHaveAttribute('content', 'anon');
    await expect(card(page)).toHaveCount(0);
}

test('it signs out this browser and the other one, and another person stays signed in', async ({ page, browser, baseURL, world }) => {
    const elsewhere = await browser.newContext({ baseURL });
    const stranger = await browser.newContext({ baseURL });
    try {
        const other = await elsewhere.newPage();
        const carol = await stranger.newPage();
        await openQuestion(other, world.users.alice);
        await signIn(carol, world.users.carol, '/profile?tab=account');
        await openQuestion(page, world.users.alice);

        const seen = visits(page);
        await confirm(page).click();
        await page.waitForURL(url => !url.pathname.startsWith('/profile'));
        await expectSignedOut(page);
        expect(seen.filter(path => path === '/account/logout'), 'one way out, not two that cancel each other').toHaveLength(1);

        // Any click will do; this one would only close the question.
        await card(other).getByRole('button', { name: 'Cancel' }).click();
        await other.waitForURL(url => !url.pathname.startsWith('/profile'));
        await expectSignedOut(other);

        await carol.reload();
        await expect(card(carol)).toBeVisible();
    } finally {
        await elsewhere.close();
        await stranger.close();
    }
});
