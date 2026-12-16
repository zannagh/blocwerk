// The look-over deck on a phone (Lou's wall, SeedLookOver): a tap on bare wall asks "It is here?" without moving the
// zoomed photo (the question makes the photo's box smaller), and a card about a hold the scan did not link says which
// scan rule asked.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';

const SHOTS = process.env.BW_SHOTS_DIR;

/**
 * Waits until the deck is interactive. The page is prerendered, so a card can match before the first interactive render
 * replaces the DOM; turning the deck is the one effect that only an interactive page has, and the click is repeated until
 * it shows.
 */
async function deckIsInteractive(page) {
    const detail = page.locator('.card-deck .deck-about .deck-detail').first();
    const first = await detail.textContent();
    await clickUntil(
        page.getByRole('button', { name: 'Next card' }),
        () => expect(detail).not.toHaveText(first ?? '', { timeout: 500 }));
}

/** Turns the deck to the card whose question contains `text`. */
async function turnTo(page, text) {
    const detail = page.locator('.card-deck .deck-about .deck-detail').first();
    for (let i = 0; i < 8; i++) {
        if ((await detail.textContent())?.includes(text)) {
            return;
        }

        await page.getByRole('button', { name: 'Next card' }).click();
    }

    await expect(detail).toContainText(text);
}

/** The photo point at the middle of the viewport, as fractions of the (zoomed) photo. */
const middle = viewport => viewport.evaluate(v => ({
    x: (v.scrollLeft + v.clientWidth / 2) / v.scrollWidth,
    y: (v.scrollTop + v.clientHeight / 2) / v.scrollHeight
}));

test.beforeEach(async ({ page, world }) => {
    await page.setViewportSize({ width: 375, height: 812 });
    await signIn(page, world.users.lou, `/walls/${world.walls.look.id}/look-over`);
    await expect(page.locator('.card-deck .deck-head')).toBeVisible();
    await deckIsInteractive(page);
});

test('a tap on bare wall asks "It is here?" and the photo stays where it was', async ({ page }) => {
    await turnTo(page, 'could not find this hold');
    const viewport = page.locator('.deck-wall .panel-step-viewport');
    await expect(viewport.locator('img')).toHaveJSProperty('complete', true);

    // The card opens zoomed in on the hold's old spot.
    await expect.poll(() => viewport.evaluate(v => v.scrollWidth > v.clientWidth * 2)).toBe(true);
    const before = await middle(viewport);
    if (SHOTS) {
        await page.screenshot({ path: `${SHOTS}/look-over-before-tap-375.png` });
    }

    // A tap on bare wall below the hold's old spot, inside the photo as it is shown (the seed's holds are all higher up).
    const box = await viewport.evaluate(v => ({ w: v.clientWidth, h: v.clientHeight }));
    await viewport.click({ position: { x: box.w / 2, y: box.h * 0.85 } });
    await expect(page.getByRole('button', { name: 'It is here' })).toBeVisible();

    // Give the layout a few frames to settle, then the same point is still in the middle.
    await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(done, 300)))));
    const after = await middle(viewport);
    expect(Math.abs(after.x - before.x)).toBeLessThan(0.01);
    expect(Math.abs(after.y - before.y)).toBeLessThan(0.01);
    if (SHOTS) {
        await page.screenshot({ path: `${SHOTS}/look-over-it-is-here-375.png` });
    }
});

test('a scan card says which rule asked', async ({ page }) => {
    await turnTo(page, 'guess');
    await expect(page.locator('.card-deck .deck-why')).toHaveText('Why the scan asked: the colour of the hold it picked does not fit.');
    await page.locator('.card-deck .deck-why').scrollIntoViewIfNeeded();
    if (SHOTS) {
        await page.screenshot({ path: `${SHOTS}/look-over-scan-rule-375.png` });
    }
});
