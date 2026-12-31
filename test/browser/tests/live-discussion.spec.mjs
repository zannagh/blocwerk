// Two people on one boulder of a gym's section: what one writes shows on the other's open page without a reload, what the
// other has typed stays, and a deleted comment leaves both.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

test('a comment shows on another person\'s open page', async ({ page, world, browser, baseURL }) => {
    const { gym } = world;
    const address = `/gyms/${gym.id}/boulders/${gym.boulders.climbed}`;
    const other = await browser.newContext({ baseURL });
    try {
        const reader = await other.newPage();
        await signIn(reader, world.users.hugo, address);
        await signIn(page, world.users.finn, address);
        const readerTalk = reader.locator('.comments-section');
        const talk = page.locator('.comments-section');
        const half = readerTalk.getByPlaceholder('Write a comment...');
        await expect(readerTalk.locator('.comment-row').first()).toBeVisible();

        // Typed once the reader's page is live, so nothing but the arriving comment could take it away.
        await expect(reader.locator('.comment-row .delete-btn, .comment-row summary').first()).toBeVisible();
        await half.fill('half typed');

        // Letters only: a section's comments take long numbers out of the text.
        const text = `Seen live ${Math.random().toString(36).replace(/[^a-z]/g, '')}`;
        await talk.getByPlaceholder('Write a comment...').fill(text);
        await talk.getByRole('button', { name: 'Post' }).click();

        await expect(readerTalk.getByText(text)).toBeVisible();
        await expect(half).toHaveValue('half typed');

        const mine = talk.locator('.comment-row', { hasText: text });
        await clickUntil(mine.getByRole('button', { name: 'Delete comment' }), () => expect(mine).toHaveCount(0, { timeout: 1000 }));
        await expect(readerTalk.getByText(text)).toHaveCount(0);
    } finally {
        await other.close();
    }
});
