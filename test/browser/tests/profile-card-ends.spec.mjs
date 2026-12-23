// The cards of the own profile end alike: below the last thing in a card there is the card's padding and nothing more, whether
// that is a button, a line of text or a field, and the folding cards too when they are open.
import { test, expect, signIn } from '../harness/fixtures.mjs';

/** Per card: its name and the space between its last visible content and its inner edge, with the folding cards opened. */
const ends = page => page.evaluate(() => {
    document.querySelectorAll('.profile-collapsible').forEach(d => { d.open = true; });
    return [...document.querySelectorAll('.profile-section-card, .profile-collapsible')].map(card => {
        const inside = [...card.querySelectorAll('p, a, button, label, input, select, summary')].map(e => e.getBoundingClientRect()).filter(r => r.height > 0 && r.width > 0);
        const bottom = Math.max(...inside.map(r => r.bottom));
        return { card: card.querySelector('h2, summary')?.textContent.trim(), space: Math.round(card.getBoundingClientRect().bottom - 1 - bottom) };
    });
});

test('every card of the profile ends with the same space', async ({ page, world }) => {
    await signIn(page, world.users.alice);
    for (const width of [320, 1280]) {
        await page.setViewportSize({ width, height: 640 });
        for (const tab of ['app', 'account']) {
            await page.goto(`/profile?tab=${tab}`);
            await expect(page.locator('.profile-tab').first()).toBeEnabled();
            const found = await ends(page);
            expect(found.length).toBeGreaterThan(5);
            expect(found.filter(c => c.space !== 16), `${tab} at ${width}`).toEqual([]);
        }

        // The question in a card, with its two buttons.
        await page.getByRole('button', { name: 'Sign out everywhere' }).click();
        await expect(page.getByRole('button', { name: 'Yes, sign out everywhere' })).toBeVisible();
        expect((await ends(page)).filter(c => c.space !== 16), `the question at ${width}`).toEqual([]);
    }
});
