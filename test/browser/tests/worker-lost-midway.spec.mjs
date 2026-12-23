// A page whose worker is lost while it is open heals itself (item 84, worker-watch.js). WebKit's networking process is
// killed for real: the page keeps its controller, which never answers that page again, and only a reload helps. Only on a
// Mac: there the process can be told apart and killed; CI's WebKit has another one. The rules are in test/js/worker-watch.
import { execFileSync } from 'node:child_process';
import { test, expect, controlled } from '../harness/fixtures.mjs';
import { registerKiosk } from '../harness/kiosk.mjs';

// The networking processes of Playwright's WebKits on this Mac. Another run may have some too, so the test starts a browser
// of its own and kills only what is new since: ours is always among the new ones, so exactly one new one is ours.
function networkingProcesses() {
    const lines = execFileSync('/bin/ps', ['-Ao', 'pid=,comm=']).toString().split('\n');
    return lines.filter(l => l.includes('ms-playwright/webkit') && l.includes('WebKit.Networking')).map(l => parseInt(l, 10));
}

const answers = page => page.evaluate(() => window.bwAssetStore.askWorker(window).then(info => !!info));

for (const [name, minutes, reloads] of [['nobody has used', 11, true], ['somebody is using', 0, false]]) {
    test(`a tablet that ${name}: its worker is lost while the page is open`, async ({ playwright, world, baseURL }, info) => {
        test.skip(info.project.name !== 'webkit' || process.platform !== 'darwin', 'needs WebKit on a Mac');
        test.setTimeout(120000);
        const before = networkingProcesses();
        const browser = await playwright.webkit.launch();
        try {
            const page = await browser.newPage({ baseURL });
            await crashAndHeal(page, world, before, { minutes, reloads });
        } finally {
            await browser.close();
        }
    });
}

async function crashAndHeal(page, world, before, { minutes, reloads }) {
    await registerKiosk(page, world.kioskToken);
    await controlled(page);
    await page.evaluate(() => window.bwAssetCache.ready.then(() => undefined));
    expect(await answers(page)).toBe(true);
    const own = networkingProcesses().filter(pid => !before.includes(pid));
    console.log(`[worker lost midway] ${before.length} before, ${own.length} new`);
    test.skip(own.length !== 1, `${own.length} new networking processes: another WebKit started meanwhile`);
    let loads = 0;
    page.on('load', () => { loads++; });
    await page.evaluate(ago => {
        sessionStorage.removeItem('bw-sw-guard-reload');
        window.bwWorkerWatch.state().usedAt = Date.now() - ago;
    }, minutes * 60000);
    // The photo carousel scrolls itself now and then; that must not pass for a person.
    await page.evaluate(() => document.querySelector('.wall-carousel')?.dispatchEvent(new Event('scroll')));
    process.kill(own[0], 'SIGKILL');
    if (reloads) {
        await expect.poll(() => loads, { timeout: 60000 }).toBeGreaterThan(0);
        await expect.poll(() => answers(page).catch(() => false), { timeout: 30000 }).toBe(true);
    } else {
        await page.waitForFunction(() => window.bwWorkerWatch.state().lost, null, { timeout: 60000 });
        expect(await answers(page)).toBe(false);
        expect(loads).toBe(0);
    }
}
