/*
 * The releases of the roadmap (RoadmapStrip.razor) slide sideways by themselves. This adds the two arrow buttons and the
 * faded edges while there is more to see, and brings the chosen release into view. No circuit holds the page. Deferred.
 */
(function () {
    'use strict';

    function edges(strip) {
        // An enhanced navigation away can leave the watched element behind with nothing in it.
        const view = strip.querySelector('.rm-view');
        if (!view) {
            return;
        }
        const max = view.scrollWidth - view.clientWidth;
        const less = view.scrollLeft > 4;
        const more = view.scrollLeft < max - 4;
        strip.querySelector('.rm-slide').hidden = max <= 4;
        strip.classList.toggle('less', less);
        strip.classList.toggle('more', more);
        const [back, on] = strip.querySelectorAll('[data-slide]');
        back.setAttribute('aria-disabled', String(!less));
        on.setAttribute('aria-disabled', String(!more));
    }

    // Sideways only: the page's own position is the browser's, which went to the release below.
    function reveal(view) {
        const chosen = view.querySelector('[aria-current]');
        if (!chosen) {
            return;
        }
        const at = chosen.getBoundingClientRect();
        const box = view.getBoundingClientRect();
        if (at.right > box.right - 56) {
            view.scrollBy({ left: at.right - box.right + 56, behavior: 'instant' });
        }
    }

    function mount(strip) {
        const view = strip.querySelector('.rm-view');
        if (!view) {
            return;
        }
        if (!view._bwRoadmap) {
            view._bwRoadmap = true;
            view.addEventListener('scroll', () => edges(strip), { passive: true });
            new ResizeObserver(() => edges(strip)).observe(view);
        }
        reveal(view);
        edges(strip);
    }

    const mountAll = () => document.querySelectorAll('.rm-strip').forEach(mount);

    document.addEventListener('click', e => {
        const button = e.target.closest?.('.rm-strip [data-slide]');
        if (button) {
            const view = button.closest('.rm-strip').querySelector('.rm-view');
            view.scrollBy({ left: Number(button.dataset.slide) * Math.max(168, view.clientWidth * 0.6) });
        }
    });

    mountAll();
    window.Blazor?.addEventListener?.('enhancedload', mountAll);
})();
