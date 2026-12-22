// A page whose browser storage fails at its start says so in the console, tries again and then has its offline copy
// (asset-retry.js), without a reload. Every page load here meets a storage that refuses its first open.
import { test, expect, signIn, signOutByNavigation, partitionOf, hasPageModules, settled, ledger } from '../harness/fixtures.mjs';

function refuseFirstOpen(page) {
    return page.addInitScript(() => {
        const open = IDBFactory.prototype.open;
        let refused = false;
        IDBFactory.prototype.open = function (name, ...rest) {
            if (name === 'blocwerk-assets' && !refused) {
                refused = true;
                throw new DOMException('refused by the test', 'UnknownError');
            }
            return open.call(this, name, ...rest);
        };
    });
}

test('a page whose storage failed at the start keeps its offline copy a few seconds later', async ({ page, world }) => {
    const said = [];
    page.on('console', message => said.push(message.text()));
    await refuseFirstOpen(page);
    await signIn(page, world.users.alice);
    await page.goto(`/walls/${world.walls.alpha.id}`);
    test.skip(!(await hasPageModules(page)), 'needs the page modules');
    await settled(page);

    const partition = await partitionOf(page);
    const book = await ledger(page, partition);
    expect(book.kind).toBe('idb');
    expect(book.meta.activePartition).toBe(partition);
    expect(book.walls.map(w => w.wallId)).toContain(world.walls.alpha.id);
    expect(said.filter(text => text.includes("the browser's storage failed (open): UnknownError"))).not.toEqual([]);
});

test('the second start does everything a start does', async ({ page, world }) => {
    await signIn(page, world.users.alice);
    await page.goto(`/walls/${world.walls.alpha.id}`);
    test.skip(!(await hasPageModules(page)), 'needs the page modules');
    await settled(page);
    const alice = await partitionOf(page);
    expect((await ledger(page, alice)).walls).not.toEqual([]);

    await refuseFirstOpen(page);
    await signOutByNavigation(page);
    await signIn(page, world.users.bob);
    await page.goto(`/walls/${world.walls.bobs.id}`);
    await settled(page);

    const bob = await partitionOf(page);
    expect((await ledger(page, bob)).walls.map(w => w.wallId)).toContain(world.walls.bobs.id);
    const old = await ledger(page, alice);
    expect([old.kind, old.walls, old.assets]).toEqual(['idb', [], []]);
});
