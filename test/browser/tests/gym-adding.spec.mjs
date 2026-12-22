// A gym's sections from the first one on: who runs the gym adds a section and many boulders in a row, lets climbers do the
// same, a climber adds one and marks others as gone, and the gym brings them back. At the end the section is closed and the
// switch is off, so the next run finds an empty gym again. BW_PICTURES names a folder that gets a picture of each step.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const soon = { timeout: 1000 };

for (const width of [390, 1280]) {
    test(`a gym's sections are filled, by its team and by climbers, at ${width}`, async ({ page, world }) => {
        test.setTimeout(process.env.BW_PICTURES ? 300000 : 120000);
        const { emptyGym, users } = world;
        const at = `/gyms/${emptyGym}`;
        // A name of its own: a run that was cut short leaves its section open, and two of one name are refused.
        const slab = process.env.BW_PICTURES ? 'Slab' : `Slab ${width} ${Date.now()}`;
        const button = (name, within = page) => within.getByRole('button', { name, exact: true });
        const rows = page.locator('.section-boulder');
        const shot = pictures(page, width);
        const pick = async (color, grade) => {
            await clickUntil(button(color), () => expect(button(color)).toHaveAttribute('aria-pressed', 'true', soon));
            await button(grade).click();
            await expect(button(grade)).toHaveAttribute('aria-pressed', 'true');
        };
        const add = async (name, count) => {
            await button(name).click();
            await expect(page.getByRole('heading', { name: `Added just now: ${count}` })).toBeVisible();
            await expect(page.locator('.add-said')).toBeInViewport();
        };
        await page.setViewportSize({ width, height: 844 });

        // The first section.
        await setSwitch(page, users.hugo, at, false);
        await page.goto(at);
        const cookies = button('OK');
        await expect(cookies).toBeVisible();
        await clickUntil(cookies, () => expect(cookies).toHaveCount(0, soon));
        await shot('01-empty-gym');
        // "Your first" once only: the runs after find the closed section of this one.
        const addSection = page.getByRole('button', { name: /^Add (your first|a) section$/ });
        const name = page.getByLabel('Name of the section');
        await clickUntil(addSection, () => expect(name).toBeVisible(soon));
        await name.fill(slab);
        await shot('02-name-of-the-section');
        await button('Add').click();
        await expect(page.getByRole('heading', { level: 1, name: slab })).toBeVisible();
        const section = new URL(page.url()).pathname;
        await shot('03-empty-section');

        // Many boulders in a row, one of them twice.
        await page.getByRole('link', { name: 'Add boulders' }).click();
        await expect(button('Add boulder')).toBeDisabled();
        await shot('04-add', { screen: true });
        await pick('Red', '6A');
        // Where the form is longer than the screen, the bar lies over it: nothing shows between its ground and the tab bar.
        const [ground, tap, tabs] = await Promise.all(['.add-bar', '.add-bar .btn-primary', '.bw-tabbar'].map(part => page.locator(part).boundingBox()));
        if (width === 390) {
            expect(ground.y + ground.height).toBeGreaterThanOrEqual(tabs.y);
        }

        expect(tap.y + tap.height, 'the button ends above the tab bar').toBeLessThanOrEqual(tabs.y);
        await shot('05-picked', { screen: true });
        await add('Add boulder', 1);
        await expect(button('Red')).toHaveAttribute('aria-pressed', 'false');
        await pick('Blue', '6C');
        await add('Add boulder', 2);
        await pick('Red', '6A+');
        // In sight without scrolling, where the button is.
        await expect(page.getByText('Is it one of these?')).toBeInViewport();
        await shot('06-one-like-it', { screen: true });
        await add("It's another one, add it", 3);
        await shot('07-added', { screen: true });

        // Off: a climber looks and changes nothing, also not by the address.
        await signIn(page, users.finn, section);
        await expect(rows).toHaveCount(3);
        await expect(page.getByRole('link', { name: 'Add boulders' })).toHaveCount(0);
        await expect(page.getByText('Change this section')).toHaveCount(0);
        await shot('08-climber-while-off');
        await page.goto(`${section}/add`);
        await expect(page.locator('.add-note')).toBeVisible();
        await expect(button('Add boulder')).toHaveCount(0);
        await shot('09-climber-by-the-address');
        await page.goto(section);
        await rows.first().click();
        await expect(button('Send')).toBeVisible();
        await expect(button("It's gone from the wall")).toHaveCount(0);

        await setSwitch(page, users.hugo, at, true);
        await shot('10-switch');

        // On: the climber adds one, changes it, and marks two of the gym's as gone.
        await signIn(page, users.finn, section);
        await page.getByRole('link', { name: 'Add boulders' }).click();
        await pick('Green', '7A');
        await shot('11-climber-adds');
        await add('Add boulder', 1);
        await rows.first().click();
        await page.getByRole('link', { name: 'Edit', exact: true }).click();
        const more = page.getByLabel('Name', { exact: true });
        await clickUntil(page.getByText('Name and rule'), () => expect(more).toBeVisible(soon));
        await more.fill('Mantle and go');
        await page.getByLabel('Rule').fill('Without the edge');
        await shot('12-climber-edits');
        await button('Save').click();
        await expect(page.getByRole('heading', { level: 1, name: 'Mantle and go' })).toBeVisible();
        await shot('13-own-boulder');
        for (const [index, color] of ['Red', 'Blue'].entries()) {
            await page.goto(section);
            await rows.filter({ hasText: color }).first().click();
            await expect(page.getByRole('link', { name: 'Edit', exact: true })).toHaveCount(0);
            await clickUntil(button("It's gone from the wall"), () => expect(page.getByText('Is this boulder off the wall?')).toBeVisible(soon));
            if (index === 0) {
                await shot('14-is-it-gone');
            }

            await button("It's gone").click();
            await expect(page.getByRole('link', { name: `Archive of ${slab}` })).toBeVisible();
            await expect(button('Bring it back')).toHaveCount(0);
        }

        await shot('15-gone-for-the-climber');

        // The gym brings both back at once.
        await signIn(page, users.hugo, `${section}?archive=true`);
        await expect(rows).toHaveCount(2);
        await rows.first().click();
        await shot('16-gone-for-the-gym');
        const question = page.getByText('One climber marked this boulder and 1 other');
        await clickUntil(button('Bring back 2 this climber marked as gone'), () => expect(question).toBeVisible(soon));
        await shot('17-bring-back-both');
        await button('Bring them back').click();
        await expect(page.getByText('2 boulders brought back.')).toBeVisible();
        await shot('18-brought-back');

        // Reset and closed.
        await page.goto(section);
        await expect(rows).toHaveCount(4);
        // What is unfolded before the page is live folds again when it is.
        await expect(page.locator('#section-rename')).toBeEnabled();
        await clickUntil(page.getByText('Change this section'), () => expect(button('This section was reset')).toBeVisible(soon));
        await shot('19-change-the-section');
        await clickUntil(button('This section was reset'), () => expect(button('All of them are gone')).toBeVisible(soon));
        await shot('20-reset');
        await button('All of them are gone').click();
        await expect(page.getByText('No boulders here right now.')).toBeVisible();
        await button('Close this section').click();
        await shot('21-close');
        await button('Close it').click();
        await expect(page.getByText('This section is closed.')).toBeVisible();
        await shot('22-closed');
        await setSwitch(page, users.hugo, at, false);
        await page.goto(at);
        await expect(button('Add a section')).toBeVisible();
        await clickUntil(page.getByText(/^Closed sections/), () => expect(page.getByRole('link', { name: slab }).first()).toBeVisible(soon));
        await shot('23-closed-sections');
    });
}

