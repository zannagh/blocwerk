// A form of the sign-in page whose cookie is gone (the browser cleared its cookies while the page was open) says so and leads
// back to the page, where it works. It used to end on a blank page. The kiosk's form stands for all of them: each password sent
// here would count against the limit per address and minute, which sign-in-ways.spec.mjs in two browsers can reach. The key is
// the right one, since a wrong one counts too.
import { test, expect } from '../harness/fixtures.mjs';

test('a form without its cookie is explained, and works from there', async ({ page, context, world }) => {
    await page.goto('/oauth-select?returnUrl=%2Fprofile%3Ftab%3Daccount');
    const send = async () => {
        await page.getByText('Register this device as a wall kiosk').click();
        await page.getByLabel('Kiosk key').fill(world.kioskToken);
        await page.getByRole('button', { name: 'Register kiosk' }).click();
    };

    await context.clearCookies();
    const answer = page.waitForResponse(r => new URL(r.url()).pathname === '/kiosk/register');
    await send();
    expect((await answer).status()).toBe(400);
    await expect(page.getByRole('heading')).toHaveText('Please try that once more');

    await page.getByRole('link', { name: 'Back to the form' }).click();
    await expect(page).toHaveURL(/\/oauth-select\?returnUrl=%2Fprofile%3Ftab%3Daccount$/);
    await send();
    await page.waitForURL(/\/walls\/[0-9a-f-]{36}/);
});
