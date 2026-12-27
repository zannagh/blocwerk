// A visitor's map (PublicGymMap.razor) zooms and pans once this has loaded gym-map-plan.js; without it the drawing is as the server sent it.
// Deferred, and not a module itself: it loads the module only on a page that has such a drawing.
(function () {
    'use strict';

    const FOUND = '.gym-plan-stage > svg[data-view]';
    const seen = new WeakSet();
    let plans = null;

    // everything: after an enhanced navigation, when an old element may hold new values and is read again.
    async function mountAll(everything) {
        const found = [...document.querySelectorAll(FOUND)].filter(svg => everything || !seen.has(svg));
        if (!found.length) {
            return;
        }

        found.forEach(svg => seen.add(svg));
        plans ??= await import('/js/gym-map-plan.js');
        found.forEach(svg => plans.mount(svg));
    }

    mountAll(true);
    // A drawing that the page renders after it has loaded.
    new MutationObserver(() => mountAll(false)).observe(document.body, { childList: true, subtree: true });
    document.addEventListener('enhancedload', () => mountAll(true));
})();
