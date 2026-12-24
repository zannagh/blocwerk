import { expect } from '@playwright/test';

// A page arrives as finished HTML, then the live page takes its place: these stop in between.
// Holds the live page back until goLive(), and notes every action that is stored to be sent.
export async function openFirstHtml(page, url) {
    await page.addInitScript(() => {
        // Added again for every page a test opens.
        if (window.__open) {
            return;
        }
        const real = window.fetch;
        const gate = new Promise(open => { window.__open = open; });
        window.fetch = async function (...args) {
            if (String(args[0]?.url ?? args[0]).includes('_blazor/negotiate')) {
                window.__held = true;
                await gate;
            }
            return real.apply(this, args);
        };
    });
    // A server slower than 4 s gets the offline client instead (service-worker.js, HAND-OFF), which never goes live: here the
    // page is waited for, as during a deploy.
    await holdHandOff(page, true);
    await page.goto(url);
    await holdHandOff(page, false);
    expect(new URL(page.url()).pathname, 'the page came from the server, not from the offline client').not.toMatch(/^\/v\//);
    await page.waitForFunction(() => window.__held === true);
    await page.addStyleTag({ content: '.bw-consent { display: none !important; }' });
    await page.evaluate(() => {
        const queue = window.blocwerkOfflineQueue;
        const enqueue = queue.enqueue;
        window.__sent = [];
        queue.enqueue = function (kind, payload) {
            window.__sent.push({ kind, ...payload });
            return enqueue.apply(this, arguments);
        };
        window.__control = () => document.querySelector('.content button') ?? document.querySelector('.content input, .oauth-container button');
        window.__first = window.__control();
        window.__clicked = [];
        document.addEventListener('click', event => window.__clicked.push(event.target.tagName), true);
    });
}

// Tells the worker, if there is one, that a deploy begins or is over. An empty page has none.
const holdHandOff = (page, hold) => page.evaluate(async type => {
    const registration = await navigator.serviceWorker?.getRegistration().catch(() => null);
    registration?.active?.postMessage({ proto: 1, type });
}, hold ? 'deploy-pending' : 'deploy-done');

export const sent = page => page.evaluate(() => window.__sent);
export const goLive = async page => {
    await page.evaluate(() => window.__open());
    await page.waitForFunction(() => !window.__first.isConnected && window.__control() !== null);
};

// Every running animation of what waits for the live page (off-dims, off-hides, off-shows), held at `ms` after it began.
export const holdAt = (page, ms) => page.evaluate(at => document.getAnimations().filter(a => a.animationName?.startsWith('off-')).map(a => {
    a.pause();
    a.currentTime = at;
    return a;
}).length, ms);
