/*
 * The comparison slider of the panel viewer (PanelCompareDivider / PanelCompareLayer). The line stays where the user put
 * it on screen; the second photo lies inside the zoomed layer, so its clip is worked out again whenever that layer moves:
 * zoom and pan rewrite the style attributes (viewport.js), scrolling and resizing are observed. Nothing calls the server.
 */
window.bwPanelCompare = (function () {
    'use strict';

    const KEY_STEP = 0.05;
    const PAGE_STEP = 0.2;
    const bound = new Map(); // viewer key -> state, until dispose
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
        divider.setAttribute('aria-valuetext', `${Math.round(state.at * 100)} % old photo`);
        const cut = clamp((view.left + x - rect.left) / rect.width) * 100;
        layer.style.clipPath = `inset(0 ${100 - cut}% 0 0)`;
        clearOfButton(state);
    }

    // Near the right edge the "Now" tag would slide under the full-screen button: it steps aside until there is room.
    function clearOfButton({ viewport, divider }) {
        const tag = divider.querySelector('.bw-compare-tag.now');
        const button = viewport.parentElement.querySelector('.bw-stage-open');
        const a = tag.getBoundingClientRect();
        const b = button && button.getBoundingClientRect();
        const under = !!b && a.right > b.left && a.left < b.right && a.bottom > b.top && a.top < b.bottom;
        tag.style.visibility = under ? 'hidden' : '';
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
            const to = {
                ArrowLeft: state.at - KEY_STEP, ArrowRight: state.at + KEY_STEP,
                PageDown: state.at - PAGE_STEP, PageUp: state.at + PAGE_STEP, Home: 0, End: 1
            }[e.key];
            if (to !== undefined) {
                e.preventDefault();
                moveTo(state, to);
            }
        });
    }

    /** Follows the photo layer; the returned function stops following it. */
    function watch(state) {
        const again = () => apply(state);
        const resized = new ResizeObserver(again);
        const moved = new MutationObserver(again);
        for (const el of [state.viewport, state.viewport.querySelector('.photo-editor')]) {
            resized.observe(el);
            moved.observe(el, { attributes: true, attributeFilter: ['style'] });
        }
        state.viewport.addEventListener('scroll', again, { passive: true });
        return () => {
            resized.disconnect();
            moved.disconnect();
            state.viewport.removeEventListener('scroll', again);
        };
    }

    function dispose(key) {
        bound.get(key)?.stop();
        bound.delete(key);
    }

    return {
        /**
         * Called after each render of a viewer that compares: binds once per line, then puts line and clip back in step.
         * A panel with nothing to compare has no line, and its watching stops.
         */
        sync: function (viewport, key) {
            const divider = viewport && viewport.parentElement && viewport.parentElement.querySelector('.bw-compare-divider');
            let state = bound.get(key);
            if (state && (state.divider !== divider || state.viewport !== viewport)) {
                dispose(key);
                state = null;
            }
            if (!divider) {
                return;
            }

            if (!state) {
                state = { viewport, divider, at: 0.5 };
                bound.set(key, state);
                bindDivider(state);
                state.stop = watch(state);
            }
            apply(state);
        },
        dispose
    };
})();
