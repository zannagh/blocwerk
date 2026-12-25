/*
 * The wall page's other look of the heat map: every hold of the panel in the colour of its usage step, as the wall editor
 * paints them under "Usage" (WallUsageHighlight.cs). The holds are those hold-tap.js was given, none is sent again.
 *
 * One canvas the size of the visible part of the photo, drawn by bwWallDark.cover: the rest of the photo goes dark, a
 * hold no boulder uses keeps a faint dashed outline, and a hold large enough on screen gets its number.
 *
 * A hold small on screen is drawn otherwise than in the editor: a used one in the full colour with one thin dark edge
 * (the two-line outline would leave a ring with a hole), an unused one not at all (its dashes would be noise).
 */
window.bwUsageColours = (function () {
    'use strict';

    /** A used hold narrower or lower than this on screen, in css pixels, is a plain dot. */
    const SMALL = 14;
    /** An unused one below this gets no outline. */
    const UNSEEN = 12;
    /** From here on a hold has its number: less than in the editor, as nothing else is written on it and a phone's photo is small. */
    const NUMBER_FROM = 16;
    const EDGE = 'rgba(10, 10, 20, 0.85)';
    const layers = new WeakMap();

    /** The last step the count reaches; a count that is not known is none. */
    function stepOf(count, steps) {
        return steps.filter(s => s.from <= (count || 0)).pop();
    }

    /** One hold as bwWallDark.cover draws it: path and box in 0..100 units. */
    function holdOf(item, steps) {
        const look = stepOf(item.u, steps).look, b = window.bwHoldHit.box(item);
        const box = { x: b.minX / 100, y: b.minY / 100, width: (b.maxX - b.minX) / 100, height: (b.maxY - b.minY) / 100 };
        let path = new Path2D();
        if (item.p) {
            path = new Path2D([item.p].concat(item.h || []).map(window.bwHoldTap.ringPath).join(' '));
        } else if (item.f) {
            path.rect(box.x, box.y, box.width, box.height);
        } else {
            path.arc(item.x / 100, item.y / 100, item.r / 100, 0, 2 * Math.PI);
        }

        return { look: look, number: item.u || null, quiet: !look.painted, path: path, box: box };
    }

    /**
     * The holds by their size on a photo of this size in css pixels: those bwWallDark.cover draws, and the used ones
     * too small for its marks. Unused ones too small to see are in neither.
     */
    function split(holds, full) {
        const side = h => Math.min(h.box.width * full.w, h.box.height * full.h) / 100;
        return {
            marked: holds.filter(h => side(h) >= (h.quiet ? UNSEEN : SMALL)),
            small: holds.filter(h => !h.quiet && side(h) < SMALL),
        };
    }

    function draw(canvas, viewport, photo, holds) {
        const parts = split(holds, { w: photo.offsetWidth, h: photo.offsetHeight });
        window.bwWallDark.cover(canvas, viewport, photo, parts.marked, NUMBER_FROM);
        // The legend names the unused holds only while their outlines are there (usage-heat.css).
        viewport.parentElement.toggleAttribute('data-unused-drawn', parts.marked.some(h => h.quiet));
        const view = window.bwWallDark.fit(canvas, viewport, photo), g = canvas.getContext('2d');
        const sx = view.full.w / 100 * view.ratio, sy = view.full.h / 100 * view.ratio;
        const move = new DOMMatrix([sx, 0, 0, sy, -view.left * view.ratio, -view.top * view.ratio]);
        g.setTransform(1, 0, 0, 1, 0, 0);
        g.setLineDash([]);
        g.strokeStyle = EDGE;
        g.lineWidth = view.ratio;
        for (const hold of parts.small) {
            // In canvas pixels, as wall-dark.js draws its lines.
            const path = new Path2D();
            path.addPath(hold.path, move);
            g.fillStyle = hold.look.color;
            g.fill(path, 'evenodd');
            g.stroke(path);
        }
    }

    function attach(canvas) {
        const photo = canvas.closest('.photo-editor'), viewport = photo.parentElement;
        const layer = { canvas: canvas, photo: photo, viewport: viewport, holds: [] };
        layer.draw = function () {
            if (canvas.isConnected) {
                draw(canvas, viewport, photo, layer.holds);
                return;
            }

            viewport.removeEventListener('scroll', layer.draw);
            sizes.disconnect();
        };
        const sizes = new ResizeObserver(layer.draw);
        viewport.addEventListener('scroll', layer.draw, { passive: true });
        sizes.observe(photo);
        sizes.observe(viewport);
        layers.set(canvas, layer);
        return layer;
    }

    return {
        stepOf: stepOf,
        split: split,

        /** Paints the panel's holds on the canvas; steps as WallUsageHighlight.Steps. */
        show: function (canvas, steps) {
            const layer = layers.get(canvas) || attach(canvas);
            layer.holds = window.bwHoldTap.items(layer.viewport).map(item => holdOf(item, steps));
            layer.draw();
        },
    };
})();
