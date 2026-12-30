// WebKit's networking process crashes now and then, and a navigation that runs then fails with its internal error. In
// WebKit only, and only for exactly that error of `page.goto`, the page is opened once more; each time writes a line, which
// flaky-report.mjs counts. Every other failure, any failure in Chromium, and a second crash fail the test: they may be the
// app's own fault.
const CRASH = 'page.goto: WebKit encountered an internal error';

export function gotoAgainAfterCrash(page, browserName) {
    if (browserName !== 'webkit') {
        return;
    }
    const goto = page.goto.bind(page);
    page.goto = async (url, options) => {
        try {
            return await goto(url, options);
        } catch (e) {
            if (e.message.split('\n')[0] !== CRASH) {
                throw e;
            }
            console.log(`[page lost] a crash of WebKit, opening the page once more: ${url}`);
            return await goto(url, options);
        }
    };
}
