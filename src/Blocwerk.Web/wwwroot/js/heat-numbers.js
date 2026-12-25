/*
 * The numbers of the wall page's heat map: how many boulders use each hold, on a small round disc at the hold.
 *
 * One canvas the size of the visible part of the photo (bwWallDark.fit), so a disc has the same size at every zoom and
 * stays round. The busiest hold goes first, and a number that would touch another is left out until one zooms in.
 * Which numbers fit is decided for the whole photo at a zoom, not for its visible part: panning changes none of them.
 */
window.bwHeatNumbers = (function () {
    'use strict';

    const FONT_PX = 13;
    const RADIUS = 10;
    const GAP = 2;
    const layers = new WeakMap();

    /**
     * The holds whose number fits on a photo of this size, with the place and radius of the disc in css pixels.
     * @param holds [{ x, y, r, c }], normalized; widthOf the width of a number in css pixels.
     */
    function choose(holds, width, height, widthOf) {
        const taken = [];
        for (const hold of [...holds].sort((a, b) => b.c - a.c || b.r - a.r)) {
            const radius = Math.max(RADIUS, (widthOf(hold.c) / 2) + 4);
            const inside = (at, size) => Math.min(Math.max(at, radius + 1), size - radius - 1);
            const x = inside((hold.x + (hold.r * 0.85)) * width, width), y = inside((hold.y - (hold.r * 0.85)) * height, height);
            if (!taken.some(t => Math.hypot(t.x - x, t.y - y) < t.radius + radius + GAP)) {
                taken.push({ x: x, y: y, radius: radius, c: hold.c });
            }
        }

        return taken;
    }

    function draw(layer) {
        const canvas = layer.canvas;
        if (getComputedStyle(canvas).display === 'none') {
            return;
        }

        const view = window.bwWallDark.fit(canvas, layer.viewport, layer.photo), g = canvas.getContext('2d');
        g.setTransform(view.ratio, 0, 0, view.ratio, 0, 0);
        g.clearRect(0, 0, view.w, view.h);
        g.font = '700 ' + FONT_PX + 'px ' + getComputedStyle(document.body).fontFamily;
        g.textAlign = 'center';
        g.textBaseline = 'middle';
        g.lineWidth = 1.5;
        g.strokeStyle = '#fff';
        const size = view.full.w + ' ' + view.full.h;
        if (layer.size !== size) {
            layer.size = size;
            const widths = new Map(layer.holds.map(h => [h.c, 0]));
            widths.forEach((_, c) => widths.set(c, g.measureText(c).width));
            layer.fits = choose(layer.holds, view.full.w, view.full.h, c => widths.get(c));
        }

        for (const n of layer.fits) {
            const x = n.x - view.left, y = n.y - view.top;
            if (x > -n.radius && y > -n.radius && x < view.w + n.radius && y < view.h + n.radius) {
                g.beginPath();
                g.arc(x, y, n.radius, 0, 2 * Math.PI);
                g.fillStyle = '#1c1c24';
                g.fill();
                g.stroke();
                g.fillStyle = '#fff';
                g.fillText(n.c, x, y + 0.5);
            }
        }
    }

    function attach(canvas) {
        const photo = canvas.closest('.photo-editor'), viewport = photo.parentElement;
        const layer = { canvas: canvas, photo: photo, viewport: viewport, holds: [], fits: [], size: '' };
        const onView = function () {
            if (canvas.isConnected) {
                draw(layer);
                return;
            }

            viewport.removeEventListener('scroll', onView);
            sizes.disconnect();
            shown.disconnect();
        };
        const sizes = new ResizeObserver(onView), shown = new MutationObserver(onView);
        viewport.addEventListener('scroll', onView, { passive: true });
        sizes.observe(photo);
        sizes.observe(viewport);
        // What makes the numbers visible (usage-heat.css): the # button, and being zoomed in.
        shown.observe(viewport, { attributes: true, attributeFilter: ['data-bw-zoomed'] });
        shown.observe(viewport.parentElement, { attributes: true, attributeFilter: ['class'] });
        layers.set(canvas, layer);
        return layer;
    }

    return {
        choose: choose,

        /** Shows these holds' numbers ([{ x, y, r, c }], normalized) on the canvas. */
        show: function (canvas, holds) {
            const layer = layers.get(canvas) || attach(canvas);
            layer.holds = holds;
            layer.size = '';
            draw(layer);
        },
    };
})();
