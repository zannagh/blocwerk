// Wall Training from switching a user on to their project, on desktop and phone, light and dark.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { addHoldAndSave, checkLayout, editHolds, switchOnTess, tapPhoto, uploadPhoto } from '../harness/wall-training.mjs';
import { done, railTool, save, top } from '../harness/wall-wide.mjs';

/** Longer than a press after an answer is ignored (TrainingLabelEditor.Settling). */
const settle = page => page.waitForTimeout(900);

for (const [size, phone, seed] of [['desktop', null, 1], ['phone', 'iPhone 13', 2]]) {
    test.describe(size, () => {
        test.use({ phone });

        test(`${size}: switch on, upload a photo, delete it`, async ({ page, world }, testInfo) => {
            await switchOnTess(page, world);
            await checkLayout(page, testInfo, `${size}-admin`);

            await signIn(page, world.users.tess, '/tools');
            await page.getByRole('link', { name: 'Improve the hold detector' }).click();
            await expect(page.getByRole('heading', { name: 'Wall Training' })).toBeVisible();
            // A picture of its own per browser and attempt: the same one twice is refused as a duplicate.
            const picture = seed * 100 + testInfo.retry + (testInfo.project.name === 'webkit' ? 50 : 0);
            const project = await uploadPhoto(page, picture);
            // Detection runs in the background and may wait for a recognition slot; the page says so, shows the
            // search while it runs, or the editor once it is done. The labelling itself is tested on the seeded photo below.
            await expect(page.getByText(/Detecting holds|Looking for holds|Tracing outlines|[Hh]olds? found|holds\. Fix their outlines/).first()).toBeVisible();
            await checkLayout(page, testInfo, `${size}-project`);

            await page.goto('/wall-training');
            await expect(page.locator(`.projects a[href="${project}"] small`)).toHaveText('Not finished');
            await checkLayout(page, testInfo, `${size}-list`);

            await page.locator(`.projects a[href="${project}"]`).click();
            await expect(async () => {
                await page.getByRole('button', { name: 'Delete project' }).click();
                await expect(page.getByRole('button', { name: 'Yes, delete it' })).toBeVisible({ timeout: 1000 });
            }).toPass();
            await page.getByRole('button', { name: 'Yes, delete it' }).click();
            await page.waitForURL(/\/wall-training$/);
            await expect(page.locator(`.projects a[href="${project}"]`)).toHaveCount(0);
        });
    });
}

test('somebody who was never on is kept off, and stays in the list', async ({ page, world }, testInfo) => {
    await signIn(page, world.users.tara, '/administration/wall-training');
    const row = page.locator('tr', { hasText: 'Quinn' });
    const search = page.getByRole('textbox', { name: 'Search users by name' });
    await expect(async () => {
        await search.fill('Quinn');
        await search.press('Tab');
        await page.getByRole('button', { name: 'Search' }).click();
        await expect(row).toBeVisible({ timeout: 1000 });
    }).toPass();
    // An earlier attempt on the same server may have done it already.
    const keepOff = row.getByRole('button', { name: 'Keep off' });
    if (await keepOff.count()) {
        await checkLayout(page, testInfo, 'admin-never-on');
        await keepOff.click();
    }
    await expect(row).toContainText('switched off');
    await expect(keepOff).toHaveCount(0);

    await page.reload();
    await expect(row).toContainText('switched off');
    await expect(page.locator('[data-training-total]')).toContainText('No total limit is set');
});

test('what the photos are used for is shown once, before the first upload', async ({ page, world }, testInfo) => {
    const reader = world.users[`reader-${testInfo.project.name === 'webkit' ? 'webkit' : 'chromium'}-${testInfo.retry}`];
    await signIn(page, reader, '/wall-training');
    const notice = page.getByRole('dialog', { name: 'What your photos are used for' });
    const upload = page.locator('form[data-training-upload]');
    await expect(notice).toBeVisible();
    await expect(notice).toContainText('A model that was already trained keeps what it learned');
    await checkLayout(page, testInfo, 'notice');

    // Not now: the page stays, without the upload; the text can be opened again.
    await clickUntil(notice.getByRole('button', { name: 'Not now' }), () => expect(notice).toHaveCount(0, { timeout: 1000 }));
    await expect(upload).toHaveCount(0);
    await page.getByRole('button', { name: 'Read it' }).click();
    await notice.getByRole('button', { name: 'I have read this' }).click();
    await expect(upload).toBeVisible();

    await page.reload();
    await expect(upload).toBeVisible();
    await expect(notice).toHaveCount(0);
});

