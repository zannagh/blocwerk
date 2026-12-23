// Profile → Account → "Public walls" and "Gyms": what others see of the person, one question with three answers. An answer
// counts when it is saved and not when it is picked, since the own name cannot be taken back.
import { test, expect, signIn } from '../harness/fixtures.mjs';
import { pictures } from '../harness/pictures.mjs';

const LABELS = { nothing: /^Nothing/, madeUp: /^My activity under a made-up name/, name: /^My name/ };
const answer = (card, which) => card.getByRole('radio', { name: LABELS[which] });

async function open(page, user, id) {
    await signIn(page, user, '/profile?tab=account');
    const card = page.locator(id);
    await expect(answer(card, 'nothing')).toBeEnabled();
    return card;
}

async function save(card, which) {
    await answer(card, which).check();
    await card.getByRole('button', { name: 'Save' }).click();
    await expect(card.getByRole('status')).toHaveText('Saved.');
}

for (const width of [390, 1280]) {
    test(`"Nothing" counts only when it is saved, and leads back to a made-up name, at ${width}`, async ({ page, world }) => {
        await page.setViewportSize({ width, height: 844 });
        const card = await open(page, world.users.nils, '#public-sharing-section');
        const picture = pictures(page, width);

        const stays = card.locator('summary', { hasText: 'What stays the same' });
        await stays.click();
        await expect(card).toContainText('Unless your answer is “My name”, we take your name out');
        await picture('shown-as-stays-the-same');
        await stays.click();

        // A run before this one may have stopped halfway.
        if (await answer(card, 'nothing').isChecked()) {
            await save(card, 'madeUp');
        }

        await answer(card, 'nothing').check();
        await expect(card.getByRole('status')).toContainText('Visitors stop seeing you');
        const [first, second] = await Promise.all(['Save', 'Cancel'].map(name => card.getByRole('button', { name }).boundingBox()));
        expect(second.y, 'Cancel stands beside Save').toBe(first.y);
        await picture('shown-as-nothing-picked');
        await card.getByRole('button', { name: 'Cancel' }).click();
        await expect(answer(card, 'madeUp')).toBeChecked();
        await expect(answer(card, 'madeUp')).toBeFocused();
        await expect(card.getByRole('button', { name: 'Save' })).toHaveCount(0);

        await save(card, 'nothing');
        await expect(answer(card, 'nothing')).toBeFocused();
        await picture('shown-as-nothing-saved');
        await page.reload();
        await expect(answer(card, 'nothing')).toBeEnabled();
        await expect(answer(card, 'nothing')).toBeChecked();
        await expect(answer(page.locator('#gym-sharing-section'), 'madeUp')).toBeChecked();

        await answer(card, 'madeUp').check();
        await expect(card.getByRole('status')).toContainText('only those you write from now on');
        await card.getByRole('button', { name: 'Save' }).click();
        await expect(card.getByRole('status')).toHaveText('Saved.');
        await expect(answer(card, 'madeUp')).toBeChecked();
    });
}

test('after the own name there is no made-up one, by keyboard', async ({ page, world }, info) => {
    // Nobody goes back from the name: each engine and each try has somebody of its own.
    const [first, second] = info.project.name === 'webkit' ? [world.users.nuno, world.users.nick] : [world.users.nora, world.users.neva];
    const card = await open(page, info.retry ? second : first, '#gym-sharing-section');
    await answer(card, 'madeUp').focus();
    await page.keyboard.press('ArrowDown');
    await expect(answer(card, 'name')).toBeChecked();
    await expect(card.getByRole('status')).toContainText('You can’t go back to a made-up name after that');
    // Safari on a Mac goes to buttons with Option only.
    await page.keyboard.press(info.project.name === 'webkit' && process.platform === 'darwin' ? 'Alt+Tab' : 'Tab');
    await expect(card.getByRole('button', { name: 'Save' })).toBeFocused();
    await pictures(page, page.viewportSize().width)('shown-as-name-picked');
    await page.keyboard.press('Enter');
    await expect(card.getByRole('status')).toHaveText('Saved.');

    await expect(answer(card, 'madeUp')).toBeDisabled();
    await expect(card).toContainText('Not possible any more: others have seen your name with your comments.');
    await page.setViewportSize({ width: 390, height: 844 });
    await pictures(page, 390)('shown-as-made-up-refused');
    await page.reload();
    await expect(answer(card, 'nothing')).toBeEnabled();
    await expect(answer(card, 'name')).toBeChecked();
    await expect(answer(card, 'madeUp')).toBeDisabled();
});
