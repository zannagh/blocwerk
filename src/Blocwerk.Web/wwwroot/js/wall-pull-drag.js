/*
 * Setting a hold's pull direction in the wall editor (WallPhotoEditor, Pull tool), handled in the browser.
 *
 * In the Pull tool every hold has a small dot at its centre ([data-pull-dot], cx/cy in the 0..100 viewBox). A press on
 * a dot and a drag set that hold's direction: while the pointer moves, a thin arrow from the centre to the pointer is
 * drawn into <g data-pull-layer> (which Blazor renders empty and never fills), and on release the server hears once,
 * as the vector from the centre to the release point (CommitPullDrag). A release near the centre sets nothing. A press
 * that never moves is left alone, so its click reaches the editor as a tap on the hold.
 *
 * Mouse, pen and finger alike. A claimed press stops at the dot (preventDefault: no compatibility mouse events, so no
 * mouse pan or long-press lens), and the viewport's touch recogniser (viewport-gestures.js) asks ownsTouch() and stands
 * down; the dots take touch-action: none (components.css) and a drag cancels its touchmoves (a listener on the svg,
 * only while the drag runs), so the browser does not scroll either (Chromium computes touch-action: none on the svg
 * dot, yet scrolled and cancelled the drag). A second finger cancels the drag and becomes the usual pinch. The click
 * that ends a drag is swallowed, only inside the drag's svg and only the next click: a mouse or pen drag always ends
 * in one. A finger drag ends in one only when it stayed within the browser's tap slop, so only such a drag that set a
 * direction arms it, briefly; after a longer finger drag, or a jittery tap that set nothing, the next tap goes through.
 *
 * A mouse or pen over a hold that has a direction shows its arrow: the editor renders it hidden ([data-pull-for]) and
 * this marks the hovered one .is-hover.
 *
 * An editor takes part by rendering data-hold-drag-key on its .photo-editor and registering a .NET reference under
 * that key (the same key as wall-hold-drag.js).
 */
