/*
 * Pure geometry for the wall editor's pull-direction drag (wall-pull-drag.js), with no DOM.
 *
 *  - pullFromDrag: the direction a press on a hold's centre dot and its release give, or null when the pointer
 *    stayed too close to the centre to mean one (a tap, or a press let go where it started).
 *  - arrow: the thin arrow drawn while dragging, in screen pixels: the shaft and the two barbs of its head, so the
 *    head keeps its shape on the stretched overlay (the caller maps every point back into the viewBox).
 *
 * Loaded as a plain script (window.bwPullGeometry) and by node (module.exports) for the tests.
 */
(function (root, factory) {
    'use strict';
    const api = factory();
    if (typeof module === 'object' && module.exports) {
        module.exports = api;
    } else {
        root.bwPullGeometry = api;
    }
})(typeof self !== 'undefined' ? self : this, function () {
    'use strict';

    /** Screen pixels from the centre below which a release sets nothing. */
    const MIN_DRAG_PX = 12;

    /** The head's barb length in pixels, and the barbs' angle off the shaft. */
    const HEAD_PX = 7;
    const HEAD_ANGLE = Math.PI / 7;

    /**
     * The pull direction from a drag that started on a hold's centre and ended at the pointer.
     * @param {{x: number, y: number}} centre the hold's centre, in screen pixels
     * @param {{x: number, y: number}} pointer where the pointer is, in screen pixels
     * @param {number} [minPx] how far the pointer must be from the centre
     * @returns {{dx: number, dy: number} | null} the vector from the centre to the pointer, or null
     */
    function pullFromDrag(centre, pointer, minPx) {
        const dx = pointer.x - centre.x;
        const dy = pointer.y - centre.y;
        const length = Math.hypot(dx, dy);
        if (!Number.isFinite(length) || length < (minPx === undefined ? MIN_DRAG_PX : minPx)) {
            return null;
        }

        return { dx: dx, dy: dy };
    }

    /**
     * The arrow from `from` to its tip at `to`, in the same units: the shaft and the head's barb ends.
     * @returns {{shaft: number[][], head: number[][]} | null} null when the two points coincide
     */
    function arrow(from, to, headPx) {
        const dx = to.x - from.x;
        const dy = to.y - from.y;
        const length = Math.hypot(dx, dy);
        if (!(length > 0)) {
            return null;
        }

        const head = Math.min(headPx === undefined ? HEAD_PX : headPx, length * 0.5);
        const back = Math.atan2(-dy, -dx);
        const barb = function (turn) {
            return [to.x + (Math.cos(back + turn) * head), to.y + (Math.sin(back + turn) * head)];
        };

        return { shaft: [[from.x, from.y], [to.x, to.y]], head: [barb(HEAD_ANGLE), [to.x, to.y], barb(-HEAD_ANGLE)] };
    }

    return { MIN_DRAG_PX: MIN_DRAG_PX, pullFromDrag: pullFromDrag, arrow: arrow };
});