test('a save from a page left behind is refused and its change stays unsaved', async ({ page, world }, testInfo) => {
    // Every browser and attempt taps spots of its own: the seeded photo keeps the holds earlier ones added.
    const row = 0.12 + (testInfo.project.name === 'webkit' ? 0.16 : 0) + testInfo.retry * 0.08;
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: 'Seeded photo' }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);
    const behind = await page.context().newPage();
    await behind.goto(page.url());
    // The seeded photo is shared by the browsers of one run, so count from what it has now.
    const hint = page.locator('.training-editor .hint');
    await expect(hint).toContainText(/^\d+ holds/);
    const start = Number((await hint.textContent()).match(/^(\d+) holds/)[1]);
    await expect(behind.locator('.training-editor .hint')).toContainText(`${start} holds`);

    await addHoldAndSave(page, 0.15, row);
    await expect(save(page)).toHaveText('Saved');

    await addHoldAndSave(behind, 0.85, row);
    await expect(behind.getByRole('status').filter({ hasText: 'saved meanwhile from another page' })).toBeVisible();
    await expect(save(behind)).toHaveText('Save 1');

    await behind.getByRole('button', { name: 'Load the newest labels' }).click();
    await expect(behind.locator('.training-editor .hint')).toContainText(`${start + 1} holds`);
});

test('an area drawn with one drag is saved and shown', async ({ page, world }, testInfo) => {
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: 'Seeded photo' }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);
    const areasTab = page.getByRole('tab', { name: /Areas/ });
    await clickUntil(areasTab, async () => {
        await expect(areasTab).toHaveAttribute('aria-selected', 'true', { timeout: 1000 });
    });
    const before = await page.locator('.areas li').count();

    await page.getByRole('button', { name: 'Ignore', exact: true }).click();
    await page.getByRole('combobox', { name: 'Why ignore it' }).selectOption({ label: 'a person' });
    const surface = page.locator('.area-surface');
    await surface.scrollIntoViewIfNeeded();
    const box = await surface.boundingBox();
    const top = 0.1 + (testInfo.project.name === 'webkit' ? 0.4 : 0) + testInfo.retry * 0.1;
    await page.mouse.move(box.x + box.width * 0.1, box.y + box.height * top);
    await page.mouse.down();
    await page.mouse.move(box.x + box.width * 0.3, box.y + box.height * (top + 0.2), { steps: 5 });
    await page.mouse.up();

    await expect(page.locator('.areas li')).toHaveCount(before + 1);
    await expect(page.locator('.areas li').last()).toContainText('Ignore: a person');

    // Back to the holds with the box unsaved: refused, nothing is dropped.
    await page.getByRole('tab', { name: 'Holds' }).click();
    await expect(page.getByRole('status').filter({ hasText: 'Save or remove the drawn areas first.' })).toBeVisible();
    await expect(areasTab).toHaveAttribute('aria-selected', 'true');
    await expect(page.locator('.areas li')).toHaveCount(before + 1);

    await page.getByRole('button', { name: 'Save areas' }).click();
    await expect(page.getByRole('status').filter({ hasText: 'Areas saved.' })).toBeVisible();
    await expect(areasTab).toContainText(`Areas (${before + 1})`);
});