window.wallPullDrag = (function () {
    'use strict';

    const SVG_NS = 'http://www.w3.org/2000/svg';

    /** Client pixels the pointer must travel before a press counts as a drag, not a tap. */
    const START_PX = 4;

    /** How long the click that may end a drag is waited for: a mouse or pen drag ends in one, a finger drag rarely. */
    const SWALLOW_MS = 500;
    const SWALLOW_TOUCH_MS = 350;

    /** About the browser's tap slop: a finger that never strayed further from its press may still end in a click. */
    const TAP_SLOP_PX = 15;
    const editors = new Map();
    let drag = null;
    let hover = null;
    /** After a drag, the click that may end it: { svg, until }. */
    let swallow = null;

    function dotOf(target) {
        return target && target.closest ? target.closest('[data-pull-dot]') : null;
    }

    function toClient(svg, x, y) {
        const m = svg.getScreenCTM();
        const pt = svg.createSVGPoint();
        pt.x = x;
        pt.y = y;
        const p = m ? pt.matrixTransform(m) : pt;
        return { x: p.x, y: p.y };
    }

    function toViewBox(svg, point) {
        const m = svg.getScreenCTM();
        const pt = svg.createSVGPoint();
        pt.x = point.x;
        pt.y = point.y;
        const p = m ? pt.matrixTransform(m.inverse()) : pt;
        return [p.x, p.y];
    }

    function layer(svg) {
        return svg.querySelector('g[data-pull-layer]');
    }

    function clear(svg) {
        const g = svg ? layer(svg) : null;
        while (g && g.firstChild) {
            g.removeChild(g.firstChild);
        }
    }

    function draw(d) {
        d.frame = 0;
        const g = layer(d.svg);
        const a = window.bwPullGeometry.arrow(d.centre, d.pointer);
        clear(d.svg);
        if (!g || !a) {
            return;
        }

        const shaft = a.shaft.map(function (p) { return toViewBox(d.svg, { x: p[0], y: p[1] }); });
        const head = a.head.map(function (p) { return toViewBox(d.svg, { x: p[0], y: p[1] }).join(','); }).join(' ');
        for (const part of ['case', 'main']) {
            const group = document.createElementNS(SVG_NS, 'g');
            group.setAttribute('class', 'hold-pull-' + part);
            const line = document.createElementNS(SVG_NS, 'line');
            line.setAttribute('x1', shaft[0][0]);
            line.setAttribute('y1', shaft[0][1]);
            line.setAttribute('x2', shaft[1][0]);
            line.setAttribute('y2', shaft[1][1]);
            const tip = document.createElementNS(SVG_NS, 'polyline');
            tip.setAttribute('points', head);
            group.appendChild(line);
            group.appendChild(tip);
            g.appendChild(group);
        }
    }

    function listen(on, svg) {
        const change = on ? window.addEventListener : window.removeEventListener;
        change.call(window, 'pointermove', onMove, true);
        change.call(window, 'pointerup', onUp, true);
        change.call(window, 'pointercancel', onCancel, true);
        if (on) {
            svg.addEventListener('touchmove', onTouchMove, { passive: false });
        } else {
            svg.removeEventListener('touchmove', onTouchMove, { passive: false });
        }
    }

    function finish() {
        const d = drag;
        drag = null;
        listen(false, d.svg);
        if (d.frame) {
            cancelAnimationFrame(d.frame);
        }

        try {
            d.target.releasePointerCapture(d.pointerId);
        } catch (_) { /* never captured, or already released */ }
        clear(d.svg);
        return d;
    }

    function onCancel() {
        if (drag) {
            finish();
        }
    }

    function onDown(e) {
        if (drag) {
            // A second finger: this is a pinch, the drag is dropped.
            if (e.pointerId !== drag.pointerId) {
                onCancel();
            }

            return;
        }

        if (!e.isPrimary || (e.pointerType === 'mouse' && e.button !== 0)) {
            return;
        }

        const dot = dotOf(e.target);
        const container = dot ? dot.closest('.photo-editor[data-hold-drag-key]') : null;
        const editor = container ? editors.get(container.getAttribute('data-hold-drag-key')) : null;
        if (!editor || !dot.ownerSVGElement) {
            return;
        }

        e.stopPropagation();
        if (e.cancelable) {
            e.preventDefault();
        }

        const svg = dot.ownerSVGElement;
        const cx = Number(dot.getAttribute('cx'));
        const cy = Number(dot.getAttribute('cy'));
        drag = {
            pointerId: e.pointerId, id: dot.getAttribute('data-pull-dot'), target: dot, svg: svg, editor: editor,
            cx: cx, cy: cy, centre: toClient(svg, cx, cy), start: { x: e.clientX, y: e.clientY },
            pointer: { x: e.clientX, y: e.clientY }, moved: false, reach: 0, frame: 0
        };
        try {
            dot.setPointerCapture(e.pointerId);
        } catch (_) { /* a synthetic pointer cannot be captured */ }
        listen(true, svg);
    }

    function onMove(e) {
        const d = drag;
        if (!d || e.pointerId !== d.pointerId) {
            return;
        }

        const travel = Math.hypot(e.clientX - d.start.x, e.clientY - d.start.y);
        d.reach = Math.max(d.reach, travel);
        if (!d.moved && travel < START_PX) {
            return;
        }

        d.moved = true;
        d.pointer = { x: e.clientX, y: e.clientY };
        if (e.cancelable) {
            e.preventDefault();
        }

        if (!d.frame) {
            d.frame = requestAnimationFrame(function () { draw(d); });
        }
    }

    function onUp(e) {
        if (!drag || e.pointerId !== drag.pointerId) {
            return;
        }

        const d = finish();
        if (!d.moved) {
            return;
        }

        const touch = e.pointerType === 'touch';
        const pointer = { x: e.clientX, y: e.clientY };
        const sets = !!window.bwPullGeometry.pullFromDrag(d.centre, pointer);
        if (!touch || (sets && d.reach <= TAP_SLOP_PX)) {
            swallow = { svg: d.svg, until: performance.now() + (touch ? SWALLOW_TOUCH_MS : SWALLOW_MS) };
        }

        if (!sets) {
            return;
        }

        const end = toViewBox(d.svg, pointer);
        d.editor.invokeMethodAsync('CommitPullDrag', d.id, (end[0] - d.cx) / 100, (end[1] - d.cy) / 100)
            .catch(function () { /* circuit gone */ });
    }

    function onClick(e) {
        const s = swallow;
        swallow = null;
        if (s && performance.now() < s.until && s.svg.contains(e.target)) {
            e.stopPropagation();
            e.preventDefault();
        }
    }

    function hoveredId(target) {
        const el = target && target.closest ? target.closest('[data-pull-dot], [data-hold]') : null;
        if (!el || !el.ownerSVGElement || !el.ownerSVGElement.querySelector('[data-pull-layer]')) {
            return null;
        }

        return el.getAttribute('data-pull-dot') || el.getAttribute('data-hold');
    }

    function onOver(e) {
        if (e.pointerType === 'touch') {
            return;
        }

        const id = hoveredId(e.target);
        if (hover && (hover.id !== id || !hover.el.isConnected)) {
            hover.el.classList.remove('is-hover');
            hover = null;
        }

        const svg = id ? e.target.ownerSVGElement : null;
        const el = svg ? svg.querySelector('[data-pull-for="' + id + '"]') : null;
        if (el && !hover) {
            el.classList.add('is-hover');
            hover = { id: id, el: el };
        }
    }

    /**
     * A finger dragging a direction never scrolls the page: touch-action on an svg dot is not honoured everywhere.
     * Listens on the drag's svg only and only while it runs, so a scroll anywhere else never waits for this script.
     */
    function onTouchMove(e) {
        if (drag && e.cancelable) {
            e.preventDefault();
        }
    }

    document.addEventListener('pointerdown', onDown, true);
    document.addEventListener('pointerover', onOver, true);
    document.addEventListener('click', onClick, true);

    return {
        /** Registers the editor rendered with data-hold-drag-key="key". */
        register: function (key, dotnetRef) {
            editors.set(key, dotnetRef);
        },

        unregister: function (key) {
            if (drag && drag.editor === editors.get(key)) {
                finish();
            }

            editors.delete(key);
        },

        /** For viewport-gestures.js: true when this touch is a pull drag, so the viewport must neither pan nor zoom. */
        ownsTouch: function (e) {
            return !!drag || (!!e && e.touches && e.touches.length === 1 && !!dotOf(e.target));
        }
    };
})();
