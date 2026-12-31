// "Only my own runners": the update page refuses at the door, and the fold on the switch's card holds every fact.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const facts = [
    'No photo is searched, outlined, measured or turned into 3D',
    'finding holds (a new photo, re-detect, the search from all photos)',
    'reading markers',
    'outlining the holds of a new photo',
    'matching photos to put holds on the 3D model',
    'updating a wall that has holds, from new photos or a phone scan',
    'starting the wall over still works',
    'building or re-rendering a 3D view from photos or a video',
    'a phone scan still sets up a wall that has no holds yet',
    'the close-up zoom',
    'colour and pull-direction suggestions',
    'rating how sharp a photo is',
    'improving the outlines and 3D shapes of holds you already have',
    'sorting the photos of a wall refresh to their panels',
    'the 3D help and the look comparison when a new wall is set up',
    'making training photos of the wall',
    'A re-detect is dropped if you close the page',
    'A restart of the server drops what waits',
    'within 24 hours is dropped too, a phone scan after 14 days',
    'smaller sizes',
    'is taken back; one it is working on that moment may finish',
    'sends what is waiting to the server',
    'stay in Wall Training',
];

async function card(page, wall) {
    await page.goto(`/walls/${wall}?view=settings&show=own-runners`);
    const box = page.locator('#wall-3d-runners .own-only');
    await expect(box).toBeVisible();
    return box;
}

async function set(page, box, on) {
    const toggle = box.getByRole('switch', { name: 'Only my own runners' });
    if ((await toggle.getAttribute('aria-checked')) === String(on)) {
        return;
    }
    const confirm = page.getByRole('dialog').getByRole('button', { name: on ? 'Switch on' : 'Switch off' });
    if (on) {
        await clickUntil(toggle, () => expect(confirm).toBeVisible({ timeout: 1000 }));
        await confirm.click();
    } else {
        await toggle.click();
    }
    await expect(toggle).toHaveAttribute('aria-checked', String(on));
}

test('the fold on the switch holds every fact, closed until asked', async ({ page, world }) => {
    await signIn(page, world.users.alice, '/walls');
    const box = await card(page, world.walls.alpha.id);
    const fold = box.locator('details.own-only-facts');
    await expect(fold).not.toHaveAttribute('open', '');
    await fold.locator('summary').click();
    for (const fact of facts) {
        await expect(fold).toContainText(fact);
    }
    await expect(box).toContainText('The photos stay stored on this server.');
});

test('a wall with holds is refused at the door of the update page', async ({ page, world }) => {
    test.setTimeout(120000);
    const wall = world.walls.moved.id;
    await signIn(page, world.users.mona, '/walls');
    await set(page, await card(page, wall), true);
    try {
        await page.goto(`/walls/${wall}/update`);
        const door = page.locator('.own-only-door');
        await expect(door).toContainText('cannot be updated from new photos');
        await expect(page.locator('input[type="file"]')).toHaveCount(0);
        await expect(door.getByRole('link', { name: 'Go to the switch' })).toBeVisible();
        const startOver = door.getByRole('button', { name: 'Start the wall over' });
        await clickUntil(startOver, () => expect(page.locator('#refresh-files')).toBeAttached({ timeout: 1000 }));
    } finally {
        await set(page, await card(page, wall), false);
    }
});
