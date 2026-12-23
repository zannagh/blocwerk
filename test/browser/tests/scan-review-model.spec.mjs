// A new wall's 3D model that nobody confirmed, while its update waits in the review: the review says so and leads to the model.
// Pictures at phone, short phone and desktop size, light and dark, in .out/shots.
import { test, expect, signIn } from '../harness/fixtures.mjs';

const facts = [
    /^1 plain area beside the climbing wall was left out \(3\.2\sm²\)\.$/,
    'Surface 2 is a slab, 8° off vertical. Slab angles cannot be set, so it counts as vertical.',
    'Wrong angle? Change it in the settings.',
];

// The circle around the hold is drawn into the middle third of the picture: it must be seen without scrolling the card.
async function expectHoldInSight(page) {
    const card = await page.locator('.deck-body').boundingBox();
    const picture = await page.locator('.deck-pictures img').first().boundingBox();
    expect(picture.y).toBeGreaterThanOrEqual(card.y);
    expect(picture.y + (picture.height * 0.7)).toBeLessThanOrEqual(card.y + card.height);
}

test('the review of a new wall says that nobody has checked its 3D model', async ({ page, world }) => {
    test.setTimeout(180000);
    const wall = `/walls/${world.walls.scanReview.id}`;
    await signIn(page, world.users.sina, `${wall}/update`);
    const note = page.locator('.refresh-unchecked-model');
    await expect(note).toContainText("Nobody has checked this wall's 3D model. Measured angle: 32°.", { timeout: 60000 });
    await expect(page.getByRole('button', { name: /^Apply/ })).toBeVisible();

    await expect(page.locator('.review-card')).toContainText('Found on the photo. Is it a hold?');
    await page.locator('.bw-consent-accept').click();
    // The page gives the banner's room back a moment later.
    await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--bw-banner-h'))).toBe('0px');
    await page.emulateMedia({ reducedMotion: 'reduce' });
    for (const [width, height, line] of [[390, 844, 'More about the model'], [375, 667, '3D model not checked, 32°'], [1280, 800, 'More about the model']]) {
        await page.setViewportSize({ width, height });
        const more = note.locator('details:visible');
        await expect(more.locator('summary')).toHaveText(line);
        await expect(page.locator('.deck-pictures img').first()).toHaveJSProperty('complete', true);
        const steps = page.locator('.update-steps');
        await expect(steps.getByRole('listitem')).toHaveText(['Photos', 'Review', 'Apply', 'Leftovers']);
        const stepsEnd = await steps.locator('li').evaluateAll(all => Math.max(...all.filter(e => e.offsetWidth > 1).map(e => e.getBoundingClientRect().right)));
        expect(stepsEnd).toBeLessThanOrEqual((await page.getByRole('button', { name: 'List', exact: true }).boundingBox()).x);
        const folded = await page.locator('.deck-body').boundingBox();
        for (const open of [false, true]) {
            if (open) {
                await more.locator('summary').click();
                await expect(more.locator('li')).toHaveText(height < 700 ? [/^Nobody has checked this wall's 3D model\..*Look at the 3D model$/, ...facts] : facts);
            }

            expect(await more.evaluate(e => e.open)).toBe(open);
            expect(await page.locator('.deck-body').boundingBox()).toEqual(folded);
            await expectHoldInSight(page);
            expect(await note.evaluate(e => e.scrollWidth <= e.clientWidth)).toBe(true);
            await expect(page.getByRole('button', { name: /^Apply/ })).toBeInViewport({ ratio: 1 });
            await expect(page.locator('.review-answers > button')).toHaveCount(2);
            for (const answer of await page.locator('.review-answers > button').all()) {
                await expect(answer).toBeInViewport({ ratio: 1 });
            }

            for (const colorScheme of ['light', 'dark']) {
                await page.emulateMedia({ colorScheme });
                await page.evaluate(() => Promise.all(document.getAnimations().filter(a => a instanceof CSSTransition).map(a => a.finished.catch(() => {}))));
                await page.screenshot({ path: `.out/shots/review-model-${open ? 'unfolded' : 'folded'}-${width}-${colorScheme}.png` });
            }
        }

        await more.locator('summary').click();
    }

    // A phone held sideways: the picture with the whole circle, both answers and Apply lie above the tab bar, without scrolling.
    for (const [width, height] of [[667, 375], [844, 390], [932, 430]]) {
        await page.setViewportSize({ width, height });
        const more = note.locator('details:visible');
        await expect(more.locator('summary')).toHaveText('3D model not checked, 32°');
        const bar = (await page.locator('.bw-tabbar').boundingBox()).y;
        for (const open of [false, true]) {
            if (open) {
                await more.locator('summary').click();
            }

            expect(await more.evaluate(e => e.open)).toBe(open);
            for (const [part, least, count] of [['.deck-pictures img', 120, 1], ['.review-answers > button', 40, 2], ['.review-apply > button', 40, 1], ['.deck-skip', 30, 1]]) {
                await expect(page.locator(part)).toHaveCount(count);
                for (const each of await page.locator(part).all()) {
                    const box = await each.boundingBox();
                    expect(box.height, part).toBeGreaterThan(least);
                    expect(box.y + box.height, part).toBeLessThanOrEqual(bar);
                }
            }

            // The card must not cut the picture off.
            const card = await page.locator('.card-deck').boundingBox();
            const picture = await page.locator('.deck-pictures img').boundingBox();
            expect(picture.y).toBeGreaterThanOrEqual(card.y);
            expect(picture.y + picture.height).toBeLessThanOrEqual(card.y + card.height);
            expect(await page.evaluate(() => document.documentElement.scrollHeight <= innerHeight)).toBe(true);
            await page.screenshot({ path: `.out/shots/review-model-sideways-${open ? 'unfolded' : 'folded'}-${width}-${test.info().project.name}.png` });
        }

        await more.locator('summary').click();
        for (const [name, opener] of [['apply', page.locator('.review-apply > button')], ['all', page.locator('.review-bulk button')]]) {
            await opener.click();
            const question = page.locator('.confirm-action');
            await expect(question).toHaveCount(1);
            await expect(question.locator('button')).toHaveCount(2);
            const box = await question.boundingBox();
            expect(box.y).toBeGreaterThanOrEqual((await page.locator('.review-main').boundingBox()).y);
            expect(box.y + box.height).toBeLessThanOrEqual(bar);
            expect(await question.locator('button').evaluateAll(all => all.every(b => b.scrollWidth <= b.clientWidth))).toBe(true);
            await page.screenshot({ path: `.out/shots/review-model-sideways-ask-${name}-${width}-${test.info().project.name}.png` });
            await question.getByRole('button', { name: 'Cancel' }).click();
            await expect(question).toHaveCount(0);
        }
    }

    // Safari's bars leave a small iPhone less than the whole screen: only a picture, to look at.
    await page.setViewportSize({ width: 375, height: 553 });
    await page.screenshot({ path: '.out/shots/review-model-folded-375-in-safari-dark.png' });

    await page.setViewportSize({ width: 390, height: 844 });
    await note.locator('a:visible').first().click();
    await expect(page).toHaveURL(new RegExp(`${wall}/3d$`));
});
