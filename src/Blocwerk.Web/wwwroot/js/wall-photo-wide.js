/*
 * The photo of the new wall editor on a wide screen (wall-editor-wide.css): it opens on the wall in it, + and - zoom, and
 * below 1000 px, where the picked hold's card lies over the photo, a hold under the card comes out beside it.
 */
window.bwWallPhotoWide = (function () {
    'use strict';

    const PHONE = window.matchMedia('(max-width: 720px)');
    /** Narrower, the card takes its place from the photo (wall-editor-wide.css). */
    const CARD_OVER = window.matchMedia('(max-width: 999.98px)');
    const GAP = 10;
    const frames = new WeakMap(), stages = new WeakSet();
    /** How far uncover() has moved a photo. */
    const moved = new WeakMap();

    /** Shows the wall as large as the space allows; answers false where that is the whole photo, or the photo is not there yet. */
    function toWall(viewport) {
        const frame = frames.get(viewport), photo = viewport.firstElementChild, model = viewport._bwModel;
        if (!frame || !model || !photo.offsetWidth || !photo.offsetHeight) {
            return false;
        }

        const now = model.getZoom(), [x0, y0, x1, y1] = frame;
        const zoom = 0.98 * now * Math.min(viewport.clientWidth / ((x1 - x0) * photo.offsetWidth), viewport.clientHeight / ((y1 - y0) * photo.offsetHeight));
        if (!(zoom > 1.01)) {
            return false;
        }

        window.bwViewport.centerOn(viewport, (x0 + x1) / 2, (y0 + y1) / 2, zoom);
        return true;
    }

    function open(viewport) {
        const show = () => {
            const walled = toWall(viewport);
            if (!walled) {
                window.bwViewport.centerOn(viewport, 0.5, 0.5, 1);
            }

            // Where the editor opens: scan-zoom.js counts its fade from it.
            viewport._bwScanBase = walled && viewport._bwModel ? viewport._bwModel.getZoom() : 1;
        };
        const img = viewport.querySelector('img.wall-photo');
        if (img && !(img.complete && img.naturalWidth > 0)) {
            // Not when somebody was faster than the photo and has zoomed.
            img.addEventListener('load', () => PHONE.matches || viewport._bwModel?.getZoom() > 1.01 || show(), { once: true });
        }

        show();
    }

    /** Remembers where the wall is. When the space for the photo changes, its middle stays in the middle. */
    function watch(viewport, frame) {
        frames.set(viewport, frame);
        const stage = viewport.parentElement;
        if (!stages.has(stage)) {
            stages.add(stage);
            new ResizeObserver(() => {
                const model = viewport.isConnected && !PHONE.matches && viewport.closest('.wall-phone') && viewport._bwModel;
                if (model) {
                    model.zoomTo(model.getZoom());
                }
            }).observe(stage);
        }
    }

    const picked = viewport => viewport.querySelector('svg.hold-overlay > [data-hold][stroke="#ffffff"]');

    /** Zooms about the picked hold while it is in sight, so that it stays there, and else about the middle. */
    function zoomBy(viewport, factor) {
        const h = picked(viewport)?.getBoundingClientRect(), box = viewport.getBoundingClientRect();
        const x = h && h.left + (h.width / 2), y = h && h.top + (h.height / 2);
        const seen = h && x > box.left && x < box.right && y > box.top && y < box.bottom;
        viewport._bwModel?.zoomBy(factor, seen ? x : null, seen ? y : null, 0, 0);
    }

    /**
     * A picked hold under the card comes out just beside it, and the photo goes back when the card is gone, unless somebody
     * has moved it meanwhile.
     */
    function uncover(viewport) {
        const last = moved.get(viewport);
        moved.delete(viewport);
        if (last && Math.abs(viewport.scrollLeft - last.at) < 2) {
            viewport.scrollLeft -= last.by;
        }

        const hold = CARD_OVER.matches && viewport.closest('.wall-phone')?.querySelector('.wall-hold-card') && picked(viewport);
        if (!hold) {
            return;
        }

        const h = hold.getBoundingClientRect(), box = viewport.getBoundingClientRect(), was = viewport.scrollLeft;
        const by = Math.min(h.right - box.right + GAP, h.left - box.left - GAP);
        if (by > 0) {
            viewport.scrollLeft += by;
            moved.set(viewport, { by: viewport.scrollLeft - was, at: viewport.scrollLeft });
        }
    }

    document.addEventListener('click', e => {
        const button = e.target.closest && e.target.closest('[data-wall-zoom]');
        const viewport = button && button.closest('.wall-phone').querySelector('.photo-viewport');
        if (viewport) {
            zoomBy(viewport, parseFloat(button.dataset.wallZoom));
        }
    });

    return { open: open, toWall: toWall, uncover: uncover, watch: watch };
})();
