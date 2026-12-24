/*
 * The wall editor on a phone (WallPhotoEditor.Phone.cs, wall-editor-phone.css): the photo opens as high as the screen
 * leaves it, and the round button shows the whole of it, or fills the screen again.
 */
window.bwWallPhone = (function () {
    'use strict';

    const PHONE = window.matchMedia('(max-width: 720px)');
    const heights = new WeakSet();

    /** The photo as high as its box, its middle in the middle; one that is higher than that at full width stays so. */
    function fill(viewport) {
        const img = viewport.querySelector('img.wall-photo');
        if (img && img.naturalWidth > 0 && viewport.clientWidth > 0) {
            const zoom = (viewport.clientHeight * img.naturalWidth) / (viewport.clientWidth * img.naturalHeight);
            window.bwViewport.centerOn(viewport, 0.5, 0.5, Math.max(1, zoom));
        }
    }

    /** What lies on the photo keeps above the options, which grow over the photo with a tool that needs more lines. */
    function watchOptions(viewport) {
        const shell = viewport.closest('.wall-phone'), options = shell && shell.querySelector('.bw-toolbar');
        if (!options || heights.has(options)) {
            return;
        }

        heights.add(options);
        new ResizeObserver(() => shell.style.setProperty('--options-h', options.offsetHeight + 'px')).observe(options);
    }

    /** Answers whether this is a phone; the photo may still be loading. */
    function open(viewport) {
        if (!viewport || !viewport.closest) {
            return false;
        }

        watchOptions(viewport);                 // on every screen: a phone held sideways is turned upright later
        if (!PHONE.matches) {
            return false;
        }

        const img = viewport.querySelector('img.wall-photo');
        if (img && img.complete && img.naturalWidth > 0) {
            fill(viewport);
        } else if (img) {
            // Not when somebody was faster than the photo and has zoomed.
            img.addEventListener('load', () => viewport._bwModel?.getZoom() > 1.01 || fill(viewport), { once: true });
        }

        return true;
    }

    document.addEventListener('click', e => {
        const button = e.target.closest && e.target.closest('[data-wall-fit]');
        const viewport = button && button.closest('.wall-phone').querySelector('.photo-viewport');
        if (viewport && viewport._bwModel) {
            if (viewport._bwModel.getZoom() > 1.01) {
                viewport._bwModel.resetToFit();
            } else {
                fill(viewport);
            }
        }
    });

    return { open: open };
})();
