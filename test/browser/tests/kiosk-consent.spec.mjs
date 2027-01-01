// The consent to appear on the wall's kiosk tablet, given and withdrawn on the Members page: a PIN that is too short is
// refused, a saved one is not shown again, Escape closes the dialog, and withdrawing holds after a reload. Ola of the
// Members wall does it (seed/SeedMembers.cs) and is not on the tablet afterwards, so no other spec sees a difference.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const use = page => page.getByRole('button', { name: 'Use Kiosk mode on this wall' });
const shown = page => page.getByText("You appear on this wall's kiosk tablet");
const dialog = page => page.getByRole('dialog', { name: 'Use Kiosk mode on this wall' });

// The page is drawn before it is live: press until the press was heard.
async function openDialog(page, opener) {
    await expect(async () => {
        await opener.click({ timeout: 2000 });
        await expect(dialog(page)).toBeVisible({ timeout: 2000 });
    }).toPass();
}

async function withdraw(page) {
    await expect(async () => {
        await page.getByRole('button', { name: 'Remove me' }).click({ timeout: 2000 });
        await expect(page.getByRole('button', { name: 'Yes, remove me' })).toBeVisible({ timeout: 2000 });
    }).toPass();
    await page.getByRole('button', { name: 'Yes, remove me' }).click();
    await expect(use(page)).toBeVisible();
}

test('a member puts themselves on the kiosk with a PIN and takes themselves off again', async ({ page, context, world, baseURL }) => {
    await context.addCookies([{ name: 'cookie_consent', value: 'accepted', url: baseURL }]);
    await signIn(page, world.users.ola, `/walls/${world.walls.members.id}?view=members`);
    await expect(page.locator('.wall-carousel:not(.carousel-pending)')).toBeVisible();

    // An earlier try that stopped halfway has left them on the tablet.
    await expect(use(page).or(shown(page))).toBeVisible();
    if (await shown(page).isVisible()) {
        await withdraw(page);
    }

    await openDialog(page, use(page));
    const usePin = dialog(page).getByRole('checkbox', { name: 'Protect my pick with a PIN' });
    const pin = dialog(page).locator('#kiosk-pin');
    const refused = dialog(page).getByText('The PIN has to be 4 to 8 digits.');
    await usePin.check();
    await pin.fill('12');
    await dialog(page).getByRole('button', { name: 'Add me to the kiosk' }).click();
    await expect(refused).toBeVisible();

    await pin.fill('4821');
    await dialog(page).getByRole('button', { name: 'Add me to the kiosk' }).click();
    await expect(dialog(page)).toHaveCount(0);
    await expect(shown(page)).toBeVisible();

    // Typed and left with Escape: the next opening starts empty, with no message.
    const change = page.getByRole('button', { name: 'Change PIN' });
    await openDialog(page, change);
    await usePin.check();
    await pin.fill('12');
    await dialog(page).getByRole('button', { name: 'Save' }).click();
    await expect(refused).toBeVisible();
    await pin.press('Escape');
    await expect(dialog(page)).toHaveCount(0);

    await openDialog(page, change);
    await expect(refused).toHaveCount(0);
    await usePin.check();
    await expect(pin).toHaveValue('');
    await pin.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    await expect(shown(page)).toBeVisible();

    await withdraw(page);
    await page.reload();
    await expect(use(page)).toBeVisible();
    await expect(shown(page)).toHaveCount(0);
});
