/*
 * The pages of a gym for a visitor (PublicGymPages.razor): no circuit holds them, so this tells the carousel's script
 * (wall-carousel.js) where to land, and moves the marks on the names and dots with it. Deferred.
 */
(function () {
    'use strict';

    const ROOT = '.guest-gym .gym-pages';
    const trackOf = root => root.querySelector('.wall-carousel');

    function mark(root, page) {
        root.dataset.page = page;
        for (const link of root.querySelectorAll('[data-turn]')) {
            // Beside the map, Sections stands there as long as Info does not.
            const shown = link.closest('.carousel-beside') && page === 1 ? 2 : page;
            const on = Number(link.dataset.turn) === shown;
            if (link.classList.contains('dot')) {
                link.classList.toggle('active', on);
            } else if (on) {
                link.setAttribute('aria-current', 'page');
            } else {
                link.removeAttribute('aria-current');
            }
        }
    }

    function turn(root, page) {
        const track = trackOf(root);
        if (page < 0 || page >= track.children.length) {
            return;
        }
        window.wallCarousel.markPage(track, page);
        window.wallCarousel.scrollToPage(track, page, true);
        mark(root, page);
    }

    // Also after an enhanced navigation, which can keep the elements and give them another gym.
    async function mount(root) {
        const track = trackOf(root);
        const first = Number(track.dataset.initialPage);
        track._bwNavPath = location.pathname;
        await window.wallCarousel.initPage(track, first);
        window.wallCarousel.observe(track, { invokeMethodAsync: (_, page) => Promise.resolve(mark(root, page)) });
        window.wallCarousel.markPage(track, first);
        mark(root, first);
    }

    const mountAll = () => document.querySelectorAll(ROOT).forEach(mount);

    document.addEventListener('click', e => {
        const link = e.target.closest?.(`${ROOT} [data-turn]`);
        if (link && e.button === 0 && !e.metaKey && !e.ctrlKey && !e.shiftKey && !e.altKey) {
            e.preventDefault();
            turn(link.closest(ROOT), Number(link.dataset.turn));
        }
    }, true);

    document.addEventListener('keydown', e => {
        const step = { ArrowLeft: -1, ArrowRight: 1 }[e.key];
        const root = step && document.querySelector(ROOT);
        if (!root || e.defaultPrevented || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey || e.target.closest?.('input, select, textarea')
            || window.wallCarousel.beside(trackOf(root))) {
            return;
        }
        e.preventDefault();
        turn(root, Number(root.dataset.page) + step);
    });

    mountAll();
    window.Blazor?.addEventListener?.('enhancedload', mountAll);
})();
