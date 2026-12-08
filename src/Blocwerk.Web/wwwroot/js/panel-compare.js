/*
 * The comparison slider of the panel viewer (PanelCompareDivider / PanelCompareLayer). The line stays where the user put
 * it on screen; the second photo lies inside the zoomed layer, so its clip is worked out again whenever that layer moves:
 * zoom and pan rewrite the style attributes (viewport.js), scrolling and resizing are observed. Nothing calls the server.
 */
window.bwPanelCompare = (function () {
    'use strict';

    const KEY_STEP = 0.05;
    const bound = new WeakMap();
    const clamp = v => Math.min(1, Math.max(0, v));

    function apply(state) {
        const { viewport, divider } = state;
        const layer = viewport.querySelector('.bw-compare-layer');
        const view = viewport.getBoundingClientRect();
        const rect = layer && layer.getBoundingClientRect();
        if (!rect || !(rect.width > 0)) {
            return;
        }

        const x = view.width * state.at;
        divider.style.left = (viewport.offsetLeft + x) + 'px';
        divider.setAttribute('aria-valuenow', String(Math.round(state.at * 100)));
        const cut = clamp((view.left + x - rect.left) / rect.width) * 100;
        layer.style.clipPath = layer.dataset.side === 'right' ? `inset(0 0 0 ${cut}%)` : `inset(0 ${100 - cut}% 0 0)`;
    }

    function moveTo(state, at) {
        state.at = clamp(at);
        apply(state);
    }

    function bindDivider(state) {
        const { viewport, divider } = state;
        const follow = e => {
            const view = viewport.getBoundingClientRect();
            moveTo(state, (e.clientX - view.left) / view.width);
        };
        divider.addEventListener('pointerdown', e => {
            e.preventDefault();
            divider.setPointerCapture(e.pointerId);
            follow(e);
        });
        divider.addEventListener('pointermove', e => {
            if (divider.hasPointerCapture(e.pointerId)) {
                follow(e);
            }
        });
        // The line must not swallow the wheel: zoom and pan stay the photo's, also with the pointer on the line.
        divider.addEventListener('wheel', e => {
            if (!viewport.dispatchEvent(new WheelEvent('wheel', e))) {
                e.preventDefault();
            }
        }, { passive: false });
        divider.addEventListener('keydown', e => {
            const to = { ArrowLeft: state.at - KEY_STEP, ArrowRight: state.at + KEY_STEP, Home: 0, End: 1 }[e.key];
            if (to !== undefined) {
                e.preventDefault();
                moveTo(state, to);
            }
        });
    }

    function watch(state) {
        const again = () => apply(state);
        const resized = new ResizeObserver(again);
        const moved = new MutationObserver(again);
        for (const el of [state.viewport, state.viewport.querySelector('.photo-editor')]) {
            resized.observe(el);
            moved.observe(el, { attributes: true, attributeFilter: ['style'] });
        }
        state.viewport.addEventListener('scroll', again, { passive: true });
    }

    return {
        /** Called after each render of a viewer that compares: binds once, then puts line and clip back in step. */
        sync: function (viewport) {
            const divider = viewport && viewport.parentElement && viewport.parentElement.querySelector('.bw-compare-divider');
            if (!divider) {
                return;
            }

            let state = bound.get(divider);
            if (!state) {
                state = { viewport, divider, at: 0.5 };
                bound.set(divider, state);
                bindDivider(state);
                watch(state);
            }
            apply(state);
        }
    };
})();
