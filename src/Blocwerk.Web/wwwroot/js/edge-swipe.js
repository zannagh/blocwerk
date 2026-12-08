/*
 * Edge swipes on touch screens: a swipe that starts at the left screen edge goes back, one at the right edge goes
 * forward, with the page following the finger. A swipe that starts further in stays with the content (the carousels).
 *
 * Only where the browser has no such gesture of its own: Safari on iOS has one in a tab and is left alone. Where the
 * system takes the edge itself (Android gesture navigation, a native swipe in an installed app) it cancels the touch or
 * moves the history first, and nothing happens here.
 *
 * Where a swipe can go back, the pages' back arrows are hidden (body.bw-swipe-back, app.css).
 */
(function () {
    'use strict';

    const EDGE_PX = 20;
    const CLAIM_PX = 8;
    const FAR = 0.35;
    const FLICK_PX_PER_MS = 0.5;
    const SLIDE_MS = 180;
    const ARRIVE_MS = 1500;

    let swipe = null;
    let pops = 0;
    let arriveTimer = 0;

    const isTouch = win => !!win.matchMedia && win.matchMedia('(pointer: coarse)').matches;

    function browserSwipes(win) {
        const nav = win.navigator;
        const ios = /iPad|iPhone|iPod/.test(nav.userAgent) || (/Macintosh/.test(nav.userAgent) && nav.maxTouchPoints > 1);
        const installed = nav.standalone === true || win.matchMedia('(display-mode: standalone)').matches;
        return ios && !installed;
    }

    // -1 the left edge (back), 1 the right edge (forward), 0 neither.
    const edgeOf = (x, width) => (x <= EDGE_PX ? -1 : x >= width - EDGE_PX ? 1 : 0);

    const commits = (distance, ms, width) => distance >= width * FAR || (distance >= 40 && distance / ms >= FLICK_PX_PER_MS);

    function canGo(dir) {
        const api = window.navigation;
        if (dir < 0) {
            return api ? api.canGoBack : history.length > 1;
        }
        // Without the Navigation API there is no telling whether anything is ahead: the page would slide off for nothing.
        return !!api && api.canGoForward;
    }

    const isKiosk = () => document.body.dataset.bwKiosk !== undefined;

    // Something that owns the screen or holds unsaved work: a stray swipe must not leave it.
    function blocked(target) {
        return isKiosk()
            || document.documentElement.classList.contains('bw-stage-active')
            || !!document.querySelector('.bw-modal-backdrop')
            || !!(window.bwEditGuard && window.bwEditGuard.isEditing())
            || !!(window.visualViewport && window.visualViewport.scale > 1.01)
            || !!(target && target.closest && target.closest('input, textarea, select, [contenteditable]:not([contenteditable="false"])'));
    }

    // `left`, not a transform: a transform would re-anchor the page's fixed buttons and bars while it moves.
    function place(page, offset, animate) {
        page.classList.add('bw-swiping');
        page.style.transition = animate ? `left ${SLIDE_MS}ms ease-out` : 'none';
        page.style.left = `${offset}px`;
    }

    function restore() {
        clearTimeout(arriveTimer);
        const page = document.querySelector('main.content.bw-swiping');
        if (page) {
            page.classList.remove('bw-swiping');
            page.style.transition = '';
            page.style.left = '';
        }
    }

    function cancel() {
        if (swipe && swipe.claimed) {
            place(swipe.page, 0, true);
            arriveTimer = setTimeout(restore, SLIDE_MS);
        }
        swipe = null;
    }

    // Slides the page out, then moves in history. It stays out until the next page is in (enhanced load).
    function leave(page, dir) {
        place(page, -dir * window.innerWidth, true);
        const before = pops;
        setTimeout(() => {
            // The history already moved (a native gesture took the same swipe): not a second step.
            if (pops === before) {
                history.go(dir);
            }
            arriveTimer = setTimeout(restore, ARRIVE_MS);
        }, SLIDE_MS);
    }

    function onStart(event) {
        cancel();
        const touch = event.touches[0];
        const dir = event.touches.length === 1 ? edgeOf(touch.clientX, window.innerWidth) : 0;
        const page = document.querySelector('main.content');
        if (!dir || !page || blocked(event.target) || !canGo(dir)) {
            return;
        }
        restore();
        swipe = { dir, page, x: touch.clientX, y: touch.clientY, at: event.timeStamp, distance: 0, claimed: false };
    }

    function onMove(event) {
        if (!swipe) {
            return;
        }
        if (event.touches.length !== 1) {
            cancel();
            return;
        }
        const dx = event.touches[0].clientX - swipe.x;
        const dy = event.touches[0].clientY - swipe.y;
        if (!swipe.claimed && Math.abs(dy) > Math.abs(dx)) {
            swipe = null;
            return;
        }
        swipe.distance = Math.max(0, -swipe.dir * dx);
        swipe.claimed = swipe.claimed || swipe.distance >= CLAIM_PX;
        if (!swipe.claimed) {
            return;
        }
        // CLAIM_PX is inside the browser's touch slop, so the content under the finger has not started to scroll yet.
        if (event.cancelable) {
            event.preventDefault();
        }
        event.stopPropagation();
        place(swipe.page, -swipe.dir * swipe.distance, false);
    }

    function onEnd(event) {
        if (!swipe || !swipe.claimed || !commits(swipe.distance, event.timeStamp - swipe.at, window.innerWidth)) {
            cancel();
            return;
        }
        leave(swipe.page, swipe.dir);
        swipe = null;
    }

    function markArrows() {
        if (document.body) {
            document.body.classList.toggle('bw-swipe-back', isTouch(window) && !isKiosk() && canGo(-1));
        }
    }

    function install() {
        markArrows();
        window.addEventListener('pageshow', () => { restore(); markArrows(); });
        window.addEventListener('popstate', () => { pops++; cancel(); markArrows(); });
        if (window.bwNav && window.bwNav.onEnhancedLoad) {
            window.bwNav.onEnhancedLoad(() => { restore(); markArrows(); });
        }
        if (isTouch(window) && !browserSwipes(window)) {
            document.addEventListener('touchstart', onStart, { capture: true, passive: true });
            document.addEventListener('touchmove', onMove, { capture: true, passive: false });
            document.addEventListener('touchend', onEnd, { capture: true, passive: true });
            document.addEventListener('touchcancel', cancel, { capture: true, passive: true });
        }
    }

    // edgeOf is also what list rows use (swipe-delete.js) to leave these touches alone.
    window.bwEdgeSwipe = { browserSwipes, edgeOf, commits };

    if (typeof document !== 'undefined') {
        if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', install);
        } else {
            install();
        }
    }
})();
