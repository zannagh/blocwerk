// Back from a boulder (a dot tapped, the router's own navigation) shows the gym's map at the zoom and pan it was left at
// (gym-map-keep.js); a visit that leads to the gym anew starts at the whole floor.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { forgetFilter } from '../harness/gym-filter.mjs';
import { salmon } from '../harness/gym-map-canvas.mjs';

const stage = page => page.locator('.gym-map-stage');
const scale = async page => Number(await stage(page).getAttribute('data-scale'));
const kept = page => page.evaluate(() => history.state?.bwGymView ?? null);

// The scale holds still: the map is fitted once the canvas has its size, and again after the sheet has moved.
async function resting(page) {
    let last = 0;
    await expect.poll(async () => {
        const now = await scale(page);
        const still = now > 0 && Math.abs(now - last) < 0.01;
        last = now;
        return still;
    }).toBe(true);
    return last;
}

for (const width of [390, 1280]) {
    test(`Back from a tapped boulder shows the map at the zoom and pan it was left at, at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const gym = world.mapGyms.floors;
        await signIn(page, world.users.finn, `/gyms/${gym.id}`);
        const cookies = page.getByRole('button', { name: 'OK', exact: true });
        await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
        await page.waitForSelector('.gym-map-sheet[data-at]');
        await forgetFilter(page);

        // The salmon boulder is the one dot a filter makes tappable zoomed out.
        const button = name => page.getByRole('button', { name, exact: true });
        const title = page.locator('.gym-map-title h2');
        await clickUntil(button('Filter'), () => expect(title).toHaveText('Filter', { timeout: 1000 }));
        await button('Salmon').click();
        await button('Show 1 boulder').click();
        await expect(title).toHaveText('1 boulder here matches');
        const whole = await resting(page);
        await expect.poll(() => salmon(page)).not.toBeNull();
        const dot = await salmon(page);

        // Nothing is kept while the map is as fitted: a fresh visit does not pin the whole floor.
        await page.waitForTimeout(400);
        expect(await kept(page)).toBeNull();

        // Zoom about the dot (it stays where it lies), then drag the map: the dot moves by what was dragged.
        await page.mouse.move(...dot);
        await page.keyboard.down('Control');
        await expect.poll(async () => {
            await page.mouse.wheel(0, -60);
            return (await scale(page)) >= whole * 1.8;
        }, { intervals: [100] }).toBe(true);
        await page.keyboard.up('Control');
        await resting(page);
        await page.mouse.move(dot[0] + 90, dot[1] + 90);
        await page.mouse.down();
        await page.mouse.move(dot[0] + 60, dot[1] + 70, { steps: 5 });
        await page.mouse.up();
        const before = await scale(page);
        expect(before).toBeGreaterThan(whole * 1.7);

        // The link is followed at once, before the view has rested: what is kept is what was on screen.
        await expect.poll(() => salmon(page)).not.toBeNull();
        await page.mouse.click(...await salmon(page));
        await page.getByRole('link', { name: "Open the boulder's page" }).click();
        await expect(page).toHaveURL(/\/boulders\//);
        await page.goBack();
        await expect(stage(page)).toBeVisible();
        await expect.poll(() => scale(page)).toBeCloseTo(before, 1);
        await expect(page.locator('.gym-map-whole')).toBeVisible();

        // A visit that leads to the gym anew, by its link, starts at the whole floor.
        await page.getByRole('link', { name: 'Gyms', exact: true }).click();
        await page.locator(`a[href="/gyms/${gym.id}"]`).first().click();
        await expect(stage(page)).toBeVisible();
        await expect.poll(() => scale(page)).toBeCloseTo(whole, 1);
        await forgetFilter(page);
    });
}

// A click on the sheet's link that only opens the page elsewhere (a new tab) does not leave the map: it goes on keeping its view.
for (const modifier of ['Control', 'Shift']) {
test(`a link opened with ${modifier} leaves the map keeping its view`, async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 844 });
    await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await page.waitForSelector('.gym-map-sheet[data-at]');
    await forgetFilter(page);
    const button = name => page.getByRole('button', { name, exact: true });
    const title = page.locator('.gym-map-title h2');
    await clickUntil(button('Filter'), () => expect(title).toHaveText('Filter', { timeout: 1000 }));
    await button('Salmon').click();
    await button('Show 1 boulder').click();
    await expect(title).toHaveText('1 boulder here matches');
    const whole = await resting(page);
    await expect.poll(() => salmon(page)).not.toBeNull();
    await page.mouse.click(...await salmon(page));

    const opened = page.context().waitForEvent('page');
    await page.getByRole('link', { name: "Open the boulder's page" }).click({ modifiers: [modifier] });
    await (await opened).close();
    await expect(page).not.toHaveURL(/\/boulders\//);

    // Zoomed afterwards, the view is written again.
    await page.mouse.move(...await salmon(page));
    await page.keyboard.down('Control');
    await expect.poll(async () => {
        await page.mouse.wheel(0, -60);
        return (await scale(page)) >= whole * 1.8;
    }, { intervals: [100] }).toBe(true);
    await page.keyboard.up('Control');
    await expect.poll(() => kept(page)).not.toBeNull();
    await forgetFilter(page);
});
}

// After a turn of the device the buttons that float over the map may stand elsewhere: the floor is fitted beside them again.
test('a turn of the device fits the floor again beside the buttons that moved', async ({ page, world }) => {
    await page.setViewportSize({ width: 1280, height: 844 });
    await signIn(page, world.users.finn, `/gyms/${world.mapGyms.floors.id}`);
    const cookies = page.getByRole('button', { name: 'OK', exact: true });
    await clickUntil(cookies, () => expect(cookies).toHaveCount(0, { timeout: 1000 }));
    await page.waitForSelector('.gym-map-sheet[data-at]');
    await forgetFilter(page);
    await resting(page);
    const free = () => stage(page).getAttribute('data-free').then(v => v.split(' ').map(Number));
    const before = await free();

    // The filter button grows (as it would where the turn gave it room for a longer name): nothing resizes the canvas.
    await page.addStyleTag({ content: '.gym-map-float .gym-map-filter { min-width: 240px; }' });
    await page.evaluate(() => window.dispatchEvent(new Event('orientationchange')));

    await expect.poll(async () => (await free())[1]).toBeGreaterThan(before[1] + 40);
    await forgetFilter(page);
});
