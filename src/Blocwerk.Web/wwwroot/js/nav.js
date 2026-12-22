/*
 * bwNav — hide/show toggle for the bottom tab bar, and the highlight on the current page's tab.
 *
 * MainLayout is rendered statically (no @rendermode), so the chevron buttons can't use Blazor
 * @onclick — the handlers never fire. Instead the collapsed STATE lives as a class on
 * document.body, toggled here and reflected purely in CSS:
 *   body.bw-tabbar-collapsed .bw-tabbar   { display: none; }   (hides the bar + its down-chevron)
 *   body.bw-tabbar-collapsed .tabbar-restore { display: flex; } (shows the floating up-chevron)
 *
 * The state persists to localStorage so it survives the static layout's per-navigation
 * re-renders. Enhanced navigation morphs the server DOM over ours without a full page load, so we
 * re-apply on `enhancedload` (mirroring theme.js) as well as on the first paint.
 */
(function () {
    'use strict';

    const KEY = 'blocwerk-tabbar-collapsed';
    const CLASS = 'bw-tabbar-collapsed';

    function isCollapsed() {
        try {
            return localStorage.getItem(KEY) === '1';
        } catch (e) {
            return false;
        }
    }

    function persist(collapsed) {
        try {
            if (collapsed) {
                localStorage.setItem(KEY, '1');
            } else {
                localStorage.removeItem(KEY);
            }
        } catch (e) {
            /* storage blocked (private mode) — the class still toggles for this view. */
        }
    }

    // Body may not exist yet when this script runs in <head>, so guard the access.
    function apply() {
        if (!document.body) {
            return;
        }
        document.body.classList.toggle(CLASS, isCollapsed());
    }

    // Whether `path` is `base` or sits under it, on a path-segment boundary (/walls/x is under /walls, /wallsx is not).
    function isUnder(path, base) {
        return path === base || path.indexOf(base + '/') === 0;
    }

    // How deep a tab's destination matches the current path: the length of the longest of its hrefs (plus any
    // data-nav-also paths) that the path sits under, or -1. Longest wins so the Home tab (one wall) beats Walls.
    function matchDepth(item, path) {
        const bases = [(item.getAttribute('href') || '').split(/[?#]/)[0]]
            .concat((item.getAttribute('data-nav-also') || '').split(' '))
            .filter(Boolean);
        return bases.reduce(function (best, base) {
            return isUnder(path, base) ? Math.max(best, base.length) : best;
        }, -1);
    }

    // The tab bar is rendered by the server, so the active class is set here from the URL (the CSS has always had
    // an .active style). Exactly one tab at most: the deepest match, the first one when two tie.
    function markActive() {
        const items = Array.prototype.slice.call(document.querySelectorAll('.bw-tabbar .nav-item'));
        const path = location.pathname.replace(/\/+$/, '') || '/';
        let winner = null;
        let depth = -1;
        items.forEach(function (item) {
            const d = matchDepth(item, path);
            if (d > depth) {
                depth = d;
                winner = item;
            }
        });
        items.forEach(function (item) {
            const on = item === winner;
            if (item.classList.contains('active') !== on) {
                item.classList.toggle('active', on);
            }
            if (on && item.getAttribute('aria-current') !== 'page') {
                item.setAttribute('aria-current', 'page');
            } else if (!on && item.hasAttribute('aria-current')) {
                item.removeAttribute('aria-current');
            }
        });
    }

    // Blazor patches the server-rendered bar into the page without the class (on an enhanced load, and when the circuit
    // connects), and that can land after the enhancedload event or before its listener is attached. So the bar is
    // watched: any change inside it that left the mark wrong is put right. markActive only writes what differs, so
    // its own writes settle at once.
    function watchTabbar() {
        if (!window.MutationObserver) {
            return;
        }
        let queued = false;
        new MutationObserver(function (records) {
            const inBar = records.some(function (r) {
                const el = r.target.nodeType === 1 ? r.target : r.target.parentElement;
                return el && (el.closest('.bw-tabbar') || el.querySelector('.bw-tabbar'));
            });
            if (inBar && !queued) {
                queued = true;
                Promise.resolve().then(function () {
                    queued = false;
                    markActive();
                });
            }
        }).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['class', 'href'] });
    }

    // Everything that runs after an enhanced navigation, behind ONE wait for the Blazor API (bwNav.onEnhancedLoad
    // adds to it, e.g. wall-carousel-nav.js). Each listener runs on its own: one that throws never stops the others.
    const enhancedLoadListeners = [apply, markActive];

    function onEnhancedLoad() {
        enhancedLoadListeners.forEach(function (listener) {
            try {
                listener();
            } catch (e) {
                /* a failed re-apply must not break the next one */
            }
        });
    }

    function install() {
        apply();
        markActive();
        watchTabbar();
        window.addEventListener('popstate', markActive);

        // Blazor.start() runs later (blazor-boot.js), so poll briefly for the API and attach the
        // enhancedload listener once it exists rather than assuming it's ready at head-parse time.
        try {
            let tries = 0;
            const timer = setInterval(function () {
                tries++;
                if (window.Blazor && window.Blazor.addEventListener) {
                    window.Blazor.addEventListener('enhancedload', onEnhancedLoad);
                    clearInterval(timer);
                } else if (tries > 100) {
                    clearInterval(timer);
                }
            }, 100);
        } catch (e) {
            /* never block page startup on wiring the re-apply hook. */
        }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', install);
    } else {
        install();
    }

    // Where the previous history step came from, for backTo(). Moves on every navigation (enhanced load, back/forward)
    // and follows a URL the wall carousel rewrote in place (replaced()).
    let current = here();
    let previous = null;

    function here() {
        return location.pathname + location.search;
    }

    function moved() {
        const now = here();
        if (now !== current) {
            previous = current;
            current = now;
        }
    }

    // An invitation link opened again in the tab that shows the page changes only the part behind the #, which loads
    // nothing. The page reads its token when it starts, so start it again.
    window.addEventListener('hashchange', function () {
        if (location.pathname === '/gyms/invitation') {
            location.reload();
        }
    });

    window.addEventListener('popstate', moved);
    enhancedLoadListeners.push(moved);

    // Wall overview is page index 2 in WallDetail's carousel (0 Settings, 1 Members, 2 Overview,
    // 3 Boulders, 4 Details).
    const WALL_OVERVIEW_PAGE = 2;

    window.bwNav = {
        // Runs `listener` after every enhanced navigation (see enhancedLoadListeners).
        onEnhancedLoad: function (listener) {
            enhancedLoadListeners.push(listener);
        },

        toggleTabbar: function () {
            const next = !isCollapsed();
            persist(next);
            if (document.body) {
                document.body.classList.toggle(CLASS, next);
            }
            return next;
        },

        // The Home tab means "the home wall's overview", but when the user is ALREADY on exactly
        // that URL there is nothing for the browser to navigate to and no parameter for the carousel
        // to react to — so after swiping to another page the tap would do nothing. Move the carousel
        // here instead. Every other case (a boulder, another wall, a ?view= variant) is a real
        // navigation that repositions the carousel by itself, so it falls through untouched, and so
        // does anything unexpected: a dead tap is worse than a redundant navigation.
        // The wall carousel replaced the current entry's URL (its ?view= follows the page); that is still this entry.
        replaced: function () {
            current = here();
        },

        // A "back to X" link: when X is exactly the page this one was opened from, step back to it instead of pushing
        // a second copy, so the browser's back button and the link agree and the list comes back as it was left.
        // Anything else (a fresh load, another page in between, a modified click) is an ordinary link.
        backTo: function (event, href) {
            try {
                if (event && (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)) {
                    return true;
                }

                const target = new URL(href, window.location.origin);
                if (target.origin !== window.location.origin || previous !== target.pathname + target.search
                    || window.history.length < 2) {
                    return true;
                }

                if (event) {
                    event.preventDefault();
                }

                window.history.back();
                return false;
            } catch (e) {
                return true;
            }
        },

        goHomeWall: function (event, href) {
            try {
                if (event && (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)) {
                    return true;
                }

                const target = new URL(href, window.location.origin);
                // The carousel keeps ?view= in step with its page, so "this exact URL" is the bare wall URL on any of
                // its pages: the settle that follows the move puts the URL back to the overview's.
                if (target.pathname !== window.location.pathname || (target.search && target.search !== window.location.search)) {
                    return true;
                }

                // Scoped to the wall page by the path comparison above: the walls list has no
                // carousel, and /activity's can never match a /walls/... href.
                const el = document.querySelector('.wall-carousel');
                if (!el || !window.wallCarousel) {
                    return true;
                }

                // Smooth: this is a tap the user made, not a deep link resolving.
                window.wallCarousel.scrollToPage(el, WALL_OVERVIEW_PAGE, true);
                if (event) {
                    event.preventDefault();
                }

                return false;
            } catch (e) {
                return true;
            }
        }
    };
})();
