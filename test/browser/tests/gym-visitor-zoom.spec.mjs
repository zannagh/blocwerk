// A visitor who is not signed in zooms and pans the server's drawing of a gym's map, and taps still follow its links.
import { test, expect } from '../harness/fixtures.mjs';

// The drawing listens once the page has mounted it (gym-map-plan.js says so); a wheel or a drag before that goes to the page.
const listening = page => expect(page.locator('.gym-plan-stage > svg')).toHaveAttribute('data-live', 'true');

// The drawing glides to a new zoom: what a drag then starts from is where it has come to rest.
// Still for three reads 60 ms apart: two equal reads can fall in the same frame, in the middle of a glide.
async function settled(page) {
    let last = '';
    let still = 0;
    await expect.poll(async () => {
        const now = (await box(page)).join(' ');
        still = now === last ? still + 1 : 0;
        last = now;
        await page.waitForTimeout(60);
        return still >= 3;
    }).toBe(true);
}

const box = page => page.locator('.gym-plan-stage > svg').evaluate(svg => svg.getAttribute('viewBox').split(' ').map(Number));

for (const width of [390, 1280]) {
    test(`a visitor zooms, pans and goes back to the whole floor at ${width}`, async ({ page, world }) => {
        const gym = world.mapGyms.floors;
        await page.setViewportSize({ width, height: 800 });
        await page.goto(`/public/gyms/${gym.id}`);
        const svg = page.locator('.gym-plan-stage > svg');
        await expect(svg).toBeVisible();
        await listening(page);
        // The drawing is sized in the frame after the observer sees the stage: home is read once it has come to rest.
        await settled(page);
        const home = await box(page);
        await expect(page.locator('.gym-plan-whole')).toBeHidden();

        // A pinch on a touchpad is ctrl and the wheel.
        const at = await svg.boundingBox();
        await page.mouse.move(at.x + at.width / 2, at.y + at.height / 2);
        await page.keyboard.down('Control');
        await page.mouse.wheel(0, -300);
        await page.keyboard.up('Control');
        await expect.poll(async () => (await box(page))[2]).toBeLessThan(home[2] * 0.8);
        await expect(page.locator('.gym-plan-whole')).toBeVisible();

        await settled(page);
        const zoomed = await box(page);
        await page.mouse.down();
        await page.mouse.move(at.x + at.width / 2 + 60, at.y + at.height / 2 + 30, { steps: 5 });
        await page.mouse.up();
        // The drag is painted on the next animation frame: the box is read until it has come.
        await expect.poll(async () => (await box(page))[0]).toBeLessThan(zoomed[0]);
        await settled(page);
        const moved = await box(page);
        expect(moved[2]).toBeCloseTo(zoomed[2], 3);
        // The drag was no tap: nothing opened.
        await expect(page).toHaveURL(new RegExp(`/public/gyms/${gym.id}$`));

        await page.locator('.gym-plan-whole').click();
        await expect.poll(async () => (await box(page))[2]).toBeCloseTo(home[2], 1);
        await expect(page.locator('.gym-plan-whole')).toBeHidden();
    });
}

test('a tap on a section of the zoomed drawing still opens it', async ({ page, world }) => {
    const gym = world.mapGyms.floors;
    await page.setViewportSize({ width: 390, height: 800 });
    await page.goto(`/public/gyms/${gym.id}`);
    const svg = page.locator('.gym-plan-stage > svg');
    await listening(page);
    const at = await svg.boundingBox();
    const link = page.locator('.gym-plan a[aria-label="Mushroom"]');
    const spot = await link.boundingBox();
    await page.mouse.move(spot.x + spot.width / 2, spot.y + spot.height / 2);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, -50);
    await page.keyboard.up('Control');
    await expect(page.locator('.gym-plan-whole')).toBeVisible();
    expect(at).toBeTruthy();
    // Not on a dot: this floor is small, so the dots are large here already and a tap on one opens its boulder.
    const now = await link.boundingBox();
    await page.mouse.click(now.x + 6, now.y + now.height / 2);
    await expect(page).toHaveURL(new RegExp(`/sections/${gym.sections.Mushroom}$`));
});

// The drawing of the page just left must not carry its state to the page entered, in either direction.
test('going between gym, section and another gym starts the map afresh, with no console error', async ({ page, world }) => {
    const [gym, barn] = [world.mapGyms.floors, world.mapGyms.one];
    const errors = [];
    page.on('console', m => m.type() === 'error' && errors.push(m.text()));
    page.on('pageerror', e => errors.push(String(e)));
    await page.setViewportSize({ width: 1280, height: 800 });

    // Where the drawing looks, against where its page says it should: the same middle, and it shows at least all of it.
    const atHome = async () => {
        await expect.poll(() => page.locator('.gym-plan-stage > svg').evaluate(svg => {
            const [x, y, w, h] = svg.getAttribute('viewBox').split(' ').map(Number);
            const [a, b, c, d] = svg.dataset.view.split(' ').map(Number);
            const off = Math.hypot(x + w / 2 - (a + c / 2), y + h / 2 - (b + d / 2));
            return off < Math.max(c, d) * 0.01 && w >= c * 0.99 && h >= d * 0.99 && !svg.outerHTML.includes('NaN');
        })).toBe(true);
    };
    const zoom = async () => {
        await listening(page);
        const at = await page.locator('.gym-plan-stage > svg').boundingBox();
        await page.mouse.move(at.x + at.width / 2, at.y + at.height / 2);
        await page.keyboard.down('Control');
        await page.mouse.wheel(0, -200);
        await page.keyboard.up('Control');
        await expect(page.locator('.gym-plan-whole')).toBeVisible();
    };

    await page.goto(`/public/gyms/${gym.id}`);
    await atHome();
    await zoom();
    // The section's link in the list below: the one on the drawing may lie under a large dot now.
    await page.locator(`a[href="/public/gyms/${gym.id}/sections/${gym.sections.Mushroom}"]`).last().click();
    await expect(page.locator('h1')).toHaveText('Mushroom');
    await atHome();
    await zoom();
    await page.goBack();
    await expect(page.locator('h1')).toHaveText('Old Sawmill');
    await atHome();
    await page.locator('a', { hasText: 'Browse' }).first().click();
    await page.locator('.gym-card', { hasText: 'Barn' }).click();
    await expect(page).toHaveURL(new RegExp(`/public/gyms/${barn.id}$`));
    await atHome();
    expect(errors).toEqual([]);
});
