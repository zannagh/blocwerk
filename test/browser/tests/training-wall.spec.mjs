// A wall's switch for hold detection training: only its owner sees it, it is off, and the offer makes the training
// photos with one tap. It is switched off again at the end: the seeded wall is shared by the browsers of one run.
import { test, expect, signIn, clickUntil } from '../harness/fixtures.mjs';
import { checkLayout } from '../harness/wall-training.mjs';

const openSwitch = async (page, world) => {
    await signIn(page, world.users.wren, `/walls/${world.walls.spray.id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    const card = page.locator('details.training-consent');
    await clickUntil(card.locator('summary'), () => expect(card.getByRole('switch')).toBeVisible({ timeout: 1000 }));
    return card;
};

for (const [size, options] of [['phone', { viewport: { width: 390, height: 844 }, hasTouch: true }], ['desktop', { viewport: { width: 1440, height: 900 } }],
    ['narrow', { viewport: { width: 320, height: 640 }, hasTouch: true }]]) {
    test.describe(size, () => {
        test.use(options);

        test(`${size}: the owner switches it on, makes the photos and takes them back`, async ({ page, world }, testInfo) => {
            const card = await openSwitch(page, world);
            const toggle = card.getByRole('switch', { name: "Offer this wall's photos for training" });
            await expect(toggle).toHaveAttribute('aria-checked', 'false');
            await checkLayout(page, testInfo, `${size}-switch-off`);

            const agree = page.getByRole('button', { name: 'I agree, switch on' });
            await clickUntil(toggle, () => expect(agree).toBeVisible({ timeout: 1000 }));
            await checkLayout(page, testInfo, `${size}-agree`);
            await agree.click();
            await expect(toggle).toHaveAttribute('aria-checked', 'true');

            await card.getByRole('button', { name: 'Make training photos now' }).click();
            await expect(card.getByRole('button', { name: 'Make training photos', exact: true })).toBeVisible();
            const picture = card.locator('figure img').first();
            await picture.scrollIntoViewIfNeeded();
            await expect.poll(() => picture.evaluate(img => img.naturalWidth)).toBeGreaterThan(0);
            await card.getByRole('button', { name: 'Make training photos', exact: true }).scrollIntoViewIfNeeded();
            await checkLayout(page, testInfo, `${size}-offer`);
            await card.getByRole('button', { name: 'Make training photos', exact: true }).click();
            await expect(card.getByRole('link', { name: 'Training photo 2' })).toBeVisible();
            await card.getByRole('link', { name: 'Training photo 2' }).scrollIntoViewIfNeeded();
            await checkLayout(page, testInfo, `${size}-made`);
            for (const target of await card.locator('button:visible, .made a').all()) {
                expect((await target.boundingBox()).height).toBeGreaterThanOrEqual(44);
            }

            await toggle.click();
            await expect(page.getByRole('dialog', { name: 'Switch it off?' })).toContainText('2 training photos');
            await checkLayout(page, testInfo, `${size}-switch-back`);
            await page.getByRole('button', { name: 'Switch off', exact: true }).click();
            await expect(toggle).toHaveAttribute('aria-checked', 'false');
        });
    });
}

test.describe('after a look-over', () => {
    test.use({ viewport: { width: 390, height: 844 }, hasTouch: true });

    test('the finished look-over offers the training photos', async ({ page, world }, testInfo) => {
        await signIn(page, world.users.wren, `/walls/${world.walls[`spray-${testInfo.project.name}`].id}/look-over`);
        await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
        const offer = page.getByRole('heading', { name: 'Make training photos of this update?' });
        await clickUntil(page.getByRole('button', { name: 'Finish', exact: true }), () => expect(offer).toBeVisible({ timeout: 2000 }));
        const make = page.getByRole('button', { name: 'Make training photos', exact: true });
        await make.scrollIntoViewIfNeeded();
        await checkLayout(page, testInfo, 'phone-look-over');
        await expect(make).toBeInViewport();
        await page.getByRole('button', { name: 'Not this time' }).click();
        await expect(offer).toHaveCount(0);
    });
});

test("an owner who has not read what the photos are used for reads it on the way to switching on", async ({ page, world }) => {
    const browser = test.info().project.name;
    await signIn(page, world.users[`vale-${browser}`], `/walls/${world.walls[`unread-${browser}`].id}`);
    await page.getByRole('button', { name: 'OK', exact: true }).click({ timeout: 2000 }).catch(() => {});
    const card = page.locator('details.training-consent');
    await clickUntil(card.locator('summary'), () => expect(card.getByRole('switch')).toBeVisible({ timeout: 1000 }));
    const read = page.getByRole('button', { name: 'I have read this' });
    await clickUntil(card.getByRole('switch'), () => expect(read).toBeVisible({ timeout: 1000 }));
    await read.click();
    await expect(page.getByRole('button', { name: 'I agree, switch on' })).toBeVisible();
    await page.getByRole('button', { name: 'Cancel', exact: true }).click();
    await expect(card.getByRole('switch')).toHaveAttribute('aria-checked', 'false');
});

test("nobody but the wall's owner sees the switch", async ({ page, world }) => {
    await signIn(page, world.users.alice, `/walls/${world.walls.alpha.id}`);
    await expect(page.getByRole('heading', { name: 'Wall Settings' })).toBeVisible();
    await expect(page.locator('details.training-consent')).toHaveCount(0);
});
