// An action that waits on a device goes after 7 days, a comment's text with it, whoever opens Blocwerk there: its own
// person, somebody else or nobody. Before that it stays for its person, and it is never sent as somebody else.
import { test, expect, signIn, signOutByNavigation } from '../harness/fixtures.mjs';

const DAY = 24 * 60 * 60 * 1000;

// Two comments of `user`, 8 and 6 days old. Written on a page without scripts: nothing sends or changes them meanwhile.
async function leaveBehind(page, user, boulderId, texts) {
    await page.goto('/__pw/blank');
    await page.evaluate(async ([userId, boulder, [old, young], day]) => {
        const db = await new Promise((done, fail) => {
            const request = indexedDB.open('blocwerk-offline');
            request.onsuccess = () => done(request.result);
            request.onerror = () => fail(request.error);
        });
        const store = db.transaction('actions', 'readwrite').objectStore('actions');
        for (const [text, days] of [[old, 8], [young, 6]]) {
            const id = crypto.randomUUID();
            store.add({
                clientRequestId: id, kind: 'comment', queuedForUserId: userId, dedupeKey: null, attempts: 0, nextAttemptAt: 0, lastError: null,
                payload: { boulderId: boulder, text, clientRequestId: id, queuedForUserId: userId }, createdAt: Date.now() - days * day
            });
        }
        await new Promise((done, fail) => {
            store.transaction.oncomplete = done;
            store.transaction.onerror = () => fail(store.transaction.error);
        });
        db.close();
    }, [user.id, boulderId, texts, DAY]);
}

const waiting = page => page.evaluate(async () => (await window.blocwerkOfflineQueue.pending()).map(e => e.payload.text)).catch(() => null);

for (const next of ['somebody else', 'nobody']) {
    test(`after 7 days it is gone with ${next} signed in, and what is younger waits for its person`, async ({ page, world, server }) => {
        const { id, boulder } = world.walls.alpha;
        const stamp = Date.now();
        const [old, young] = [`Eight days old ${stamp}`, `Six days old ${stamp}`];
        await signIn(page, world.users.carol, '/walls');
        await page.evaluate(() => window.blocwerkOfflineQueue.pending()); // the store exists now
        await signOutByNavigation(page);
        await leaveBehind(page, world.users.carol, boulder, [old, young]);
        const from = await server.mark();

        await (next === 'nobody' ? page.goto('/account/login') : signIn(page, world.users.bob, '/walls'));
        await expect.poll(() => waiting(page)).toEqual([young]);
        expect((await server.log(from)).filter(e => e.url.startsWith('/api/offline/')), 'sent as somebody else').toEqual([]);

        await signIn(page, world.users.carol, `/walls/${id}/boulders/${boulder}`);
        await expect.poll(() => waiting(page)).toEqual([]);
        await page.reload();
        await expect(page.locator('.comments-section')).toContainText(young);
        await expect(page.locator('.comments-section')).not.toContainText(old);
    });
}
