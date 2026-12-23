// A running session that an earlier spec left to a seeded person: ended, so a spec starts without one.
import { expect } from '@playwright/test';

/**
 * In the page: 'running' once the live page hears a tap on End session, 'none' when it says that no session is running, else
 * null. Asked in one step, because the page shows its finished HTML, then "Loading…" while it goes live, then the
 * session again. Blazor keeps an element's listeners on the element, under a key of its own; the finished HTML has none.
 */
function sessionState() {
    const end = document.querySelector('.session-end');
    if (end) {
        return Object.keys(end).some(key => key.startsWith('_blazorEvents_')) ? 'running' : null;
    }
    return document.querySelector('.session-page')?.textContent.includes('No session is running.') ? 'none' : null;
}

/** Leaves the signed-in person, who is on /session, without a running session. One tap: a tap that is lost fails the test. */
export async function withoutSession(page) {
    let state = null;
    await expect.poll(async () => {
        state = await page.evaluate(sessionState);
        return state;
    }, { message: 'the page is live and says whether a session runs', timeout: 15000 }).not.toBeNull();
    if (state === 'none') {
        return;
    }
    await page.locator('.session-end').click();

    // From ten minutes on a session goes into the history, and the page asks how it was before it leaves.
    const skip = page.getByRole('dialog', { name: 'How was it?' }).getByRole('button', { name: 'Skip' });
    const left = () => new URL(page.url()).pathname === '/activity';
    await expect.poll(async () => left() || await skip.isVisible(), { message: 'the session has ended', timeout: 15000 }).toBe(true);
    if (!left()) {
        await skip.click();
    }
    await expect(page).toHaveURL(/\/activity$/);
}