test('confirm freezes a version that waits for an administrator, and withdrawing takes it back', async ({ page, world }, testInfo) => {
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    // The first of this browser's ready photos still not finished: an earlier attempt withdrew (or confirmed) its own.
    await page.locator('.projects a', { hasText: `Ready photo ${testInfo.project.name} ` })
        .filter({ has: page.locator('small', { hasText: /^Not finished$/ }) }).first().click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);

    // Source and "every hold" are seeded: the sheet knows them, and asks only about people.
    const sheet = page.getByRole('dialog', { name: 'Finish' });
    await clickUntil(page.getByRole('button', { name: 'Finish this photo' }), () => expect(sheet).toBeVisible({ timeout: 1000 }));
    await expect(sheet).toContainText('Say whether a person is in the photo.');
    const send = sheet.getByRole('button', { name: 'Send for training' });
    await expect(send).toBeDisabled();
    await sheet.getByRole('group', { name: 'Is a person in the photo?' }).getByRole('radio', { name: 'No' }).check();
    await checkLayout(page, testInfo, 'finish');
    await send.click();
    await expect(page.getByRole('heading', { name: 'Thank you' })).toBeVisible();

    const versions = page.locator('.versions li');
    await expect(versions).toHaveCount(1);
    await expect(versions.first()).toContainText('waiting for an administrator');
    await expect(page.locator('.facts')).toContainText('Confirmed');
    const projectPage = new URL(page.url()).pathname;

    // The administrator sees the version with its source and lets it into training. It is the newest one waiting, so
    // the last of the list; older ones are training-review.spec's and stay as they are.
    await signIn(page, world.users.tara, '/administration/wall-training');
    const oneByOne = page.getByRole('button', { name: 'One by one' });
    await clickUntil(oneByOne, () => expect(oneByOne).toHaveAttribute('aria-pressed', 'true', { timeout: 1000 }));
    const count = page.getByText(/^\d+ waiting$/);
    const total = Number((await count.textContent()).split(' ')[0]);
    for (let number = 2; number <= total; number++) {
        await page.getByRole('button', { name: 'Later' }).click();
        await expect(page.getByRole('heading', { name: `Photo ${number} of ${total}` })).toBeVisible();
    }
    await expect(page.locator('.review-panel dl')).toContainText('Taken by the sender');
    await page.getByRole('button', { name: 'Approve', exact: true }).click();
    await expect(page.getByRole('status').filter({ hasText: 'Photo approved.' })).toBeVisible();
    await expect(count).toHaveText(`${total - 1} waiting`);

    await signIn(page, world.users.tess, projectPage);
    await expect(versions.first()).toContainText('approved for training');
    const confirmWithdraw = page.getByRole('button', { name: 'Yes, withdraw' });
    await clickUntil(page.getByRole('button', { name: 'Withdraw', exact: true }), async () => {
        await expect(confirmWithdraw).toBeVisible({ timeout: 1000 });
    });
    await confirmWithdraw.click();
    await expect(page.getByText('Withdrawn. The photo and its versions are gone')).toBeVisible();
    await expect(versions.first()).toContainText('withdrawn');
});

test('an administrator downloads the training data', async ({ page, world }) => {
    await signIn(page, world.users.tara, '/administration/wall-training');
    const download = page.getByRole('link', { name: 'Download', exact: true });
    await expect(download).toBeVisible();
    const [file] = await Promise.all([page.waitForEvent('download'), download.click()]);

    expect(file.suggestedFilename()).toMatch(/^wall-training-\d{8}-\d{6}\.zip$/);
    const bytes = await (await import('node:fs/promises')).readFile(await file.path());
    expect(bytes.subarray(0, 2).toString()).toBe('PK');

    await page.reload();
    await expect(page.locator('.exports li').first()).toContainText('photos');
});

test('the holds nobody checked yet can be stepped through', async ({ page, world }, testInfo) => {
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: 'Seeded photo' }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);

    const list = page.getByRole('group', { name: 'Holds not checked yet' });
    await expect(list).toContainText('not checked yet');
    await clickUntil(list.getByRole('button', { name: 'Next not checked' }), async () => {
        await expect(list).toContainText('(looking at 1)', { timeout: 1000 });
    });
    await expect(page.getByRole('button', { name: /Save Changes/ })).toHaveCount(0);

    // Deleting a hold that was not checked takes it off the list once saved. Each browser deletes its own seeded hold.
    const before = Number((await list.textContent()).match(/(\d+) not checked yet/)[1]);
    const [x, y] = testInfo.project.name === 'webkit' ? [0.6, 0.6] : [0.3, 0.4];
    await page.reload();
    await expect(list).toContainText('not checked yet');
    await editHolds(page, 'Delete hold');
    await tapPhoto(page, x, y);
    await expect(save(page)).toHaveText('Save 1');
    await save(page).click();
    await expect(save(page)).toHaveText('Saved');
    if (before > 1) {
        await expect(list).toContainText(`${before - 1} not checked yet`);
    } else {
        await expect(list).toHaveCount(0);
    }
});

