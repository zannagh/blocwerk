// The hangboard page's steps that its specs share.
import { expect } from './fixtures.mjs';

export const gate = async page => (await (await page.request.get('/health/ready-to-deploy')).text()).trim();
export const held = page => page.evaluate(() => window.bwEditGuard.isEditing());
export const chips = page => page.locator('.set-chip');
export const button = (page, name) => page.getByRole('button', { name });
export const sessionKey = page => new URL(page.url()).searchParams.get('session');

export async function start(page) {
    await expect(button(page, 'Start')).toBeEnabled();
    await button(page, 'Start').click();
    await expect(button(page, 'Stop')).toBeVisible();
}

/** One hang, long enough to count (under a second does not). */
export async function hang(page) {
    await start(page);
    await page.waitForTimeout(1200);
    await button(page, 'Stop').click();
}
