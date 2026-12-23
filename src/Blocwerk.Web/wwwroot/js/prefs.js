/*
 * bwPrefs — tiny cookie-backed client preferences the server can also read.
 *
 * Values are written as plain cookies (not localStorage) so the server can read them on the
 * initial page load with no client-side flash. Path=/ + a one-year max-age + SameSite=Lax
 * mirrors cookie-consent.js.
 */
window.bwPrefs = (function () {
    'use strict';

    const LAST_PAGE_KEY = 'blocwerk-last-page';
    const ZOOM_LENS_MAG_KEY = 'blocwerk-zoom-lens-mag';
    const ZOOM_LENS_MAG_DEFAULT = 2;
    const ZOOM_LENS_MAG_MIN = 1;
    const ZOOM_LENS_MAG_MAX = 16;
    const TOOLBAR_PLACEMENT_KEY = 'blocwerk-toolbar-placement';
    const TOOLBAR_PLACEMENT_SIDEBAR = 'sidebar';
    const TOOLBAR_PLACEMENT_TOPBAR = 'topbar';
    const WALL_VIEW_KEY = 'blocwerk-wall-view';
    const CACHE_3D_KEY = 'blocwerk-cache-3d';
    const BOULDER_FILTERS_KEY = 'blocwerk-boulder-filters';
    const ONE_YEAR = 60 * 60 * 24 * 365;

    function readCookie(name) {
        const prefix = name + '=';
        const parts = document.cookie ? document.cookie.split(';') : [];
        for (let i = 0; i < parts.length; i++) {
            const c = parts[i].trim();
            if (c.indexOf(prefix) === 0) {
                // A malformed (tampered, truncated) value reads as unset rather than throwing at every caller,
                // so the next write simply replaces it.
                try {
                    return decodeURIComponent(c.substring(prefix.length));
                } catch (e) {
                    return null;
                }
            }
        }
        return null;
    }

    function writeCookie(name, value) {
        // Secure only over https, so the cookie still writes on a plain-http localhost dev server.
        const secure = location.protocol === 'https:' ? ';Secure' : '';
        document.cookie = name + '=' + encodeURIComponent(value) +
            ';path=/;max-age=' + ONE_YEAR + ';SameSite=Lax' + secure;
    }

    const UUID = '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';

    // The only pages worth coming back to, and the only parts of a query they are remembered with. An address can hold a
    // secret (an invitation, a visitor or share link, a sign-in code), which must not stay in a cookie for a year, so a page is
    // left out unless it stands here. This MUST stay the same as LastPageRedirect.cs; test/js/fixtures/last-page-routes.json
    // holds both to one list.
    const REOPENABLE = new RegExp(('^/(?:'
        + 'walls(?:/ID(?:/3d|/inventory)?)?'
        + '|gyms(?:/ID(?:/(?:sections|boulders)/ID)?)?'
        + '|public/(?:gyms(?:/ID)?|walls(?:/ID(?:/boulders/ID)?)?)'
        + '|activity(?:/ID)?|training/(?:hangboard|pullups)|session|profile|guides|tools'
        + ')$').replace(/ID/g, UUID));
    const REOPENABLE_QUERY = ['view', 'browse', 'style', 'hold', 'mine', 'boulder', 'mode', 'tab', 'page', 'archive', 'session'];

    // A boulder's page is remembered as its boulder LIST, so returning from a boulder lands on the list.
    const BOULDER_DETAIL = new RegExp('^/walls/(' + UUID + ')/boulders/' + UUID + '$');

    // The part of a query that may be remembered, with its "?", or nothing.
    function reopenableQuery(search) {
        const kept = [...new URLSearchParams(search)].filter(([key]) => REOPENABLE_QUERY.includes(key.toLowerCase()));
        return kept.length ? '?' + new URLSearchParams(kept) : '';
    }

    function isReopenable(value) {
        const at = value.indexOf('?');
        const path = at < 0 ? value : value.slice(0, at);
        return REOPENABLE.test(path)
            && [...new URLSearchParams(at < 0 ? '' : value.slice(at))].every(([key]) => REOPENABLE_QUERY.includes(key.toLowerCase()));
    }

    // An address an earlier version remembered may be one that must not be: it goes, on whatever page this runs.
    function clearUnfitLastPage() {
        const there = (document.cookie || '').split(';').some(c => c.trim().indexOf(LAST_PAGE_KEY + '=') === 0);
        if (there && !isReopenable(readCookie(LAST_PAGE_KEY) || '')) {
            document.cookie = LAST_PAGE_KEY + '=;path=/;max-age=0;SameSite=Lax';
        }
    }

    // The viewer's own lists BoulderBrowse.From reads (BoulderMines.FromSlug); any other ?mine= value names no list.
    const MINE_LISTS = { favorites: 'favorites', favourites: 'favorites', projects: 'projects' };

    // The boulder list a boulder page was opened from, as a query, in BoulderBrowse.From's order: hold=crimp, then
    // mine=favorites|projects, then style=power, else style=all.
    function boulderListLevel(params) {
        const hold = params.get('hold');
        const mine = MINE_LISTS[(params.get('mine') || '').trim().toLowerCase()];
        return hold
            ? 'hold=' + encodeURIComponent(hold)
            : mine
                ? 'mine=' + encodeURIComponent(mine)
                : 'style=' + encodeURIComponent(params.get('style') || 'all');
    }

    function recordLastPage() {
        // Defensive: never let a blocked cookie store or an odd location throw and break navigation.
        try {
            clearUnfitLastPage();
            const path = location.pathname;

            // Collapse a boulder-detail view to its boulder list so returning lands on the list: the list it was
            // opened from (its ?hold=, ?mine= or ?style=, which the boulder page carries), else the whole list. A bare
            // ?view=boulders would land on the boulder browser's cards instead.
            const detail = path.match(BOULDER_DETAIL);
            if (!detail && !REOPENABLE.test(path)) {
                return;
            }
            const value = detail
                ? '/walls/' + detail[1] + '?view=boulders&' + boulderListLevel(new URLSearchParams(location.search))
                : path + reopenableQuery(location.search);

            writeCookie(LAST_PAGE_KEY, value);
        } catch (e) {
            /* storage blocked or unavailable — silently skip. */
        }
    }

    // Record on the first load and on every SPA/enhanced navigation. Enhanced navigation morphs the
    // server DOM over ours without a full page load, so `enhancedload` (mirroring theme.js) is the
    // primary hook; popstate covers back/forward, and the initial call covers the first paint.
    function install() {
        try {
            recordLastPage();

            window.addEventListener('popstate', recordLastPage);

            // Blazor.start() runs later (blazor-boot.js), so poll briefly for the API and attach the
            // enhancedload listener once it exists rather than assuming it's ready at head-parse time.
            let tries = 0;
            const timer = setInterval(function () {
                tries++;
                if (window.Blazor && window.Blazor.addEventListener) {
                    window.Blazor.addEventListener('enhancedload', recordLastPage);
                    clearInterval(timer);
                } else if (tries > 100) {
                    clearInterval(timer);
                }
            }, 100);
        } catch (e) {
            /* never block page startup on recording. */
        }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', install);
    } else {
        install();
    }

    return {
        // Zoom-lens magnification: the long-press magnifier shows the wall photo at this multiple
        // of its ORIGINAL resolution. Stored as a plain integer cookie, clamped to a sane range.
        // Read defensively — an unset/garbage/out-of-range cookie falls back to the default.
        getZoomLensMag: function () {
            const n = parseInt(readCookie(ZOOM_LENS_MAG_KEY), 10);
            if (!isNaN(n) && n >= ZOOM_LENS_MAG_MIN && n <= ZOOM_LENS_MAG_MAX) {
                return n;
            }
            return ZOOM_LENS_MAG_DEFAULT;
        },
        setZoomLensMag: function (value) {
            let n = parseInt(value, 10);
            if (isNaN(n)) {
                n = ZOOM_LENS_MAG_DEFAULT;
            }
            n = Math.max(ZOOM_LENS_MAG_MIN, Math.min(ZOOM_LENS_MAG_MAX, n));
            writeCookie(ZOOM_LENS_MAG_KEY, String(n));
            return n;
        },

        // Toolbar placement: "topbar" (default) or "sidebar", the two shapes UnifiedToolbar renders.
        // Read server-side from the cookie on the prerender pass (WallPhotoEditor) so the editor's
        // very first paint is already in the right shape; read through here on every interactive pass
        // (a circuit's HttpContext still carries the cookies from when the circuit started). Anything
        // unrecognised means the default.
        getToolbarPlacement: function () {
            return readCookie(TOOLBAR_PLACEMENT_KEY) === TOOLBAR_PLACEMENT_SIDEBAR
                ? TOOLBAR_PLACEMENT_SIDEBAR
                : TOOLBAR_PLACEMENT_TOPBAR;
        },
        // Wall-editor overlay toggles (hold names, wall border, changed highlight, the
        // missing-information criteria), serialised by the C# side as "n1.b0.c1.i3". Opaque here on
        // purpose: WallViewPreference owns the format, and a second parser in JS would only drift.
        // Read server-side from the cookie on the prerender pass so the overlays are already right
        // on the first paint; read through here on every interactive pass (a circuit's HttpContext
        // still carries the cookies from when it started). Anything unset comes back as an empty
        // string, which means "all defaults".
        getWallView: function () {
            return readCookie(WALL_VIEW_KEY) || '';
        },
        setWallView: function (value) {
            const v = typeof value === 'string' ? value : '';
            writeCookie(WALL_VIEW_KEY, v);
            return v;
        },

        setToolbarPlacement: function (value) {
            const v = value === TOOLBAR_PLACEMENT_SIDEBAR
                ? TOOLBAR_PLACEMENT_SIDEBAR
                : TOOLBAR_PLACEMENT_TOPBAR;
            writeCookie(TOOLBAR_PLACEMENT_KEY, v);
            return v;
        },
        // Keep 3D data on this device (asset-cache.js). The one cache setting: wall data is always kept, 3D only when
        // this says "on" (an opt-in; a kiosk keeps 3D whatever it says). A cookie, so the offline client reads it too.
        getCache3d: function () {
            return readCookie(CACHE_3D_KEY) === 'on';
        },
        setCache3d: function (on) {
            writeCookie(CACHE_3D_KEY, on ? 'on' : 'off');
            return !!on;
        },
        // The boulder list's filters, per wall. Opaque here like the wall view: BoulderListFilterCookie owns the format
        // (and keeps it small). An empty value deletes the cookie instead of storing nothing for a year.
        getBoulderFilters: function () {
            return readCookie(BOULDER_FILTERS_KEY) || '';
        },
        setBoulderFilters: function (value) {
            const v = typeof value === 'string' ? value : '';
            if (v) {
                writeCookie(BOULDER_FILTERS_KEY, v);
            } else {
                document.cookie = BOULDER_FILTERS_KEY + '=;path=/;max-age=0;SameSite=Lax';
            }
            return v;
        },
        recordLastPage: recordLastPage
    };
})();
