// An app admin hands a gym over so that nobody else keeps a role in it: the choice is off, the question says what it does,
// and the gym's log tells afterwards what was taken from whom. In a gym of its own, which is hidden again at the end.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { turnTo } from '../harness/gym-pages.mjs';
import { pictures } from '../harness/pictures.mjs';

const soon = { timeout: 1000 };

for (const width of [390, 1280]) {
    test(`a gym is handed over and nobody else keeps a role, at ${width}`, async ({ page, world }) => {
        test.setTimeout(process.env.BW_PICTURES ? 180000 : 90000);
        const name = `Kletterkeller ${width} ${Date.now()}`;
        const button = (label, within = page) => within.getByRole('button', { name: label, exact: true });
        const shot = pictures(page, width);
        await page.setViewportSize({ width, height: 844 });

        // The app admin adds it, so it is theirs first.
        await signIn(page, world.users.tara, '/gyms/create');
        await expect(async () => {
            await page.getByLabel('Name', { exact: true }).fill(name);
            await page.getByLabel('Street and number').fill('Werkstr. 7');
            await page.getByLabel('Town').fill('Ulm');
            await page.getByLabel('Town').blur();
            await expect(button('Continue')).toBeEnabled(soon);
        }).toPass({ timeout: 30000 });
        await button('Continue').click();
        await page.getByRole('button', { name: /[Aa]dd the gym$/ }).click();
        await page.waitForURL(/\/gyms\/[0-9a-f-]{36}$/);
        const gym = new URL(page.url()).pathname;
        await expect(page.getByText('You are its maintainer')).toBeVisible();
        await expect(page.getByText('Do you run this gym?')).toHaveCount(0);

        // Whoever does not run it can ask to.
        await signIn(page, world.users.hugo, gym);
        await turnTo(page, 'Info');
        await expect(page.getByText('Do you run this gym?')).toBeVisible();
        await expect(page.getByRole('button', { name: 'Claim this gym' })).toBeVisible();
        await shot('t1-is-this-your-gym');

        await signIn(page, world.users.tara, '/administration/gym-requests');
        const row = page.locator('.report-row', { hasText: name });
        await expect(async () => {
            await page.getByLabel('Name of the gym').fill(name);
            await button('Find the gym').click();
            await expect(row).toBeVisible(soon);
        }).toPass({ timeout: 30000 });
        await button('Hand over', row).click();
        await expect(page.getByText('Nothing yet.')).toBeVisible();
        await page.getByLabel(/^E-mail address or login name/).fill('theo@browser.test');
        await button('Find the account').click();
        await button('Hand over to Theo').click();
        const question = page.locator('.confirm-action');
        const alone = question.getByLabel('Take the role from everybody else');
        await expect(alone).not.toBeChecked();
        await expect(question).toContainText('Whoever runs it now stays one of its admins.');
        await shot('t2-question');
        await alone.check();
        await expect(question).toContainText('Everybody else who runs it or helps loses their role, and open invitations stop working.');
        await shot('t3-nobody-else');
        await button('Hand over', question).click();
        await expect(page.getByRole('status').filter({ hasText: `Theo runs ${name} now. 1 other person lost their role.` })).toBeVisible();
        await clickUntil(button('Hand over', row), () => expect(page.locator('.gym-log-list li')).toHaveCount(2, soon));
        await expect(page.locator('.gym-log-list')).toContainText('Tara gave up their role: admin.');
        await shot('t4-log');
        await button('Hide', row).click();
        await expect(page.getByText(`${name} is hidden now.`)).toBeVisible();
    });
}
