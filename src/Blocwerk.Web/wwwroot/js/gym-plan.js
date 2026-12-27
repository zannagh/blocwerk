// A visitor's map (PublicGymMap.razor) zooms and pans once this has loaded gym-map-plan.js; without it the drawing is as the server sent it.
// Deferred, and not a module itself: it loads the module only on a page that has such a drawing.
(function () {
    'use strict';

    const FOUND = '.gym-plan-stage > svg[data-view]';
    const WAIT = 120; // ms: the page changes in bursts
    // What each drawing was mounted for: an enhanced navigation can keep the element and hand it another floor's values.
    const mounted = new WeakMap();
    const live = new Set();
    let plans = null;
    let timer = 0;
    let everything = false;

    const keyOf = svg => `${svg.dataset.view}|${svg.dataset.whole}`;

    // everything: after an enhanced navigation the page may have morphed over an element that was kept, so it starts afresh.
    async function mountAll(all) {
        const found = [...document.querySelectorAll(FOUND)].filter(svg => all || mounted.get(svg) !== keyOf(svg));
        if (!found.length) {
            return;
        }

        found.forEach(svg => mounted.set(svg, keyOf(svg)));
        plans ??= await import('/js/gym-map-plan.js');
        // A drawing that the page took away no longer listens to anything.
        for (const gone of [...live].filter(svg => !svg.isConnected)) {
            plans.dispose(gone);
            live.delete(gone);
        }

        found.forEach(svg => {
            plans.mount(svg);
            live.add(svg);
        });
    }

    function later(all) {
        everything ||= all;
        clearTimeout(timer);
        timer = setTimeout(() => {
            const all = everything;
            everything = false;
            mountAll(all);
        }, all ? 0 : WAIT);
    }

    mountAll(true);
    // A drawing that the page renders after it has loaded, or another one in the place of the old.
    new MutationObserver(() => later(false)).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-view', 'data-whole'] });
    document.addEventListener('enhancedload', () => later(true));
    window.Blazor?.addEventListener?.('enhancedload', () => later(true));
})();
