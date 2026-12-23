/*
 * What somebody unfolds (or folds) before the page is live stays so. The page arrives as finished HTML, and the live page
 * then puts new elements in its place, folded as the server has them.
 *
 * Every <details> of the finished HTML is noted when the page arrives, with the state it came in. Once it has been taken
 * away, the new one gets its state, if that had been changed. That makes the same toggle event as a tap, so a part that
 * loads when it is opened loads. The new one is known by its id or data-bw-part, or by its looks, its words and its place
 * among its like. The place counts only while there are as many alike as there were: with one more or one less it could be
 * somebody else's. Nothing is carried to another page.
 *
 * Loaded before blazor-boot.js, used by begun-tap.js for a tap that is under way in that moment.
 */
(function () {
    'use strict';

    // Some parts come only when the live page has loaded. Later than this, a part opening by itself would be a surprise.
    const WAIT_MS = 10000;

    // The parts of the finished HTML: { part, key, index, open, goneAt }. `open`: the state its new one has or came with.
    let noted = [];
    let old = new WeakSet();
    let page = null;

    const observer = new MutationObserver(carryOver);

    function keyOf(part) {
        const line = part.querySelector(':scope > summary');
        return part.id || part.dataset.bwPart || [part.className, line && line.getAttribute('aria-label'), line && line.textContent.trim()].join('|');
    }

    function arrive() {
        page = location.pathname;
        const seen = new Map();
        noted = Array.from(document.querySelectorAll('details')).map(part => {
            const key = keyOf(part);
            const index = seen.get(key) || 0;
            seen.set(key, index + 1);
            return { part, key, index, open: part.open, goneAt: null };
        });
        old = new WeakSet(noted.map(n => n.part));
        observer.disconnect();
        if (noted.length > 0) {
            observer.observe(document.documentElement, { childList: true, subtree: true });
        }
    }

    function carryOver() {
        if (location.pathname !== page) {
            noted = [];
            observer.disconnect();
            return;
        }
        const now = performance.now();
        const gone = noted.filter(n => !n.part.isConnected);
        gone.forEach(n => { n.goneAt ??= now; });
        const changed = gone.filter(n => n.part.open !== n.open && now - n.goneAt < WAIT_MS);
        if (changed.length > 0) {
            const fresh = Array.from(document.querySelectorAll('details')).filter(part => !old.has(part));
            changed.forEach(n => {
                const alike = fresh.filter(f => keyOf(f) === n.key);
                const part = alike[n.index];
                if (part && alike.length === noted.filter(o => o.key === n.key).length) {
                    n.open = n.part.open;
                    part.open = n.open;
                }
            });
        }
        if (gone.length === noted.length && gone.every(n => n.part.open === n.open || now - n.goneAt >= WAIT_MS)) {
            observer.disconnect();
        }
    }

    window.blocwerkOpenParts = {
        // A tap on the line of a part that has been taken away under it.
        toggle: part => {
            part.open = !part.open;
            observer.observe(document.documentElement, { childList: true, subtree: true });
            carryOver();
        }
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', () => { arrive(); listen(); });
    } else {
        arrive();
        listen();
    }

    // From one page to the next without a reload, the next one comes as finished HTML too.
    function listen() {
        if (window.Blazor && window.Blazor.addEventListener) {
            window.Blazor.addEventListener('enhancedload', arrive);
        }
    }
})();
