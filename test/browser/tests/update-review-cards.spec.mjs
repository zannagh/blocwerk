// The review of an ordinary update on a small phone, upright and sideways: a card shows its photos with the circle, the whole
// question and every answer above the tab bar. Pictures in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const box = async locator => {
    const { x, y, width, height } = await locator.boundingBox();
    return { x, y, width, height, right: x + width, bottom: y + height };
};

const cards = [
    { group: /^Another hold/, words: 'Another hold sits where the Big red sloper hold was. Is the old hold still on the wall?', answers: 3, photos: 2 },
    { group: /^Possibly removed/, words: 'The new photo shows bare wall where the Yellow crimp hold was. Is it still there?', answers: 2, photos: 2 },
    { group: /^New holds/, words: 'Found on the new photo, not on the old one. Is it a hold?', answers: 2, photos: 1 }
];

test('a card with its photos fits a small phone', async ({ page, world }) => {
    test.setTimeout(120000);
    await signIn(page, world.users.sina, `/walls/${world.walls.updateReview.id}/update`);
    const question = page.locator('.deck-about strong');
    await expect(question).toBeVisible({ timeout: 60000 });
    await page.locator('.bw-consent-accept').click();
    // The page gives the banner's room back a moment later.
    await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--bw-banner-h'))).toBe('0px');
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const tabbar = page.locator('.bw-tabbar');
    for (const [width, height] of [[375, 553], [375, 667], [320, 568], [667, 375], [844, 390]]) {
        await page.setViewportSize({ width, height });
        for (const { group, words, answers, photos } of cards) {
            await page.locator('.review-chip', { hasText: group }).click();
            await expect(question).toHaveText(words);
            const pictures = page.locator('.deck-pictures img:visible');
            await expect(pictures).toHaveCount(photos);
            await expect(page.locator('.review-answers > button')).toHaveCount(answers);
            const bar = (await box(tabbar)).y;
            const card = await box(page.locator(width < 600 ? '.deck-body' : '.card-deck'));
            const asked = await box(question);
            expect(asked.y).toBeGreaterThanOrEqual(card.y);
            expect(asked.bottom).toBeLessThanOrEqual(card.bottom);

            // The circle spans the middle third of the photo's width: neither the photo nor the card's end may cut it.
            for (const picture of await pictures.all()) {
                await expect(picture).toHaveJSProperty('complete', true);
                const at = await box(picture);
                expect(at.height).toBeGreaterThan(at.width * 0.4);
                expect(at.y).toBeGreaterThanOrEqual(card.y);
                expect(at.y + at.height / 2 + at.width / 6).toBeLessThanOrEqual(card.bottom);
            }

            for (const button of await page.locator('.review-answers > button, .review-apply > button, .review-bulk button, .deck-skip').all()) {
                expect((await box(button)).bottom).toBeLessThanOrEqual(bar);
                expect(await button.evaluate(b => b.scrollWidth <= b.clientWidth)).toBe(true);
            }

            expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
            await page.screenshot({ path: `.out/shots/update-review-${width}x${height}-${answers}-${photos}-${test.info().project.name}.png` });
        }
    }

    // The questions of Apply and of the whole group have the room they need.
    await page.setViewportSize({ width: 375, height: 553 });
    for (const place of ['.review-bulk', '.review-apply']) {
        await page.locator(`${place} button`).click();
        const ask = page.locator(`${place} .confirm-action`);
        await expect(ask).toBeVisible();
        for (const button of await ask.locator('button').all()) {
            expect((await box(button)).bottom).toBeLessThanOrEqual((await box(tabbar)).y);
        }

        await page.screenshot({ path: `.out/shots/update-review-ask${place}-${test.info().project.name}.png` });
        await ask.getByRole('button', { name: 'Cancel' }).click();
        await expect(ask).toBeHidden();
    }

    // After an answer: Undo stands beside the progress, both whole.
    await page.locator('.review-answers > button').first().click();
    const undo = page.locator('.deck-undo button');
    for (const [width, height] of [[375, 553], [320, 568]]) {
        await page.setViewportSize({ width, height });
        await expect(undo).toBeVisible();
        const progress = page.locator('.deck-head > span');
        await expect(progress).toContainText(/\d of \d/);
        for (const part of [undo, progress]) {
            expect(await part.evaluate(e => e.scrollWidth <= e.clientWidth)).toBe(true);
        }

        expect((await box(undo)).right).toBeLessThanOrEqual(width);
        expect((await box(undo)).x).toBeGreaterThanOrEqual((await box(page.locator('.deck-head'))).right);
        await page.screenshot({ path: `.out/shots/update-review-undo-${width}-${test.info().project.name}.png` });
    }

    await undo.click();
    await expect(undo).toBeHidden();
});