// What the gym leaves to its climbers, read again from the server: a tap alone moves the box in the browser.
async function setSwitch(page, admin, gym, on) {
    await signIn(page, admin, `${gym}/settings`);
    const box = page.getByLabel('Climbers can add boulders and mark them as gone');
    await expect(async () => {
        if (await box.isChecked() !== on) {
            await box.click();
            await page.waitForTimeout(500);
        }

        await page.reload();
        expect(await box.isChecked()).toBe(on);
    }).toPass({ timeout: 30000 });
}

// A picture of the whole page, light and dark, and with `screen` also one of what is on the screen without scrolling. Each
// time nothing may be wider than the screen.
function pictures(page, width) {
    return async (name, { screen = false } = {}) => {
        const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(wide, `${name} does not scroll sideways`).toBeLessThanOrEqual(0);
        const folder = process.env.BW_PICTURES;
        if (!folder) {
            return;
        }

        await page.waitForTimeout(1500);
        for (const colorScheme of ['dark', 'light']) {
            await page.emulateMedia({ colorScheme });

            // The buttons fade from one scheme to the other.
            await page.waitForTimeout(400);
            if (screen) {
                await page.screenshot({ path: path.join(folder, `${name}-screen-${width}-${colorScheme}.png`) });
            }

            const height = await page.evaluate(() => document.documentElement.scrollHeight);
            await page.setViewportSize({ width, height: Math.max(844, height) });
            await page.waitForTimeout(300);
            await page.screenshot({ path: path.join(folder, `${name}-${width}-${colorScheme}.png`) });
            await page.setViewportSize({ width, height: 844 });
        }
    };
}
