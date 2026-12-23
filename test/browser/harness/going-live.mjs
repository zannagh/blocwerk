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
    await page.goto(url);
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
