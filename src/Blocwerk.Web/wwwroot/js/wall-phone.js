/*
 * The photo of the new wall editor (WallPhotoEditor.Phone.cs, wall-editor-phone.css, wall-editor-wide.css). On a phone it
 * opens as high as the screen leaves it, on a wide screen on the wall in it (wall-photo-wide.js). The round button shows
 * the whole of it, or fills the screen again.
 */
window.bwWallPhone = (function () {
    'use strict';

    const PHONE = window.matchMedia('(max-width: 720px)');
    /** --options-low in wall-editor-phone.css: what the options have without covering the photo. */
    const LOW = 58;
    const heights = new WeakSet();
    /** How far uncover() has moved a photo. */
    const lifts = new WeakMap();
    /** The fingers on the photo, and what waits until they are off it and the click of a tap has met its hold. */
    const fingers = new Set();
    const CLICK_MS = 300;
    let waiting = null, clickDue = 0;

    /**
     * A hold is picked when the finger comes down, so its card comes while the finger is still there. The photo must not
     * move then: a drag measures from where the photo was at the press (wall-hold-drag.js), and the click would meet another hold.
     */
    function whenReleased(act) {
        waiting = act;
        if (!fingers.size && !clickDue) {
            release();
        }
    }

    function release() {
        clearTimeout(clickDue);
        clickDue = 0;
        const act = waiting;
        if (act && !fingers.size) {
            waiting = null;
            act();
        }
    }

    document.addEventListener('pointerdown', e => {
        if (e.isPrimary) {
            fingers.clear();                    // one whose end was never told
        }

        if (e.target.closest && e.target.closest('.wall-phone .editor-stage')) {
            fingers.add(e.pointerId);
        }
    }, true);
    ['pointerup', 'pointercancel'].forEach(name => window.addEventListener(name, e => {
        if (fingers.delete(e.pointerId) && !fingers.size) {
            clearTimeout(clickDue);
            clickDue = setTimeout(release, CLICK_MS);
        }
    }, true));
    window.addEventListener('click', () => clickDue && setTimeout(release, 0));

    /** The photo as high as its box, its middle in the middle; one that is higher than that at full width stays so. */
    function fill(viewport) {
        const zoom = filling(viewport);
        if (zoom) {
            window.bwViewport.centerOn(viewport, 0.5, 0.5, zoom);
        }
    }

    /** The zoom that fills the box, or 0 before the photo is there. The editor opens at it: scan-zoom.js counts from it. */
    function filling(viewport) {
        const img = viewport.querySelector('img.wall-photo');
        if (!img || !(img.naturalWidth > 0) || !(viewport.clientWidth > 0)) {
            return 0;
        }

        const photo = viewport.firstElementChild, now = viewport._bwModel ? viewport._bwModel.getZoom() : 1;
        const zoom = Math.max(1, now * Math.max(viewport.clientHeight / photo.offsetHeight, viewport.clientWidth / photo.offsetWidth));
        viewport._bwScanBase = zoom;
        return zoom;
    }

    /** What lies on the photo keeps above the options, which grow over the photo with a tool that needs more lines. */
    function watchOptions(viewport) {
        const shell = viewport.closest('.wall-phone'), options = shell && shell.querySelector('.bw-toolbar');
        if (!options || heights.has(options)) {
            return;
        }

        heights.add(options);
        new ResizeObserver(() => {
            shell.style.setProperty('--options-h', options.offsetHeight + 'px');
            whenReleased(() => uncover(viewport, options));
        }).observe(options);
        // With large letters the walk's card has more lines; the round buttons are above it.
        const walk = shell.querySelector('.wall-walk');
        if (walk) {
            new ResizeObserver(() => shell.style.setProperty('--walk-h', walk.offsetHeight + 'px')).observe(walk);
        }

        window.bwWallKeyboard.watch(shell);
    }

    /** Moves the photo up by this much; where it has no more of itself below, there is room, until the next zoom (viewport.js). */
    function shift(viewport, by) {
        const photo = viewport.firstElementChild, left = viewport.scrollHeight - viewport.clientHeight - viewport.scrollTop;
        if (by > left) {
            photo.style.marginBottom = ((parseFloat(photo.style.marginBottom) || 0) + by - left) + 'px';
        }

        viewport.scrollTop += by;
    }

    /**
     * A picked hold that the grown options cover comes up to just above them, and the photo goes back when they are low
     * again, unless somebody has moved it meanwhile. During the walk wall-highlight.js has the photo.
     */
    function uncover(viewport, options) {
        if (!PHONE.matches) {
            window.bwWallPhotoWide.uncover(viewport);
            return;
        }

        const last = lifts.get(viewport), photo = viewport.firstElementChild;
        lifts.delete(viewport);
        if (last && Math.abs(viewport.scrollTop - last.at) < 2 && photo.style.marginBottom === last.room) {
            viewport.scrollTop -= last.by;
            photo.style.marginBottom = last.before;
        }

        const stage = viewport.parentElement, walk = stage.querySelector('.wall-walk');
        const hold = PHONE.matches && walk?.hidden !== false && viewport.querySelector('svg.hold-overlay > [data-hold][stroke="#ffffff"]');
        const h = hold && hold.getBoundingClientRect(), box = viewport.getBoundingClientRect();
        const edge = box.bottom - Math.max(0, options.offsetHeight - LOW) - 10;
        if (!h || h.bottom <= edge || h.top >= box.bottom || h.right <= box.left || h.left >= box.right) {
            return;
        }

        const before = photo.style.marginBottom, was = viewport.scrollTop;
        shift(viewport, Math.max(0, Math.min(h.bottom - edge, h.top - box.top - 10)));
        lifts.set(viewport, { by: viewport.scrollTop - was, at: viewport.scrollTop, before: before, room: photo.style.marginBottom });
    }

    /** The picked hold, cut out of the photo with a little around it, on its card's canvas. */
    function picture(canvas, id) {
        // Also while the walk hides the card's head: it is shown again without another call.
        const editor = canvas && canvas.closest && canvas.closest('.wall-phone');
        const img = editor && editor.querySelector('img.wall-photo');
        const hold = editor && editor.querySelector('svg.hold-overlay > [data-hold="' + id + '"]');
        if (!img || !hold || !img.naturalWidth) {
            return;
        }

        // The overlay is 100 by 100 over the whole photo, whatever the photo's shape.
        const b = hold.getBBox(), g = canvas.getContext('2d'), size = canvas.width;
        const sx = img.naturalWidth / 100, sy = img.naturalHeight / 100;
        const k = size / (Math.max(b.width * sx, b.height * sy, 1) * 1.3);
        const line = new Path2D(), shape = pathOf(hold);
        const place = new DOMMatrix([k * sx, 0, 0, k * sy,
            (size / 2) - ((b.x + (b.width / 2)) * sx * k), (size / 2) - ((b.y + (b.height / 2)) * sy * k)]);
        line.addPath(shape, place);
        g.setTransform(1, 0, 0, 1, 0, 0);
        g.fillStyle = '#16162a';
        g.fillRect(0, 0, size, size);
        g.drawImage(img, place.e, place.f, img.naturalWidth * k, img.naturalHeight * k);
        g.lineWidth = 3;
        g.strokeStyle = '#fff';
        g.stroke(line);
    }

    function pathOf(hold) {
        const path = new Path2D(hold.getAttribute('d') || undefined), b = hold.getBBox();
        if (hold.points) {
            [...hold.points].forEach((p, i) => (i ? path.lineTo(p.x, p.y) : path.moveTo(p.x, p.y)));
            path.closePath();
        } else if (!hold.getAttribute('d')) {
            path.ellipse(b.x + (b.width / 2), b.y + (b.height / 2), b.width / 2, b.height / 2, 0, 0, 2 * Math.PI);
        }

        return path;
    }

    /** Answers whether this is a phone; the photo may still be loading. `frame` is where the wall is in it, if that is known. */
    function open(viewport, frame) {
        if (!viewport || !viewport.closest) {
            return false;
        }

        watchOptions(viewport);                 // on every screen: a phone held sideways is turned upright later
        window.bwWallPhotoWide.watch(viewport, frame);
        if (!PHONE.matches) {
            window.bwWallPhotoWide.open(viewport);
            return false;
        }

        const img = viewport.querySelector('img.wall-photo');
        if (img && img.complete && img.naturalWidth > 0) {
            fill(viewport);
        } else if (img) {
            // Not when somebody was faster than the photo and has zoomed.
            img.addEventListener('load', () => {
                const zoomed = viewport._bwModel?.getZoom() > 1.01, zoom = filling(viewport);
                if (zoom && !zoomed) {
                    window.bwViewport.centerOn(viewport, 0.5, 0.5, zoom);
                }
            }, { once: true });
        }

        return true;
    }

    document.addEventListener('click', e => {
        const button = e.target.closest && e.target.closest('[data-wall-fit]');
        const viewport = button && button.closest('.wall-phone').querySelector('.photo-viewport');
        if (viewport && viewport._bwModel) {
            if (viewport._bwModel.getZoom() > 1.01) {
                viewport._bwModel.resetToFit();
            } else if (PHONE.matches || !window.bwWallPhotoWide.toWall(viewport)) {
                fill(viewport);
            }
        }
    });

    return { open: open, shift: shift, picture: picture };
})();
