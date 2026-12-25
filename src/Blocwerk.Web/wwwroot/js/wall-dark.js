/*
 * The dark layer of the new wall editor (WallDarkLayer.razor): everything but the highlighted holds goes dark.
 *
 * One canvas the size of the visible part of the photo, moved along with the scroll position, so its cost does not grow
 * with the zoom. It is redrawn in the same frame as whatever changed: viewport.js zooms by the layer's width and pans by
 * scrollLeft/scrollTop, and the browser reports both (resize, scroll) before it paints.
 *
 * The holds are read from the overlay's own elements ([data-hold]), with the translate a running drag puts on them.
 * Which hold is of which kind stands in data-kinds, how a kind is marked in data-looks, the kinds that stay
 * bright in data-highlight and those that keep a faint outline in data-quiet, apart by spaces. Their outlines and signs are drawn here too (wall-dark-marks.js).
 */
window.bwWallDark = (function () {
    'use strict';

    const DARK = 'rgba(0, 0, 0, 0.62)';
    /** Sharper than this shows no difference on a dark layer, and a phone with ratio 3 would fill twice the pixels. */
    const MAX_RATIO = 2;
    const layers = new WeakMap();

    const number = (el, name) => parseFloat(el.getAttribute(name)) || 0;

    /** One hold's shape as a path in the overlay's 0..100 units, from the element HoldShape drew for it. */
    function pathOf(el) {
        const path = new Path2D();
        if (el.tagName === 'path') {
            path.addPath(new Path2D(el.getAttribute('d')));
        } else if (el.tagName === 'polygon') {
            path.addPath(new Path2D('M' + el.getAttribute('points') + 'Z'));
        } else if (el.tagName === 'rect') {
            path.rect(number(el, 'x'), number(el, 'y'), number(el, 'width'), number(el, 'height'));
        } else {
            path.arc(number(el, 'cx'), number(el, 'cy'), number(el, 'r'), 0, 2 * Math.PI);
        }

        return path;
    }

    /**
     * The element that draws a hold: the first one with its id. The marks and names that carry the id too come after it,
     * and a hold with a hole draws its visible path before the solid one that takes the taps.
     */
    function shapesOf(svg, ids) {
        const found = new Map();
        for (const el of svg.querySelectorAll('[data-hold]')) {
            const id = el.getAttribute('data-hold');
            if (ids.has(id) && !found.has(id)) {
                found.set(id, el);
            }
        }

        return found;
    }

    /** Which names belong to a highlighted hold: wall-editor-new.css hides the others. */
    function markNames(svg, markOf) {
        for (const name of svg.querySelectorAll('foreignObject[data-hold]')) {
            const mark = markOf.get(name.getAttribute('data-hold'));
            name.toggleAttribute('data-lit', !!mark && !mark.quiet);
        }
    }

    function read(layer) {
        const words = name => (layer.canvas.getAttribute(name) || '').split(' ').filter(Boolean);
        const kinds = words('data-highlight'), quiet = words('data-quiet');
        layer.lit = null;
        if (!kinds.length && !quiet.length) {
            return;
        }

        const json = name => JSON.parse(layer.canvas.getAttribute(name) || '{}');
        const all = json('data-kinds'), looks = json('data-looks'), numbers = json('data-numbers'), markOf = new Map();
        const mark = isQuiet => kind => (all[kind] || []).forEach((id, i) =>
            markOf.set(id, { look: looks[kind], number: isQuiet || !numbers[kind] ? null : numbers[kind][i], quiet: isQuiet }));
        kinds.forEach(mark(false));
        quiet.forEach(mark(true));
        markNames(layer.svg, markOf);
        layer.lit = Array.from(shapesOf(layer.svg, markOf), ([id, el]) => ({ ...markOf.get(id), el: el, path: pathOf(el), box: el.getBBox() }));
    }

    /** The translate(x y) of a running drag, in the overlay's units. */
    function shift(el) {
        const match = /translate\(\s*([-\d.]+)[ ,]+([-\d.]+)/.exec(el.getAttribute('transform') || '');
        return match ? [parseFloat(match[1]), parseFloat(match[2])] : [0, 0];
    }

    /** How much of the photo is scrolled out to the left and above; the photo may stand inside the scrolled area with a margin. */
    function hiddenPart(v, p) {
        const inside = p.offsetParent === v;
        return [
            Math.max(0, v.scrollLeft - p.offsetLeft + (inside ? 0 : v.offsetLeft + v.clientLeft)),
            Math.max(0, v.scrollTop - p.offsetTop + (inside ? 0 : v.offsetTop + v.clientTop)),
        ];
    }

    /** Lays a canvas over the visible part of the photo; answers its place and size, and the photo's, in css pixels. */
    function fit(canvas, viewport, photo) {
        const [left, top] = hiddenPart(viewport, photo);
        const full = { w: photo.offsetWidth, h: photo.offsetHeight };
        const w = Math.min(viewport.clientWidth, full.w), h = Math.min(viewport.clientHeight, full.h);
        const ratio = Math.min(window.devicePixelRatio || 1, MAX_RATIO);
        const pw = Math.round(w * ratio), ph = Math.round(h * ratio);
        if (canvas.width !== pw || canvas.height !== ph) {
            canvas.width = pw;
            canvas.height = ph;
            canvas.style.width = w + 'px';
            canvas.style.height = h + 'px';
        }

        canvas.style.transform = 'translate(' + left + 'px, ' + top + 'px)';
        return { left: left, top: top, full: full, w: w, h: h, ratio: ratio };
    }

    function draw(layer) {
        layer.canvas.hidden = !layer.lit;
        if (layer.lit) {
            cover(layer.canvas, layer.viewport, layer.photo, layer.lit);
        }
    }

    /**
     * Darkens the visible part of the photo and draws the holds on it (also usage-colours.js). A hold is
     * { look, number, quiet, path, box, el }: path and box in 0..100 units, el only where a drag may move it. numberFrom:
     * how large a hold has to be on screen for its number, where that is not the editor's.
     */
    function cover(canvas, viewport, photo, holds, numberFrom) {
        const { left, top, full, w, h, ratio } = fit(canvas, viewport, photo), pw = canvas.width, ph = canvas.height;
        const g = canvas.getContext('2d');
        g.setTransform(1, 0, 0, 1, 0, 0);
        g.globalCompositeOperation = 'source-over';
        g.clearRect(0, 0, pw, ph);
        g.fillStyle = DARK;
        g.fillRect(0, 0, pw, ph);
        // Each hold is cut out by itself: where two of them overlap, one joined even-odd outline would go dark again.
        g.globalCompositeOperation = 'destination-out';
        g.fillStyle = '#000';
        const sx = full.w / 100 * ratio, sy = full.h / 100 * ratio;
        const places = holds.map(hold => {
            const [dx, dy] = hold.el ? shift(hold.el) : [0, 0], x = dx * sx - left * ratio, y = dy * sy - top * ratio;
            if (!hold.quiet) {
                g.setTransform(sx, 0, 0, sy, x, y);
                g.fill(hold.path, 'evenodd');
            }

            const b = hold.box;
            return {
                look: hold.look, number: hold.number, quiet: hold.quiet, path: hold.path, move: [sx, 0, 0, sy, x, y],
                x: (b.x * sx + x) / ratio, y: (b.y * sy + y) / ratio, w: b.width * sx / ratio, h: b.height * sy / ratio,
            };
        });
        drawMarks(g, places, ratio, w, h, numberFrom);
    }

    /** The outlines and signs over the finished dark: after the last hole, or a neighbour's would cut into them. */
    function drawMarks(g, places, ratio, w, h, numberFrom) {
        g.globalCompositeOperation = 'source-over';
        g.setTransform(1, 0, 0, 1, 0, 0);
        const faint = new Map();
        for (const p of places) {
            if (p.quiet) {
                faint.set(p.look, faint.get(p.look) || new Path2D());
                faint.get(p.look).addPath(p.path, new DOMMatrix(p.move));
            }
        }

        faint.forEach((path, look) => window.bwWallMarks.faint(g, path, look, ratio));
        for (const p of places) {
            if (!p.quiet && p.x < w && p.y < h && p.x + p.w > 0 && p.y + p.h > 0) {
                // In canvas pixels: the overlay's units are wider than high, and so would be the line.
                const path = new Path2D();
                path.addPath(p.path, new DOMMatrix(p.move));
                if (p.look.painted) {
                    window.bwWallMarks.paint(g, path, p.look);
                }

                window.bwWallMarks.outline(g, path, p.look, ratio, Math.min(p.w, p.h) < 14);
            }
        }

        const bright = places.filter(p => !p.quiet);
        window.bwWallMarks.signs(g, bright, ratio, w, h);
        window.bwWallMarks.numbers(g, bright, ratio, w, h, numberFrom);
    }

    /** At most one drawing per frame, however many holds changed. */
    function soon(layer, again) {
        layer.stale = layer.stale || again;
        if (!layer.frame) {
            layer.frame = requestAnimationFrame(function () {
                layer.frame = 0;
                if (!layer.canvas.isConnected) {
                    detach(layer);
                    return;
                }

                if (layer.stale) {
                    layer.stale = false;
                    read(layer);
                }

                draw(layer);
            });
        }
    }

    function detach(layer) {
        layer.viewport.removeEventListener('scroll', layer.onView);
        layer.sizes.disconnect();
        layer.changes.disconnect();
        layers.delete(layer.canvas);
    }

    function attach(canvas) {
        const photo = canvas && canvas.closest('.photo-editor');
        if (!photo || layers.has(canvas)) {
            return;
        }

        const layer = { canvas: canvas, photo: photo, viewport: photo.parentElement, svg: photo.querySelector('svg.hold-overlay'), lit: null, frame: 0, stale: false };
        layers.set(canvas, layer);
        layer.onView = function () {
            if (canvas.isConnected) {
                draw(layer);
            } else {
                detach(layer);
            }
        };
        layer.viewport.addEventListener('scroll', layer.onView, { passive: true });
        layer.sizes = new ResizeObserver(layer.onView);
        layer.sizes.observe(photo);
        layer.sizes.observe(layer.viewport);
        layer.changes = new MutationObserver(function (records) {
            // A drag only writes transforms: the shapes stay as they were read.
            const again = records.some(r => r.attributeName !== 'transform');
            if (again || layer.lit) {
                soon(layer, again);
            }
        });
        layer.changes.observe(canvas, { attributes: true, attributeFilter: ['data-highlight', 'data-quiet', 'data-kinds', 'data-looks', 'data-numbers'] });
        layer.changes.observe(layer.svg, {
            subtree: true, childList: true, attributes: true,
            attributeFilter: ['transform', 'points', 'd', 'cx', 'cy', 'r', 'x', 'y', 'width', 'height', 'data-hold']
        });
        soon(layer, true);
    }

    return { attach: attach, fit: fit, cover: cover };
})();