test('the holds are gone through one by one: the unsure one first, "Right" goes on, the way back takes it back', async ({ page, world }, testInfo) => {
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: `Look over ${testInfo.project.name === 'webkit' ? 'webkit' : 'chromium'} ${testInfo.retry}` }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);
    const list = page.getByRole('group', { name: 'Holds not checked yet' });
    await expect(list).toContainText('3 not checked yet');
    await clickUntil(page.getByRole('button', { name: 'Edit the holds' }), () => expect(top(page)).toBeVisible({ timeout: 1500 }));
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    await expect(railTool(page, 'Select')).toHaveAttribute('aria-pressed', 'true');

    const place = page.locator('.wall-walk b');
    const right = page.locator('.wall-hold-card').getByRole('button', { name: 'Right', exact: true });
    await page.locator('.wall-layers input[value="unchecked"]').check();
    await expect(place).toHaveText('1 hold not checked yet');
    await page.getByTitle('Next hold').click();
    await expect(place).toHaveText('1 of 1');
    await expect(page.locator('.wall-walk')).toContainText('The detector was unsure here');
    await page.screenshot({ path: testInfo.outputPath('look-over.png') });

    // The unsure one is answered: the other two light up, and the walk is at one of them. Two taps are one answer: the hold
    // that stands there after the first tap was not looked at.
    await right.dblclick();
    await expect(place).toHaveText(/^[12] of 2$/);
    await settle(page);
    await expect(place).toHaveText(/^[12] of 2$/);
    await right.click();
    await expect(place).toHaveText('1 of 1');
    await settle(page);
    // The last one: the button that takes it back is there after the first tap, and is not pressed by the second.
    await right.dblclick();
    await expect(page.locator('.wall-walk')).toContainText('Nothing is left to look at');
    await settle(page);
    await expect(page.locator('.wall-walk')).toContainText('Nothing is left to look at');

    // The way back leads to the hold before. The walk says so at once, its card comes with the server's answer: a press
    // before that, on the card of the last hold, is about the hold the walk stands at, and a double tap about no other. All in
    // one go, so it is always before.
    await expect(page.getByRole('button', { name: 'Not sure after all' })).toBeVisible();
    await page.evaluate(() => {
        document.querySelector('.wall-walk [data-step="-1"]').click();
        const back = [...document.querySelectorAll('.wall-hold-card button')].find(b => b.textContent.trim() === 'Not sure after all');
        back.click();
        back.click();
    });
    await expect(place).toHaveText('1 of 1');

    // Every answer was saved by itself.
    await expect(save(page)).not.toHaveText(/Save \d/);
    await done(page).click();
    await page.reload();
    await expect(list).toContainText('1 not checked yet');
});

test('a double tap on "Right" on the page answers for one hold', async ({ page, world }, testInfo) => {
    await switchOnTess(page, world);
    await signIn(page, world.users.tess, '/wall-training');
    await page.locator('.projects a', { hasText: `Two taps ${testInfo.project.name === 'webkit' ? 'webkit' : 'chromium'} ${testInfo.retry}` }).click();
    await page.waitForURL(/\/wall-training\/[0-9a-f-]{36}$/);
    const list = page.getByRole('group', { name: 'Holds not checked yet' });
    const right = list.getByRole('button', { name: 'Right', exact: true });
    await clickUntil(list.getByRole('button', { name: 'Next not checked' }), () => expect(right).toBeVisible({ timeout: 1000 }));
    await right.dblclick();
    await expect(list).toContainText('2 not checked yet');
    await settle(page);
    await page.reload();
    await expect(list).toContainText('2 not checked yet');
});
