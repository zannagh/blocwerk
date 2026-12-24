/*
 * bwGestures — the input recogniser shared by every viewport in the app.
 *
 * It normalises wheel / mouse / touch / Safari-gesture input into three intents and
 * forwards them to a "transform model" (see viewport.js):
 *
 *   model.panBy(dx, dy)                              screen px, content follows finger
 *   model.zoomBy(factor, clientX, clientY, pdx, pdy) anchored zoom + simultaneous pan
 *   model.toggleDoubleTapZoom(clientX, clientY)
 *   model.canPanFrom(target) -> bool
 *
 * Every intent is applied exactly once, synchronously, per input event: there is no
 * deferred second pass that could run against stale geometry.
 */
window.bwGestures = (function () {
    'use strict';

    const DOUBLE_TAP_MS = 320;
    const DOUBLE_TAP_SLOP = 32;
    const NOTIFY_DEBOUNCE_MS = 150;

    function clamp(v, lo, hi) {
        return Math.max(lo, Math.min(hi, v));
    }

    /** Trailing-edge debounced .NET notification. Never on the critical path. */
    function makeNotifier(dotnet, method, argsFn) {
        let timer = 0;
        return function () {
            if (!dotnet) {
                return;
            }

            clearTimeout(timer);
            timer = setTimeout(function () {
                try {
                    dotnet.invokeMethodAsync.apply(dotnet, [method].concat(argsFn()));
                } catch (_) { /* circuit gone */ }
            }, NOTIFY_DEBOUNCE_MS);
        };
    }

    /**
     * Whether grabbing this element should suppress viewport panning.
     * Blazor's `@onmousedown:stopPropagation` runs via the root-delegated dispatcher,
     * i.e. AFTER the native event already bubbled past the viewport, so we cannot rely
     * on it — detect interactive targets ourselves.
     */
    function isInteractiveTarget(target) {
        if (!target) {
            return false;
        }

        const tag = (target.tagName || '').toLowerCase();
        if (tag === 'circle' || tag === 'polygon' || tag === 'rect' || tag === 'path' || tag === 'ellipse') {
            return true;
        }

        try {
            const cursor = window.getComputedStyle(target).cursor;
            if (cursor === 'pointer' || cursor === 'grab' || cursor === 'grabbing') {
                return true;
            }
        } catch (_) { /* ignore */ }
        return false;
    }

    /**
     * Whether this touch/press started inside a wall editor that is currently in
     * hold-drag (Move) mode — the `.photo-editor` ancestor then carries [data-hold-drag].
     * Used to hand a one-finger gesture that grabbed a hold to Blazor's pointer drag
     * instead of panning the viewport, and to suppress the long-press lens while editing.
     */
    function isHoldDragTarget(target) {
        if (!target || typeof target.closest !== 'function') {
            return false;
        }

        try {
            return !!target.closest('.photo-editor[data-hold-drag]');
        } catch (_) {
            return false;
        }
    }

    /**
     * Whether the wall editor's Shape tool owns this touch (see wall-shape-drag.js ownsTouch), or its Pull tool: a
     * finger on a hold's centre dot drags its direction (wall-pull-drag.js ownsTouch).
     */
    function shapeToolOwns(e) {
        try {
            return !!(window.wallShapeDrag && window.wallShapeDrag.ownsTouch(e))
                || !!(window.wallPullDrag && window.wallPullDrag.ownsTouch(e));
        } catch (_) {
            return false;
        }
    }

    function touchDistance(touches) {
        const dx = touches[0].clientX - touches[1].clientX;
        const dy = touches[0].clientY - touches[1].clientY;
        return Math.sqrt(dx * dx + dy * dy);
    }

    function touchCenter(touches) {
        return {
            x: (touches[0].clientX + touches[1].clientX) / 2,
            y: (touches[0].clientY + touches[1].clientY) / 2,
        };
    }

    /**
     * Every node bindGestures has put listeners on `window` for. Mirrors viewport.js's
     * `bwSwipeBound`: a re-render replaces the viewport element without telling us, and the
     * window-level mouse listeners it left behind would keep closing over the dead node forever.
     * Binding a new viewport first sweeps out every entry whose node has left the document, so the
     * list holds one entry per live viewport and the page has at most a couple of those.
     */
    const bwWindowBound = [];

    function releaseDetached() {
        for (let i = bwWindowBound.length - 1; i >= 0; i--) {
            const entry = bwWindowBound[i];
            if (entry.el && entry.el.isConnected) {
                continue;
            }

            entry.release();
            bwWindowBound.splice(i, 1);
        }
    }

    /**
     * Normalises wheel / mouse / touch / Safari-gesture input into three intents on
     * `model`: panBy(dx, dy), zoomBy(factor, clientX, clientY, panDx, panDy) and
     * toggleDoubleTapZoom(clientX, clientY). All deltas are screen pixels and every
     * intent is applied exactly once per input event — no deferred second pass.
     */
    function bindGestures(el, model) {
        releaseDetached();

        // ---- Press and hold on the wall photo shows the magnifier (photo-lens.js) above the finger or the cursor. It
        // follows the press while held and goes on release, on a move past the slop BEFORE it appears, on a second finger,
        // or on scroll/wheel/pinch. Only over a `.photo-editor img.wall-photo`, or the photo of a full-screen stage that is
        // looked at (data-lens, StageOverlay.razor), and never on an interactive target (a hold), so the editor's own hold
        // drag/tap is untouched. A stage drawn a quarter turn round says so (model.quarterTurned).
        const LENS_HOLD_MS = 450;
        const LENS_SLOP = 8;
        const lens = window.bwPhotoLens.create(model);
        let lensTimer = 0;

        function lensPhoto() {
            return el.querySelector('.photo-editor img.wall-photo, .bw-stage-world[data-lens] img.wall-photo');
        }

        // The boulder page's photo carries `data-lens-overlay`: there the marked holds show in the magnifier too.
        function lensOverlay(img) {
            const editor = img.closest('[data-lens-overlay]');
            return editor ? (img.closest('.bw-compare-layer') || editor).querySelector('svg.hold-overlay') : null;
        }

        function armLens(clientX, clientY, target) {
            cancelLens();
            if (isInteractiveTarget(target)) {
                return; // a hold: leave it to the editor's own drag/tap
            }

            if (isHoldDragTarget(target)) {
                return; // editor Move mode: the lens is unwanted and clashes with the iOS callout window
            }

            // On the comparison slider's second photo (clipped, so only its visible side is hit) the lens shows that one.
            const compared = target && target.closest && target.closest('.bw-compare-layer');
            const img = compared ? compared.querySelector('img') : lensPhoto();
            if (!img || !(img.naturalWidth > 0)) {
                return;
            }

            lensTimer = setTimeout(function () {
                lensTimer = 0;
                // The 3D scan is the current wall: never behind the comparison's second photo.
                lens.show(img, clientX, clientY, { overlay: lensOverlay(img), scan: !img.closest('.bw-compare-layer') });
            }, LENS_HOLD_MS);
        }

        function cancelLens() {
            clearTimeout(lensTimer);
            lensTimer = 0;
            lens.hide();
        }

        // ---- wheel: ctrl/cmd (and trackpad pinch, which browsers synthesise as
        // ctrl+wheel) zooms; plain wheel pans.
        el.addEventListener('scroll', cancelLens, { passive: true });
        el.addEventListener('wheel', function (e) {
            cancelLens();
            if (e.ctrlKey || e.metaKey) {
                e.preventDefault();
                model.zoomBy(Math.exp(-e.deltaY * 0.01), e.clientX, e.clientY, 0, 0);
            } else if (!model.capturesPan || model.capturesPan()) {
                e.preventDefault();
                model.panBy(-e.deltaX, -e.deltaY);
            }
            // Otherwise the viewport is at fit: let the wheel scroll the page.
        }, { passive: false });

        // ---- Safari macOS/iOS pinch. blockPageZoom() preventDefaults these on
        // `window`, but window listeners run in the bubble phase — the target-phase
        // listener here still sees them first.
        let gestureScale = 1;
        el.addEventListener('gesturestart', function (e) {
            e.preventDefault();
            cancelLens();
            gestureScale = 1;
        }, { passive: false });

        el.addEventListener('gesturechange', function (e) {
            e.preventDefault();
            const scale = e.scale || 1;
            model.zoomBy(scale / (gestureScale || 1), e.clientX, e.clientY, 0, 0);
            gestureScale = scale;
        }, { passive: false });

        el.addEventListener('gestureend', function (e) {
            e.preventDefault();
        }, { passive: false });

        // ---- mouse drag = pan
        let mouseDown = false;
        let mouseX = 0;
        let mouseY = 0;
        let mouseMoved = 0;

        // Suppress the browser's native image drag (the drag ghost) so a left-click-drag
        // pans the zoomed viewport instead of trying to copy the image. Unconditional:
        // native image drag is never wanted here. Mouse/touch events still flow normally.
        el.addEventListener('dragstart', function (e) {
            e.preventDefault();
        });

        el.addEventListener('mousedown', function (e) {
            if (e.button !== 0 && e.button !== 1) {
                return;
            }

            if (!model.canPanFrom(e.target)) {
                return;
            }

            mouseDown = true;
            mouseX = e.clientX;
            mouseY = e.clientY;
            mouseMoved = 0;
            armLens(e.clientX, e.clientY, e.target);
        });

        // Ends a mouse drag from any source: the release itself, a release the window never saw
        // (focus lost, the OS took the pointer, a context menu opened over the press). Without the
        // latter the button reads as still held and the image keeps panning with nothing pressed.
        function endMouseDrag() {
            mouseDown = false;
            mouseMoved = 0;
            cancelLens();
            setTimeout(function () { delete el.dataset.panActive; }, 0);
        }

        function onWindowMouseMove(e) {
            if (!mouseDown) {
                return;
            }

            if (lens.shown()) {
                lens.move(e.clientX, e.clientY);
                return; // lens owns the gesture; don't also pan
            }

            const dx = e.clientX - mouseX;
            const dy = e.clientY - mouseY;
            mouseMoved += Math.abs(dx) + Math.abs(dy);
            if (mouseMoved > LENS_SLOP) {
                cancelLens(); // moved before the hold fired: it's a drag, not a long-press
            }

            if (mouseMoved > 3) {
                if (model.capturesPan && !model.capturesPan()) {
                    return; // at fit: nothing to pan
                }

                mouseX = e.clientX;
                mouseY = e.clientY;
                model.panBy(dx, dy);
                el.dataset.panActive = 'true';
            }
        }

        window.addEventListener('mousemove', onWindowMouseMove);
        window.addEventListener('mouseup', endMouseDrag);
        // A drag the window stops seeing: the pointer went to another window/tab, the OS cancelled
        // it, or a context menu opened over the press and swallowed the mouseup.
        window.addEventListener('blur', endMouseDrag);
        window.addEventListener('pointercancel', endMouseDrag);
        el.addEventListener('contextmenu', endMouseDrag);

        bwWindowBound.push({
            el: el,
            release: function () {
                window.removeEventListener('mousemove', onWindowMouseMove);
                window.removeEventListener('mouseup', endMouseDrag);
                window.removeEventListener('blur', endMouseDrag);
                window.removeEventListener('pointercancel', endMouseDrag);
            },
        });

        el.addEventListener('dblclick', function (e) {
            if (!model.canPanFrom(e.target)) {
                return;
            }

            e.preventDefault();
            model.toggleDoubleTapZoom(e.clientX, e.clientY);
        });

        // ---- touch: 1 finger = pan, 2 fingers = one combined pinch-zoom + pan.
        let mode = null;
        let lastX = 0;
        let lastY = 0;
        let lastDist = 0;
        let lastCx = 0;
        let lastCy = 0;
        let touchMoved = 0;
        // The one-finger gesture began on a hold / interactive shape. We still track
        // it as a *potential* pan (drag-beats-tap): only a stationary touch is handed
        // back to the shape as a tap; the moment the finger travels past the slop it
        // becomes a pan of the viewport instead.
        let startInteractive = false;
        // The one-finger gesture grabbed a hold in a wall editor that is in Move mode.
        // The viewport must NOT pan for it — Blazor's pointer drag owns the hold instead.
        let startHoldDrag = false;
        let lastTapAt = 0;
        let lastTapX = 0;
        let lastTapY = 0;

        el.addEventListener('touchstart', function (e) {
            // The wall editor's Shape tool (wall-shape-drag.js) is dragging a point, erasing or painting, or a
            // pen is on the photo and this is the palm beside it: the gesture is not the viewport's.
            if (shapeToolOwns(e)) {
                cancelLens();
                mode = 'shape';
                return;
            }

            if (e.touches.length === 2) {
                e.preventDefault();
                cancelLens(); // second finger: this is a pinch, not a long-press
                mode = 'pinch';
                lastDist = touchDistance(e.touches);
                const c = touchCenter(e.touches);
                lastCx = c.x;
                lastCy = c.y;
            } else if (e.touches.length === 1) {
                // Always arm a pan, even when the touch lands on a hold. We defer the
                // pan/tap decision to how far the finger travels (see touchmove/touchend)
                // rather than refusing to pan up-front — otherwise grabbing a hold would
                // freeze the whole viewport for the gesture.
                mode = 'pan';
                startInteractive = !model.canPanFrom(e.target);
                startHoldDrag = startInteractive && isHoldDragTarget(e.target);
                lastX = e.touches[0].clientX;
                lastY = e.touches[0].clientY;
                touchMoved = 0;
                armLens(e.touches[0].clientX, e.touches[0].clientY, e.target);
            }
        }, { passive: false });

        el.addEventListener('touchmove', function (e) {
            if (mode === 'shape') {
                return;
            }

            // Once the lens is up it owns the single-finger gesture: it follows the finger
            // and the viewport does not pan until release.
            if (lens.shown() && e.touches.length === 1) {
                e.preventDefault();
                lens.move(e.touches[0].clientX, e.touches[0].clientY);
                return;
            }

            if (mode === 'pinch' && e.touches.length === 2) {
                e.preventDefault();
                const dist = touchDistance(e.touches);
                const c = touchCenter(e.touches);
                // Incremental, so it can never fight a stale start-anchor: scale and
                // centre movement since the previous frame are fed to ONE call that
                // zooms about the live centre and pans by the centre delta.
                model.zoomBy(dist / Math.max(lastDist, 1), c.x, c.y, c.x - lastCx, c.y - lastCy);
                lastDist = dist;
                lastCx = c.x;
                lastCy = c.y;
                el.dataset.panActive = 'true';
            } else if (mode === 'pan' && e.touches.length === 1) {
                if (startHoldDrag) {
                    // Grabbed a hold in editor Move mode: don't preventDefault or pan —
                    // let Blazor's pointer drag move the hold (the shape has touch-action:none).
                    return;
                }

                const dx = e.touches[0].clientX - lastX;
                const dy = e.touches[0].clientY - lastY;
                touchMoved += Math.abs(dx) + Math.abs(dy);
                if (touchMoved > LENS_SLOP) {
                    cancelLens(); // moved before the hold fired: it's a pan, not a long-press
                }

                if (touchMoved > 4) {
                    if (model.capturesPan && !model.capturesPan()) {
                        // At fit: don't preventDefault, so the browser scrolls the page
                        // (touch-action: pan-y). A tap still registers for double-tap zoom.
                        return;
                    }

                    e.preventDefault();
                    lastX = e.touches[0].clientX;
                    lastY = e.touches[0].clientY;
                    model.panBy(dx, dy);
                    el.dataset.panActive = 'true';
                }
            }
        }, { passive: false });

        el.addEventListener('touchend', function (e) {
            if (mode === 'shape') {
                mode = e.touches.length === 0 ? null : mode;
                return;
            }

            // Tear down the lens (or a still-pending long-press timer). If it was showing,
            // this release belongs to the lens: swallow it so it doesn't also fire a tap /
            // double-tap zoom.
            const wasLens = lens.shown();
            cancelLens();
            if (wasLens && e.touches.length === 0) {
                e.preventDefault();
                mode = null;
                setTimeout(function () { delete el.dataset.panActive; }, 0);
                return;
            }

            // Lifting one finger of a pinch continues as a pan with the survivor.
            if (e.touches.length === 1 && mode === 'pinch') {
                mode = 'pan';
                lastX = e.touches[0].clientX;
                lastY = e.touches[0].clientY;
                touchMoved = Number.MAX_SAFE_INTEGER;
                return;
            }

            if (e.touches.length > 0) {
                return;
            }

            // A tap that began on a hold belongs to the hold: leave it to that element's
            // own click handling and don't hijack it for double-tap zoom. A drag (moved
            // past the slop) never reaches here as a tap, and because the finger moved
            // the browser won't synthesise a click, so the hold is not toggled either.
            const wasTap = mode === 'pan' && touchMoved <= 4 && !startInteractive;
            mode = null;
            startInteractive = false;
            startHoldDrag = false;
            setTimeout(function () { delete el.dataset.panActive; }, 0);

            const t = e.changedTouches[0];
            if (!wasTap || !t) {
                return;
            }

            const now = Date.now();
            if (now - lastTapAt < DOUBLE_TAP_MS &&
                Math.abs(t.clientX - lastTapX) < DOUBLE_TAP_SLOP &&
                Math.abs(t.clientY - lastTapY) < DOUBLE_TAP_SLOP) {
                e.preventDefault(); // suppress the synthesised dblclick
                model.toggleDoubleTapZoom(t.clientX, t.clientY);
                lastTapAt = 0;
            } else {
                lastTapAt = now;
                lastTapX = t.clientX;
                lastTapY = t.clientY;
            }
        }, { passive: false });
    }

    return {
        bind: bindGestures,
        clamp: clamp,
        makeNotifier: makeNotifier,
        isInteractiveTarget: isInteractiveTarget,
    };
})();

