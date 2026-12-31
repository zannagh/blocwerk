// Styles on a gym's boulders: the gym names one, a climber says it of another, the section and the map are filtered by it,
// and both take it back. BW_PICTURES names a folder that gets pictures of it, light and dark.
import path from 'node:path';
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { openFilter } from '../harness/gym-filter.mjs';

const card = page => page.locator('.boulder-styles-card');
const chip = page => card(page).getByRole('button', { name: /^Dynamic/ });

async function shoot(page, name) {
    if (!process.env.BW_PICTURES) {
        return;
    }
    for (const [width, colorScheme] of [[390, 'light'], [360, 'dark']]) {
        await page.setViewportSize({ width, height: 844 });
        await page.emulateMedia({ colorScheme });
        await page.waitForTimeout(700);
        await page.screenshot({ path: path.join(process.env.BW_PICTURES, `${test.info().project.name}-${name}-${width}-${colorScheme}.png`) });
    }
}

async function fits(page) {
    const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(wide, 'the page does not scroll sideways').toBeLessThanOrEqual(0);
}

/** The gym's word on a boulder, in its form. Also puts right what a try that broke off left behind. */
async function gymSays(page, world, boulder, on) {
    await signIn(page, world.users.hugo, `${boulder}/edit`);
    const pick = page.locator('.form-tags [data-style="dynamic"]');
    await clickUntil(pick, () => expect(pick).toHaveAttribute('aria-pressed', String(on), { timeout: 1000 }));
    if (on) {
        await fits(page);
        await pick.scrollIntoViewIfNeeded();
        await shoot(page, 'styles-form');
    }
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`${boulder}$`));
}

/** The climber's vote; the chip is off while it is saved. */
async function climberSays(page, on) {
    const more = card(page).getByRole('button', { name: '+ Other' });
    if (await card(page).locator('.tag-mine').count() === 0 && on) {
        await clickUntil(more, () => expect(chip(page)).toBeVisible({ timeout: 1000 }));
    }
    // Never "no chip is mine": between the server's drawing and the live page there is no chip at all.
    const done = on ? card(page).locator('.tag-mine') : card(page).getByText('Nothing yet.');
    await clickUntil(chip(page), () => expect(done).toBeVisible({ timeout: 1000 }));
    await expect(card(page).getByRole('button', { name: /^(\+ Other|Show fewer)$/ })).toBeEnabled();
    await expect(card(page).getByRole('alert')).toHaveCount(0);
}

test('a climber says a style, finds the boulder by it in the section and on the map, and takes it back', async ({ page, world }) => {
    test.setTimeout(120000);
    const gym = world.mapGyms.floors;
    const section = `/gyms/${gym.id}/sections/${gym.sections.Mushroom}`;
    const rows = page.locator('a.section-boulder');
    await page.setViewportSize({ width: 360, height: 844 });
    await signIn(page, world.users.tilda, section);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    // Other specs may have set boulders here: what counts is that the same ones are there at the end.
    await expect(rows.first()).toBeVisible();
    const hanging = await rows.count();
    const mine = await rows.filter({ hasText: 'Salmon' }).getAttribute('href');
    const theirs = await rows.filter({ hasNotText: 'Salmon' }).last().getAttribute('href');

    await gymSays(page, world, theirs, true);
    await signIn(page, world.users.tilda, mine);
    await expect(card(page).getByRole('heading', { name: 'Votes' })).toBeVisible();
    await climberSays(page, true);
    await expect(chip(page)).toHaveAccessibleName('Dynamic, 1 climber');
    await fits(page);
    await card(page).evaluate(c => c.scrollIntoView({ block: 'center' }));
    await shoot(page, 'styles-card');

    await page.goto(section);
    const like = page.getByLabel('Style or holds');
    await expect(async () => {
        await like.selectOption({ label: 'Dynamic' }, { timeout: 1000 });
        await expect(rows).toHaveCount(2, { timeout: 1000 });
    }).toPass();
    await expect(page.locator('.section-set')).toHaveText(['The gym says dynamic', 'Climbers say dynamic']);
    expect(await rows.evaluateAll(all => all.map(a => a.getAttribute('href')))).toEqual([theirs, mine]);
    await expect(page.getByText('Pale dots are what climbers say.')).toBeVisible();
    await fits(page);
    await shoot(page, 'styles-section');
    await page.setViewportSize({ width: 320, height: 844 });
    const [words, picker] = [await page.getByText('Style or holds', { exact: true }).boundingBox(), await like.boundingBox()];
    expect(words.height, 'the label stands on one line').toBeLessThan(30);
    expect(picker.x, 'the picker stands beside its label').toBeGreaterThan(words.x + words.width);
    expect(picker.x + picker.width, 'the picker is not cut off').toBeLessThanOrEqual(304);
    await page.setViewportSize({ width: 360, height: 844 });

    await page.goto(`/gyms/${gym.id}`);
    await openFilter(page);
    const mapLike = page.locator('.gym-map-sheet').getByLabel('Style or holds');
    // The title is there before the sheet has opened far enough to use the picker.
    await expect(mapLike).toBeInViewport({ ratio: 1 });
    await mapLike.selectOption({ label: 'Dynamic' }, { timeout: 15000 });
    await expect(page.getByText('Pale dots are what climbers say.')).toBeVisible();
    await page.getByRole('button', { name: 'Show 2 boulders' }).click();
    await expect(page.locator('.gym-map[data-card]')).toHaveCount(0);
    await expect(page.locator('.gym-list-bar h2')).toHaveText('2 boulders match');
    await fits(page);
    await shoot(page, 'styles-map');

    await page.goto(mine);
    await expect(chip(page)).toHaveAccessibleName('Dynamic, 1 climber');
    await climberSays(page, false);
    await gymSays(page, world, theirs, false);
    await page.goto(section);
    await expect(rows).toHaveCount(hanging);
    await expect(like).toHaveCount(0);
});

// Where the gym offers styles the filter has one picker more, and a phone on its side has no height for it to spare.
test('on a phone on its side every picker of the filter stands clear of the buttons that stay, styles offered', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    const section = `/gyms/${gym.id}/sections/${gym.sections.Mushroom}`;
    await page.setViewportSize({ width: 360, height: 844 });
    await signIn(page, world.users.tilda, section);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await expect(cookies).toBeVisible();
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    const boulder = await page.locator('a.section-boulder').last().getAttribute('href');

    await gymSays(page, world, boulder, true);
    try {
        await page.setViewportSize({ width: 844, height: 390 });
        await signIn(page, world.users.tilda, `/gyms/${gym.id}`);
        await openFilter(page);
        const sheet = page.locator('.gym-map-sheet');
        await expect(sheet.getByLabel('Style or holds')).toBeVisible();
        const done = sheet.locator('.btn-primary');
        await page.waitForTimeout(1000);
        for (const name of ['Easiest', 'Hardest', 'Style or holds']) {
            const picker = sheet.getByLabel(name);
            await expect.soft.poll(async () => {
                const [box, buttons] = [await picker.boundingBox(), await done.boundingBox()];
                return Math.round(box.y + box.height - buttons.y);
            }, { message: `${name}: px it reaches into the buttons` }).toBeLessThanOrEqual(0);
        }
        const [last, bar] = [await done.boundingBox(), await page.locator('.bw-tabbar').boundingBox()];
        expect(last.y + last.height).toBeLessThanOrEqual(bar.y + 1);
    } finally {
        await page.setViewportSize({ width: 360, height: 844 });
        await gymSays(page, world, boulder, false);
    }
});
