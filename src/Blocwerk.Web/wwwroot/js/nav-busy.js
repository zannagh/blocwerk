/*
 * A sign that a navigation is under way: a thin bar along the top while the next page loads.
 *
 * Tapping a boulder starts an enhanced navigation (a fetch and a DOM merge) and the page stays as it was until the
 * answer arrives. On a slow connection that read as a dead tap, and people tapped again. So a tap on a link to another
 * page of this site sets `bw-navigating` on <html> once it has taken NAV_GRACE_MS (a quick page never flashes the bar),
 * and it is taken off when the page arrives (enhancedload), is left (pagehide), or after NAV_MAX_MS.
 *
 * Blazor's own click handler calls preventDefault for an enhanced navigation, so a cancelled click is not a sign that
 * nothing is loading; the short cap is what ends the bar for a link some other handler took over.
 */
(function (win) {
    'use strict';

    const doc = win.document;
    const CLASS = 'bw-navigating';
    const NAV_GRACE_MS = 400;
    const NAV_MAX_MS = 8000;
    let graceTimer = null;
    let maxTimer = null;

    function stop() {
        clearTimeout(graceTimer);
        clearTimeout(maxTimer);
        doc.documentElement.classList.remove(CLASS);
    }

    function start() {
        stop();
        graceTimer = setTimeout(() => doc.documentElement.classList.add(CLASS), NAV_GRACE_MS);
        maxTimer = setTimeout(stop, NAV_MAX_MS);
    }

    // Blazor's own click handler pushes the new URL before ours runs, so the page the tap left is read on the way down.
    let leaving = '';
    doc.addEventListener('click', () => {
        leaving = win.location.pathname + win.location.search;
    }, true);

    function goesElsewhere(link, event) {
        if (!link || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
            return false;
        }
        if ((link.target && link.target !== '_self') || link.hasAttribute('download') || link.origin !== win.location.origin) {
            return false;
        }
        return link.pathname + link.search !== leaving;
    }

    doc.addEventListener('click', event => {
        const link = event.target.closest ? event.target.closest('a[href]') : null;
        if (goesElsewhere(link, event)) {
            start();
        }
    });
    win.addEventListener('pagehide', stop);
    win.addEventListener('popstate', stop);
    if (win.Blazor && win.Blazor.addEventListener) {
        win.Blazor.addEventListener('enhancedload', stop);
    }
    win.bwNavBusy = { stop: stop };
})(window);
