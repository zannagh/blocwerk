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

    /**
     * The part of the page currently on screen, in layout-viewport CSS pixels — the coordinate
     * space of clientX/clientY and of `position: fixed`. Identical to the layout viewport at page
     * scale 1; under a pinch-zoomed page it is the smaller, offset visual viewport.
     */
    function visibleBox() {
        const vv = window.visualViewport;
        if (vv) {
            return { left: vv.offsetLeft, top: vv.offsetTop, width: vv.width, height: vv.height };
        }

        return { left: 0, top: 0, width: window.innerWidth, height: window.innerHeight };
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

        // ---- Long-press magnifier lens (~8x) on the wall photo.
        // A stationary press-and-hold (touch or mouse) after LENS_HOLD_MS pops a circular
        // lens ABOVE the finger/cursor that magnifies the wall image at the press point. It
        // follows the press while held and is removed on release, on a move past the slop
        // BEFORE it appears, on a second finger, or on scroll/wheel/pinch. Only arms over a
        // `.photo-editor img.wall-photo`, or the photo of a full-screen stage that is looked at
        // (data-lens, StageOverlay.razor), and never on an interactive target (a hold), so the
        // editor's own hold drag/tap is untouched. getBoundingClientRect() on the image
        // already folds in the current zoom/crop/scroll; only a stage drawn a quarter turn round
        // (model.quarterTurned) needs more: photoShare() and placeLens() read it the viewer's way up.
        const LENS_HOLD_MS = 450;
        const LENS_SLOP = 8;
        const LENS_SIZE = 140;
        const LENS_MAG_DEFAULT = 2;
        const LENS_MAG_MIN = 1;
        const LENS_MAG_MAX = 16;
        // The selector value is a user-facing "dial" number; the effective magnification actually
        // applied to the image is a quarter of it (the lens already enlarges somewhat on its own).
        const LENS_MAG_SCALE = 0.25;
        let lensTimer = 0;
        let lensEl = null;
        let lensImg = null;
        let lensOverlay = null;
        let lensActive = false;

        function lensPhoto() {
            return el.querySelector('.photo-editor img.wall-photo, .bw-stage-world[data-lens] img.wall-photo');
        }

        // The boulder-detail photo-editor carries `data-lens-overlay`; the wall view's does not. Only
        // there do we bake the marked-hold SVG into the lens, so everywhere else the lens stays
        // photo-only exactly as before. Returns the live overlay to clone, or null.
        function lensOverlaySource() {
            if (!lensImg) {
                return null;
            }

            const editor = lensImg.closest('[data-lens-overlay]');
            if (!editor) {
                return null;
            }

            return (lensImg.closest('.bw-compare-layer') || editor).querySelector('svg.hold-overlay');
        }

        // Clone the live overlay into the lens as a child layer. It is sized to the MAGNIFIED photo
        // (not the lens) and offset to the same origin as the background-image in updateLens, so its
        // 0-100 viewBox (preserveAspectRatio="none") maps onto the exact pixels the photo occupies —
        // each hold outline sits over its hold. Cloning fresh picks up current colours / info bubbles.
        function attachLensOverlay() {
            detachLensOverlay();
            if (!lensEl) {
                return;
            }

            const svg = lensOverlaySource();
            if (!svg) {
                return;
            }

            const clone = svg.cloneNode(true);
            clone.style.position = 'absolute';
            clone.style.left = '0';
            clone.style.top = '0';
            clone.style.pointerEvents = 'none';
            lensEl.appendChild(clone);
            lensOverlay = clone;
        }

        function detachLensOverlay() {
            if (lensOverlay && lensOverlay.parentNode) {
                lensOverlay.parentNode.removeChild(lensOverlay);
            }

            lensOverlay = null;
        }

        // The current magnification, read live from the client pref each time the lens updates so a
        // change on the Profile page takes effect without a reload. Defensive: any missing pref /
        // NaN / out-of-range value falls back to the default.
        function lensMag() {
            try {
                if (window.bwPrefs && typeof window.bwPrefs.getZoomLensMag === 'function') {
                    const m = window.bwPrefs.getZoomLensMag();
                    if (typeof m === 'number' && m >= LENS_MAG_MIN && m <= LENS_MAG_MAX) {
                        return m;
                    }
                }
            } catch (_) { /* fall through to default */ }
            return LENS_MAG_DEFAULT;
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

            lensImg = img;
            lensTimer = setTimeout(function () {
                lensTimer = 0;
                showLens(clientX, clientY);
            }, LENS_HOLD_MS);
        }

        function showLens(clientX, clientY) {
            if (!lensImg) {
                return;
            }

            if (!lensEl) {
                lensEl = document.createElement('div');
                lensEl.className = 'bw-zoom-lens';
                lensEl.style.cssText = 'position:fixed; z-index:2000; width:' + LENS_SIZE +
                    'px; height:' + LENS_SIZE + 'px; border-radius:50%; border:3px solid ' +
                    'rgba(255,255,255,0.9); box-shadow:0 6px 24px rgba(0,0,0,0.45); overflow:hidden; ' +
                    'background-repeat:no-repeat; background-color:#000; pointer-events:none; display:none;';
                document.body.appendChild(lensEl);
            }

            lensEl.style.backgroundImage = 'url("' + (lensImg.currentSrc || lensImg.src) + '")';
            lensEl.style.display = 'block';
            lensActive = true;
            attachLensOverlay();
            updateLens(clientX, clientY);
            // The 3D scan is the current wall: never behind the comparison's second photo.
            if (window.bwScanLens && !lensImg.closest('.bw-compare-layer')) {
                window.bwScanLens.open(lensEl, lensImg, LENS_SIZE, lensPoint(clientX, clientY));
            }
        }

        /** Whether the photo is drawn a quarter turn clockwise: the full-screen stage on an upright phone. */
        function quarterTurned() {
            return !!(model.quarterTurned && model.quarterTurned());
        }

        /** A screen point as the viewer sees it, who holds the phone sideways while the stage is turned. */
        function asViewed(x, y) {
            return quarterTurned() ? { x: y, y: -x } : { x: x, y: y };
        }

        /** Where on the photo (shares of its width and height) a screen point lies; `r` is the photo's screen box. */
        function photoShare(clientX, clientY, r) {
            const across = clamp((clientX - r.left) / r.width, 0, 1);
            const down = clamp((clientY - r.top) / r.height, 0, 1);
            return quarterTurned() ? { fx: down, fy: 1 - across } : { fx: across, fy: down };
        }

        // The press as scan-lens-hook.js takes it: where on the photo, how wide the magnified photo is, and the
        // finger as the viewer sees it, so the 3D picture tilts the way the finger goes.
        function lensPoint(clientX, clientY) {
            const r = lensImg.getBoundingClientRect();
            const M = lensMag() * LENS_MAG_SCALE;
            const share = photoShare(clientX, clientY, r);
            const finger = asViewed(clientX, clientY);
            return {
                fx: share.fx,
                fy: share.fy,
                photoWidth: (lensImg.naturalWidth > 0 ? lensImg.naturalWidth : (quarterTurned() ? r.height : r.width)) * M,
                x: finger.x,
                y: finger.y,
            };
        }

        // A move while the magnifier is up: it tilts the 3D picture when that shows, else the magnifier follows.
        function moveLens(clientX, clientY) {
            if (!window.bwScanLens || !lensImg || !window.bwScanLens.move(lensPoint(clientX, clientY))) {
                updateLens(clientX, clientY);
            }
        }

        function updateLens(clientX, clientY) {
            if (!lensActive || !lensEl || !lensImg) {
                return;
            }

            const r = lensImg.getBoundingClientRect();
            if (!(r.width > 0 && r.height > 0)) {
                return;
            }

            // Fraction of the (currently rendered) image under the press, from the live rect so the
            // lens still centres on the finger/cursor at any viewport zoom.
            const share = photoShare(clientX, clientY, r);

            // Magnify M× the image's ORIGINAL resolution, independent of the viewport's current
            // --zoom, so the effective magnification never compounds with it. Fall back to the
            // on-screen rect only when the natural size is unavailable.
            const M = lensMag() * LENS_MAG_SCALE;
            const turned = quarterTurned();
            const bgW = (lensImg.naturalWidth > 0 ? lensImg.naturalWidth : (turned ? r.height : r.width)) * M;
            const bgH = (lensImg.naturalHeight > 0 ? lensImg.naturalHeight : (turned ? r.width : r.height)) * M;
            const offX = LENS_SIZE / 2 - share.fx * bgW;
            const offY = LENS_SIZE / 2 - share.fy * bgH;
            lensEl.style.backgroundSize = bgW + 'px ' + bgH + 'px';
            lensEl.style.backgroundPosition = offX + 'px ' + offY + 'px';

            // The overlay shares the photo's magnified size and origin, so its holds stay pinned to
            // the magnified photo at any touch point (boulder detail only; null everywhere else).
            if (lensOverlay) {
                lensOverlay.style.width = bgW + 'px';
                lensOverlay.style.height = bgH + 'px';
                lensOverlay.style.left = offX + 'px';
                lensOverlay.style.top = offY + 'px';
            }

            placeLens(clientX, clientY);
        }

        // Above the finger where there is room; else beside it, on the side with more room (a phone held sideways is
        // low, and below the finger is the hand); below only on a screen too narrow for that. Same rule as the iPhone app.
        // Kept inside the VISUAL viewport, not window.innerWidth/innerHeight: the user may have pinch-zoomed the page
        // itself, and then the two differ. All of it the viewer's way up (asViewed), and turned back at the end.
        function placeLens(clientX, clientY) {
            const GAP = 24, MARGIN = 4, half = LENS_SIZE / 2;
            const view = visibleBox();
            const turned = quarterTurned();
            const finger = asViewed(clientX, clientY);
            const from = asViewed(turned ? view.left + view.width : view.left, view.top);
            const left = from.x + MARGIN, right = from.x + (turned ? view.height : view.width) - MARGIN;
            const top = from.y + MARGIN, bottom = from.y + (turned ? view.width : view.height) - MARGIN;
            let x = clamp(finger.x, left + half, right - half);
            let y = finger.y - GAP - half;
            if (y - half < top) {
                const toTheLeft = finger.x - left >= right - finger.x;
                if ((toTheLeft ? finger.x - left : right - finger.x) >= GAP + LENS_SIZE) {
                    x = toTheLeft ? finger.x - GAP - half : finger.x + GAP + half;
                    y = clamp(finger.y, top + half, bottom - half);
                } else {
                    y = finger.y + GAP + half;
                }
            }

            const centre = turned ? { x: -y, y: x } : { x: x, y: y };
            lensEl.style.left = (centre.x - half) + 'px';
            lensEl.style.top = (centre.y - half) + 'px';
            lensEl.style.transform = turned ? 'rotate(90deg)' : '';
        }

        function cancelLens() {
            if (lensTimer) {
                clearTimeout(lensTimer);
                lensTimer = 0;
            }

            detachLensOverlay();
            if (lensActive && window.bwScanLens) {
                window.bwScanLens.close();
            }

            if (lensActive && lensEl) {
                lensEl.style.display = 'none';
            }

            lensActive = false;
            lensImg = null;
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

            if (lensActive) {
                moveLens(e.clientX, e.clientY);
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
            if (lensActive && e.touches.length === 1) {
                e.preventDefault();
                moveLens(e.touches[0].clientX, e.touches[0].clientY);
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
            const wasLens = lensActive;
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

