// The whole way of a training photo on a phone: what it is used for, the upload, "Right", Finish, and what the list says.
// For these accounts the seeded database answers in the detector's place, so the holds are the same everywhere (SeedTrainingWalkers).
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { checkLayout, uploadPhoto } from '../harness/wall-training.mjs';
import { top } from '../harness/wall-wide.mjs';

test.use({ phone: 'iPhone 13' });

// A press right after an answer is ignored, so a double tap answers once.
const settle = page => page.waitForTimeout(900);

test('phone: from what the photos are used for to the state in the list', async ({ page, world }, testInfo) => {
    test.setTimeout(150000);
    const browser = testInfo.project.name === 'webkit' ? 'webkit' : 'chromium';
    const look = name => page.screenshot({ path: testInfo.outputPath(`${name}.png`) });
    await page.emulateMedia({ colorScheme: 'light' });
    await signIn(page, world.users[`walker-${browser}-${testInfo.retry}`], '/wall-training');

    const notice = page.getByRole('dialog', { name: 'What your photos are used for' });
    await expect(notice).toBeVisible();
    await look('1-notice');
    // The upload is there only once the answer is stored; the dialog alone is gone for a moment while the page comes alive.
    await clickUntil(notice.getByRole('button', { name: 'I have read this' }),
        () => expect(page.locator('form[data-training-upload]')).toBeVisible({ timeout: 1000 }));
    await expect(notice).toHaveCount(0);

    const project = await uploadPhoto(page, 900 + testInfo.retry);
    const list = page.getByRole('group', { name: 'Holds not checked yet' });
    // The search may be watched: its end waits for a press. A search that was over before the page opened shows the holds at once.
    await clickUntil(page.getByRole('button', { name: 'Look it over' }),
        () => expect(list).toContainText('3 not checked yet', { timeout: 1000 }), { timeout: 45000 });
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await checkLayout(page, testInfo, '2-uploaded');
    await page.emulateMedia({ colorScheme: 'light' });

    // The editor's window, and the walk through the holds not checked yet.
    await clickUntil(page.getByRole('button', { name: 'Edit the holds' }), () => expect(top(page)).toBeVisible({ timeout: 1500 }));
    await page.getByRole('button', { name: 'Layers and highlights' }).click();
    await page.getByRole('radio', { name: 'Not checked yet' }).check();
    await look('3-layers');
    await page.locator('.wall-layers').getByRole('button', { name: 'Close' }).click();
    const place = page.locator('.wall-walk b');
    const right = page.locator('.wall-hold-card').getByRole('button', { name: 'Right', exact: true });
    await page.getByTitle('Next hold').click();
    await expect(place).toHaveText('1 of 1');
    await expect(page.locator('.wall-walk')).toContainText('The detector was unsure here');
    await look('4-unsure');

    // The question stands under the photo with the other buttons: nothing of it lies on the walk's card, or outside the screen.
    const [button, walk] = [await right.boundingBox(), await page.locator('.wall-walk').boundingBox()];
    expect(button.y).toBeGreaterThanOrEqual(walk.y + walk.height);
    expect(button.y + button.height).toBeLessThanOrEqual(page.viewportSize().height);
    expect(button.height).toBeGreaterThanOrEqual(36);

    await right.click();
    await expect(place).toHaveText(/^[12] of 2$/);
    await look('5-next');
    await settle(page);
    await right.click();
    await expect(place).toHaveText('1 of 1');
    await settle(page);
    await right.click();
    await expect(page.locator('.wall-walk')).toContainText('Nothing is left to look at');
    await look('6-all-checked');
    await top(page).getByRole('button', { name: 'Leave the editor' }).click();
    await expect(top(page)).toHaveCount(0);
    await expect(list).toHaveCount(0);

    // Three questions. Somebody else's photo asks for a reason, the owner's does not.
    const sheet = page.getByRole('dialog', { name: 'Finish' });
    const answer = (question, choice) => sheet.getByRole('group', { name: question }).getByRole('radio', { name: choice, exact: true }).check();
    await page.getByRole('button', { name: 'Finish this photo' }).click();
    await expect(sheet).toBeVisible();
    const send = sheet.getByRole('button', { name: 'Send for training' });
    await expect(send).toBeDisabled();
    // What sending says is in sight beside the button, before anything is scrolled.
    await expect(sheet.getByText('By sending you say:')).toBeInViewport();
    await look('7-finish');
    await answer('Does every hold in the photo have an outline?', 'Yes, all of them');
    await answer('Is a person in the photo?', 'No');
    await answer('Who took the photo?', 'Somebody else');
    await expect(sheet.getByRole('combobox', { name: 'Why may you share it?' })).toBeVisible();
    await expect(send).toBeDisabled();
    await look('8-somebody-else');
    await answer('Who took the photo?', 'I did');
    await expect(send).toBeEnabled();
    await checkLayout(page, testInfo, '9-ready');
    await page.emulateMedia({ colorScheme: 'light' });
    await send.click();

    await expect(page.getByRole('heading', { name: 'Thank you' })).toBeVisible();
    await checkLayout(page, testInfo, '10-thank-you');
    await page.getByRole('link', { name: 'Next photo' }).click();
    await page.waitForURL(/\/wall-training$/);
    await expect(page.locator(`.projects a[href="${project}"] small`)).toHaveText('Waiting for an administrator');
    await checkLayout(page, testInfo, '11-list');
});
