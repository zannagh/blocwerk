// The harness itself: what a spec asks for with test.use is what its window has, also where the device's entry says otherwise.
import { test, expect } from '../harness/fixtures.mjs';

/** The window's size, and whether Playwright can tap in it. */
const seen = async page => ({
    ...await page.evaluate(() => ({ width: innerWidth, height: innerHeight })),
    touch: await page.touchscreen.tap(5, 5).then(() => true, () => false)
});

test.describe('nothing asked for', () => {
    test('the window is the desktop browser\'s, without touch', async ({ page }) => {
        expect(page.viewportSize()).toEqual({ width: 1280, height: 720 });
        expect((await seen(page)).touch).toBe(false);
    });
});

test.describe('a size', () => {
    test.use({ viewport: { width: 390, height: 844 } });
    test('the window has it', async ({ page }) => {
        expect(await seen(page)).toEqual({ width: 390, height: 844, touch: false });
    });
});

test.describe('a phone and a size', () => {
    test.use({ phone: 'Pixel 7', viewport: { width: 375, height: 812 } });
    test('the size wins, the rest is the phone\'s', async ({ page }) => {
        expect(page.viewportSize()).toEqual({ width: 375, height: 812 });
        expect((await seen(page)).touch).toBe(true);
    });
});

test.describe('a phone', () => {
    test.use({ phone: 'Pixel 7' });
    test('the window is the phone\'s', async ({ page }) => {
        expect(page.viewportSize()).toEqual({ width: 412, height: 839 });
        expect((await seen(page)).touch).toBe(true);
    });
});

test.describe('touch', () => {
    test.use({ hasTouch: true });
    test('the desktop browser has it', async ({ page }) => {
        expect(page.viewportSize()).toEqual({ width: 1280, height: 720 });
        expect((await seen(page)).touch).toBe(true);
    });
});
