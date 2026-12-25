/*
 * bwViewport — the single viewport (pan/zoom) engine for the whole app.
 *
 * Design rule: **JS is the sole synchronous authority for the viewport transform.**
 * Every gesture writes the DOM immediately, in the same task as the event, and only
 * *afterwards* notifies Blazor on a trailing debounce, purely so the server can show
 * a zoom read-out. Blazor must never render the authoritative geometry: if Razor
 * emitted `style="width: N%"` a late server re-render would stomp what JS set and
 * the zoom anchor would visibly jump. Instead the content element's width comes from
 * CSS (`width: calc(var(--zoom, 1) * 100%)`) and JS owns the `--zoom` custom property.
 *
 * The model behind the gesture recogniser (viewport-gestures.js) is the scroll model: content grows via
 * width%, position via scrollLeft/scrollTop (wall photo / schematic / hold picker surfaces).
 */
window.bwViewport = (function () {
    'use strict';

    const clamp = window.bwGestures.clamp;
    const makeNotifier = window.bwGestures.makeNotifier;
    const isInteractiveTarget = window.bwGestures.isInteractiveTarget;
    const bindGestures = window.bwGestures.bind;

    // The content has `min-width: 100%`, so anything below 1.0 cannot shrink it —
    // a smaller floor would be a dead range. 1.0 *is* "fit".
    const SCROLL_ZOOM_MIN = 1.0;
    // 12x, raised from 6x so densely packed holds can actually be separated enough to tap
    // between them. Not unbounded: the responsive image ladder tops out around 4000px, so past
    // ~12x on a phone-width viewport you are magnifying JPEG artefacts, and the content layer
    // (width: calc(var(--zoom) * 100%)) starts costing real compositor memory.
    // NOTE: WallPhotoEditor.HandleScale clamps to the same ceiling — keep the two in step or the
    // editor's drag handles stop shrinking past the old cap.
    const SCROLL_ZOOM_MAX = 12.0;
    const DOUBLE_TAP_ZOOM = 2.5;
    /** How long a zoom rests before the marks take their size again. */
    const MARKS_AFTER_MS = 120;

    /**
     * Scroll model. `viewport` scrolls; its content element is widened by the
     * `--zoom` custom property (see the CSS `calc(var(--zoom, 1) * 100%)` rules).
     * The content element is resolved lazily because consumers swap it (photo vs map).
     */
    function scrollModel(viewport, dotnet) {
        let zoom = 1;
        // Room above the photo, px, only while zoomed in: its top edge can be pulled down to the middle of the view, so the
        // magnifier, which stands above the finger, shows a hold at the very top too. Not at fit, where the page scrolls.
        let headroom = 0;
        const send = makeNotifier(dotnet, 'SetZoomFromJs', function () { return [zoom]; });
        let markTimer = 0;
        // The new wall editor sizes its marks and handles in css from --mark-zoom, so its server has nothing to do after
        // a zoom. Written once the gesture rests, not per frame: with 800 holds that doubled the time of every frame.
        // The attribute is asked for each time: the same element shows the wall before and after editing.
        const inBrowser = function () { return viewport.hasAttribute('data-zoom-in-browser'); };
        // The zoom each side heard last: whoever takes over when the wall is opened for editing, or closed, may be behind.
        const told = { css: 1, server: 1 };
        const notify = function () {
            told[inBrowser() ? 'css' : 'server'] = zoom;
            if (!inBrowser()) {
                send();
                return;
            }

            clearTimeout(markTimer);
            markTimer = setTimeout(function () {
                const el = viewport.firstElementChild;
                if (el) {
                    el.style.setProperty('--mark-zoom', zoom);
                }
            }, MARKS_AFTER_MS);
        };

        // A re-render can swap the content element (photo <-> map). A fresh element
        // starts at `--zoom: 1`, so adopt that as the truth rather than scaling from
        // a stale JS value.
        function syncContent() {
            const el = viewport.firstElementChild;
            if (el && el._bwZoom !== zoom) {
                zoom = 1;
                headroom = 0;
                el._bwZoom = 1;
                el.style.setProperty('--zoom', 1);
            }

            return el;
        }

        // At fit (zoom 1) the viewport must NOT trap a drag/wheel — it has nothing to
        // scroll, so the gesture belongs to the page. Only once zoomed in does it own
        // the gesture. `touch-action: pan-y` lets a one-finger drag scroll the page
        // through the viewport; `none` hands every touch to our pan/zoom code.
        function isZoomed() {
            return zoom > SCROLL_ZOOM_MIN + 0.01;
        }

        function refreshTouchAction() {
            viewport.style.touchAction = isZoomed() ? 'none' : 'pan-y';
        }

        // The new wall editor (wall-editor-phone.css, wall-editor-wide.css): the box is what the screen has left, whatever the
        // photo's shape.
        const fillsSpace = function () {
            return !!viewport.closest('.wall-phone');
        };

        // There a photo narrower than the box stands in its middle: css gives it the room at its left.
        const besides = function () {
            return fillsSpace() && viewport.firstElementChild ? viewport.firstElementChild.offsetLeft : 0;
        };

        // Only where the magnifier is (viewport-gestures.js), so not in the hold picker. And only where the box keeps its
        // height: one that is as tall as its photo would grow with the room, and the room would stand open. Such a box gets
        // it once it is as tall as it may be.
        function makeHeadroom(el) {
            headroom = 0;
            el.style.marginTop = '';
            el.style.marginBottom = '';
            const spare = fillsSpace() ? viewport.clientHeight - el.offsetHeight : 0;
            if (spare > 1) {
                // Lower than its box: in the middle of it.
                headroom = Math.round(spare / 2);
                el.style.marginTop = headroom + 'px';
                return;
            }

            if (!isZoomed() || !viewport.querySelector('.photo-editor img.wall-photo')) {
                return;
            }

            const height = viewport.clientHeight;
            const room = Math.round(height / 2);
            el.style.marginTop = room + 'px';
            if (viewport.clientHeight === height) {
                headroom = room;
            } else {
                el.style.marginTop = '';
            }
        }

        function applyZoom(z) {
            zoom = z;
            const el = viewport.firstElementChild;
            if (el) {
                el._bwZoom = z;
                el.style.setProperty('--zoom', z);
                if (fillsSpace()) {
                    // Room beside the photo (wall-editor-face.css). Before the layout is asked for, which else ran twice.
                    viewport.style.setProperty('--room-zoom', isZoomed() ? z : 0);
                }

                makeHeadroom(el);
            }

            refreshTouchAction();

            // Lets CSS reveal detail (the heat map's per-hold counts) once zoomed in far enough.
            viewport.setAttribute('data-bw-zoomed', z >= DOUBLE_TAP_ZOOM ? 'true' : 'false');

            // Force a layout flush so the browser knows the NEW content width before
            // we write scrollLeft/scrollTop. Without this it clamps the scroll offset
            // against the old width and the zoom anchor is destroyed.
            void viewport.scrollWidth;

            // The content layer just changed width, so the photo inside it is now displayed at a
            // different pixel size. Ask for a sharper rendition if zooming in has outgrown the one
            // on screen — debounced to one measurement per frame, and never a downgrade, so this
            // cannot churn mid-gesture. Purely additive: the transform above is already committed.
            if (window.bwImageRes) {
                window.bwImageRes.refresh(viewport, zoom);
            }
        }

        refreshTouchAction();

        return {
            getZoom: function () { return zoom; },
            // After a render: tells the side now in charge of the marks the zoom, if the other one was told last.
            catchUp: function () {
                if (told[inBrowser() ? 'css' : 'server'] !== zoom) {
                    notify();
                }
            },
            headroom: function () {
                syncContent();
                return headroom;
            },
            // Drop straight back to fit and re-assert touch-action. Used by the orientation
            // coordinator: a viewport left zoomed carries `touch-action: none`, and nothing
            // re-ran refreshTouchAction on a rotation — so after turning the phone the photo
            // swallowed every touch with no way to scroll or navigate out of it.
            resetToFit: function () {
                syncContent();
                applyZoom(SCROLL_ZOOM_MIN);
                viewport.scrollLeft = 0;
                viewport.scrollTop = 0;
                notify();
            },
            refreshTouch: refreshTouchAction,
            // Whether the viewport consumes pan/scroll gestures. At fit it does not, so
            // the page scrolls normally instead of the drag being swallowed.
            // In the new wall editor a card can cover a part of the whole photo too, which is then moved from under it.
            capturesPan: function () { return isZoomed() || (fillsSpace() && viewport.scrollWidth > viewport.clientWidth + 1); },
            canPanFrom: function (target) {
                // `data-pan-mode="true"` = explicit pan mode: drag from anywhere,
                // including on top of holds (their taps are ignored while it is on).
                return viewport.dataset.panMode === 'true' || !isInteractiveTarget(target);
            },
            panBy: function (dx, dy) {
                viewport.scrollLeft -= dx;
                viewport.scrollTop -= dy;
            },
            zoomBy: function (factor, cx, cy, panDx, panDy) {
                this.zoomTo(zoom * factor, cx, cy, panDx, panDy);
            },
            zoomTo: function (target, cx, cy, panDx, panDy) {
                syncContent();
                const next = clamp(target, SCROLL_ZOOM_MIN, SCROLL_ZOOM_MAX);
                const rect = viewport.getBoundingClientRect();
                const ax = cx == null ? rect.width / 2 : cx - rect.left;
                const ay = cy == null ? rect.height / 2 : cy - rect.top;
                const contentX = (viewport.scrollLeft - besides() + ax) / zoom;
                const top = viewport.scrollTop - headroom; // below 0: the photo is pulled down
                const contentY = (top + ay) / zoom;

                applyZoom(next);

                // The anchored content point ends up at (ax, ay) shifted by the pan.
                viewport.scrollLeft = besides() + (contentX * next) - (ax + (panDx || 0));
                // Zooming alone never opens the room above the photo; only the fingers' own way down does.
                const wanted = (contentY * next) - (ay + (panDy || 0));
                viewport.scrollTop = headroom + Math.max(wanted, Math.min(0, top) - Math.max(0, panDy || 0));
                notify();
            },
            toggleDoubleTapZoom: function (cx, cy) {
                this.zoomTo(zoom > SCROLL_ZOOM_MIN + 0.01 ? SCROLL_ZOOM_MIN : DOUBLE_TAP_ZOOM, cx, cy, 0, 0);
            },
            // Pan/zoom so a normalized content point (xNorm, yNorm in 0..1) sits at the
            // viewport centre. Used by the big-wall overlap stepper to auto-focus the current
            // hold pair. scrollWidth/scrollHeight are read AFTER applyZoom flushes layout, so
            // they reflect the widened content and the anchor lands correctly.
            centerOn: function (xNorm, yNorm, targetZoom) {
                syncContent();
                if (targetZoom != null) {
                    applyZoom(clamp(targetZoom, SCROLL_ZOOM_MIN, SCROLL_ZOOM_MAX));
                }

                const beside = besides();
                const sw = fillsSpace() ? viewport.firstElementChild.offsetWidth : viewport.scrollWidth;
                const sh = viewport.scrollHeight - headroom;
                viewport.scrollLeft = clamp(beside + xNorm * sw - viewport.clientWidth / 2, 0, beside + sw);
                viewport.scrollTop = headroom + clamp(yNorm * sh - viewport.clientHeight / 2, 0, sh);
                notify();
            },
        };
    }

    function modelOf(viewport) {
        return viewport ? viewport._bwModel : null;
    }

    // Every viewport node attachSwipe has bound, so detachSwipe can also unbind nodes that a
    // re-render has already replaced. Small and bounded — one entry per live panel viewer, cleared
    // on detach — and the page has at most a couple of those.
    const bwSwipeBound = [];

    // Every viewport fitBox has ever sized, so a later relayout() can re-run it with the SAME
    // arguments instead of the caller having to remember them. fitBox writes an inline
    // aspect-ratio / --fit-aspect / --crop-scale that is only correct for the box size it
    // measured; a rotation changes that size and nothing re-ran it, leaving the photo pinned to
    // a stale shape. Entries are pruned on every pass (a detached node is dropped), so this
    // stays one entry per live photo surface.
    const fitRegistry = [];

    function registerFit(viewport, pinAspect, frame) {
        for (let i = 0; i < fitRegistry.length; i++) {
            if (fitRegistry[i].el === viewport) {
                fitRegistry[i].pinAspect = pinAspect;
                fitRegistry[i].frame = frame;
                return;
            }
        }

        fitRegistry.push({ el: viewport, pinAspect: pinAspect, frame: frame });
    }

    return {
        /** Attaches the scroll model. Safe to call repeatedly. */
        setupScroll: function (viewport, dotnetHelper) {
            // A stale ElementReference — the element was replaced by a re-render or a reconnect
            // before this interop call ran — marshals to JS as an object with no live `.style`.
            // Reading `.style` on it (see refreshTouchAction) throws a JSException that Blazor
            // reports as an *unhandled circuit error* and tears the whole circuit down, which the
            // user sees as "something went wrong — Reload". If it is not a live element there is
            // nothing to attach to, so bail quietly.
            if (!viewport || !viewport.style) {
                return;
            }

            if (viewport._bwModel) {
                viewport._bwModel.catchUp();
                return;
            }

            const model = scrollModel(viewport, dotnetHelper);
            viewport._bwModel = model;
            bindGestures(viewport, model);
        },

        /**
         * Pins a scroll-model viewport's height to its image's aspect ratio, so the box is sized
         * to the fit image (no dead band) and — crucially — stays that height while zooming, with
         * the widened content scrolling inside it instead of growing the card. The `--zoom` width
         * only ever changes the content, never this box, once the aspect ratio is fixed here.
         *
         * Also publishes the aspect as a numeric `--fit-aspect` custom property on the box, which
         * the fullscreen/desktop layout uses to contain the view within the window: CSS caps the
         * width at `availableHeight * var(--fit-aspect)` so a tall image narrows instead of
         * overflowing (see the `.bw-fullscreen` rules). `--fit-aspect` is enough on its own — pass
         * `pinAspect === false` (the wall editor) to publish it WITHOUT also writing an inline
         * `aspect-ratio`, so the box keeps its flex-driven height in mobile/narrow mode and only
         * the fullscreen CSS opts it into aspect sizing.
         *
         * Optional `frame` = [minX, minY, maxX, maxY] in the image's normalized 0..1 space frames the
         * view to that sub-region (the actual wall) instead of the whole photo. It is a pure crop of
         * the SHARED content layer — the box aspect becomes the region's *pixel* aspect
         * ((frameW*naturalW)/(frameH*naturalH)), the content is widened by `--crop-scale = 1/frameW`
         * (composing with `--zoom` in the CSS width calc), and the viewport is scrolled so the region
         * fills the box. Because the img and the hold SVG are both inside that one content layer and
         * scale/scroll together, holds stay aligned and the SVG viewBox never has to change. With no
         * (or a degenerate) frame it clears the crop and behaves exactly as before.
         */
        fitBox: function (viewport, pinAspect, frame) {
            // Guard a stale/non-element reference the same way setupScroll does.
            if (!viewport || typeof viewport.querySelector !== 'function') {
                return;
            }

            const img = viewport.querySelector('img');
            if (!img) {
                return;
            }

            // Remember the call so relayout() (orientation.js) can replay it verbatim after a
            // rotation, rather than duplicating any of the sizing logic below.
            registerFit(viewport, pinAspect, frame);

            const pin = pinAspect !== false;

            // A frame is used only when it is a real, non-degenerate sub-rectangle.
            let fx0, fy0, fw, fh;
            const framed = Array.isArray(frame) && frame.length === 4 &&
                (fx0 = frame[0], fy0 = frame[1], fw = frame[2] - frame[0], fh = frame[3] - frame[1],
                    fw > 0.001 && fh > 0.001);

            const apply = function () {
                if (!(img.naturalWidth > 0 && img.naturalHeight > 0)) {
                    return;
                }

                if (framed) {
                    const aspect = (fw * img.naturalWidth) / (fh * img.naturalHeight);
                    viewport.style.setProperty('--fit-aspect', aspect);
                    viewport.style.setProperty('--crop-scale', 1 / fw);
                    if (pin) {
                        viewport.style.aspectRatio = String(aspect);
                    }

                    // Read the widened scroll size AFTER the crop scale/aspect land, then scroll so the
                    // region sits centred (which, with the box at the region's aspect, is also flush).
                    void viewport.scrollWidth;
                    const sw = viewport.scrollWidth;
                    const model = modelOf(viewport);
                    const above = model ? model.headroom() : 0;
                    const sh = viewport.scrollHeight - above;
                    viewport.scrollLeft = clamp((fx0 + fw / 2) * sw - viewport.clientWidth / 2, 0, sw);
                    viewport.scrollTop = above + clamp((fy0 + fh / 2) * sh - viewport.clientHeight / 2, 0, sh);
                    return;
                }

                // No frame: the whole photo, exactly as before. Clear any crop a prior state set.
                viewport.style.removeProperty('--crop-scale');
                viewport.style.setProperty('--fit-aspect', img.naturalWidth / img.naturalHeight);
                if (pin) {
                    viewport.style.aspectRatio = img.naturalWidth + ' / ' + img.naturalHeight;
                }
            };

            // The box has its final size here, which is the first moment the displayed pixel size of
            // the photo is known — so this is where "what does landing on this wall actually need?"
            // gets answered, before any zoom happens.
            const measure = function () {
                apply();
                if (window.bwImageRes) {
                    // This runs the moment the box has its fit size, before any zoom — so this is fit
                    // (zoom 1), the conservative cap. A large/retina display therefore lands on 1920
                    // here instead of the multi-megabyte original, and zooming in unlocks more.
                    window.bwImageRes.refresh(viewport, 1);
                }
            };

            if (img.complete) {
                measure();
            } else {
                img.addEventListener('load', measure, { once: true });
            }
        },

        /**
         * Re-fits every live photo viewport after the window geometry changed (rotation, a
         * resize, the iOS URL bar collapsing). Called ONLY by orientation.js, which owns the
         * debouncing — see that file for why this must not run per resize event.
         *
         * Three things, in order, per surface:
         *   1. drop back to fit, so a photo left zoomed cannot keep `touch-action: none` and
         *      swallow every touch in the new orientation;
         *   2. re-assert touch-action explicitly (cheap, and correct even if 1 was a no-op);
         *   3. re-run fitBox with its original arguments, so the inline aspect-ratio /
         *      --fit-aspect / --crop-scale are measured against the NEW box size.
         *
         * `resetZoom === false` keeps the current zoom (a height-only change — the iOS URL bar
         * collapsing — is not a reason to throw the user's zoom away) and only re-asserts
         * touch-action, which is the half that actually unblocks input.
         *
         * Detached nodes are pruned as we go, which is the registry's only cleanup path.
         */
        relayout: function (resetZoom) {
            for (let i = fitRegistry.length - 1; i >= 0; i--) {
                const entry = fitRegistry[i];
                const el = entry.el;
                if (!el || !el.isConnected) {
                    fitRegistry.splice(i, 1);
                    continue;
                }

                const m = modelOf(el);
                if (m && resetZoom !== false && m.resetToFit) {
                    m.resetToFit();
                } else if (m && m.refreshTouch) {
                    m.refreshTouch();
                }

                this.fitBox(el, entry.pinAspect, entry.frame);
            }
        },

        // ---- C#-callable entry points. Buttons must go through these so every
        // zoom path is anchored the same way (viewport centre) instead of the
        // top-left corner you get from mutating a C# field.
        zoomBy: function (viewport, factor) {
            const m = modelOf(viewport);
            if (m) {
                m.zoomBy(factor, null, null, 0, 0);
            }
        },
        zoomTo: function (viewport, zoom) {
            const m = modelOf(viewport);
            if (m && m.zoomTo) {
                m.zoomTo(zoom, null, null, 0, 0);
            }
        },
        centerOn: function (viewport, xNorm, yNorm, zoom) {
            const m = modelOf(viewport);
            if (!m || !m.centerOn) {
                return;
            }

            // scrollHeight is only meaningful once the image has laid out; if it hasn't
            // loaded yet, re-run the centring on load so the anchor is correct either way.
            const img = viewport.querySelector('img');
            if (img && !img.complete) {
                img.addEventListener('load', function () { m.centerOn(xNorm, yNorm, zoom); }, { once: true });
            }

            m.centerOn(xNorm, yNorm, zoom);
        },
        // ---- Big-wall overlap stepper: suppress the browser's own scrolling on the
        // navigation keys the Blazor @onkeydown handler already drives (←/→ step, etc.)
        // WITHOUT swallowing Cmd/Ctrl/Alt shortcuts or character keys. Two listeners live
        // on the same root element: this one only preventDefaults the scroll, Blazor still
        // runs the step logic. Attach in OnAfterRenderAsync, release on dispose.
        trapStepperKeys: function (el) {
            if (!el || !el.addEventListener || el._bwStepperTrap) {
                return;
            }

            // Keys whose default action scrolls the page. Space is both ' ' and the legacy
            // 'Spacebar'; nav/paging keys round it out.
            const scrollKeys = new Set([
                'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown',
                'PageUp', 'PageDown', 'Home', 'End', ' ', 'Spacebar',
            ]);
            const handler = function (e) {
                // Never touch modified chords (Cmd+F, Ctrl+Home, Alt+…) — those are the
                // user's / browser's, not ours.
                if (e.ctrlKey || e.metaKey || e.altKey) {
                    return;
                }

                if (scrollKeys.has(e.key)) {
                    e.preventDefault();
                }
            };
            el._bwStepperTrap = handler;
            el.addEventListener('keydown', handler);
        },
        releaseStepperKeys: function (el) {
            if (!el || !el._bwStepperTrap) {
                return;
            }

            el.removeEventListener('keydown', el._bwStepperTrap);
            el._bwStepperTrap = null;
        },

        // ---- Multi-panel viewer swipe: at (and only at) full zoom-out a decisive
        // HORIZONTAL gesture steps to the adjacent panel, gallery-style. Two input paths:
        //
        //   touch      : a one-finger swipe. The viewport already carries `touch-action: pan-y`
        //                at fit, so a sideways drag scrolls nothing and there is nothing to
        //                preventDefault; a vertical drag still scrolls the page.
        //   trackpad   : a two-finger horizontal slide arrives as wheel events with deltaX.
        //                Those DO scroll an ancestor (the wall carousel), so a clearly
        //                horizontal wheel at fit is preventDefault'ed — hence the non-passive
        //                listener — and accumulated until it passes a threshold. One continuous
        //                slide therefore advances at most one panel; the accumulator only
        //                re-arms after the wheel stream has been quiet (measured off the event
        //                timestamps, so no timers are involved).
        //
        // Above fit this does nothing at all: the gesture recogniser owns the pan exactly as
        // before. Whether a panel actually lies that way is decided on the .NET side
        // (OnSwipeNavigate -> the same GoToAsync the chevrons call), so a swipe into a dead
        // direction is simply ignored rather than falling through to the carousel.
        attachSwipe: function (viewport, dotnet) {
            if (!viewport || !viewport.addEventListener || viewport._bwSwipe) {
                return;
            }

            // Remember every node this call has ever bound, so detachSwipe can unbind a node that
            // has since been replaced by a re-render rather than only the one handed to it.
            if (!bwSwipeBound.includes(viewport)) {
                bwSwipeBound.push(viewport);
            }

            const THRESHOLD = 70;        // px of touch travel before a swipe counts
            // A flick is the shortcut for a deliberate quick sideways throw, not a licence to change
            // panel on a stray thumb. 35px at 0.5px/ms is roughly a 70ms nudge — comfortably inside
            // what a scroll or a mis-tap produces on a wall-mounted tablet, and a wrong panel change
            // costs a full photo swap to undo. Half the main threshold, at twice the speed, keeps the
            // gesture available while putting it clearly outside accidental travel.
            const FLICK_DISTANCE = 55;   // a short but fast swipe still counts...
            const FLICK_SPEED = 1.0;     // ...at this many px/ms
            const DOMINANCE = 1.6;       // one axis must beat the other by this factor
            const WHEEL_THRESHOLD = 90;  // accumulated horizontal wheel px before it counts
            const LINE_PX = 16;          // deltaMode 1 (lines) -> approximate pixels

            let startX = 0;
            let startY = 0;
            let startTime = 0;
            let armed = false;

            // "Fully zoomed out" == the scroll model's floor (1.0 is fit; it cannot go below).
            function notZoomed() {
                const m = viewport._bwModel;
                return !m || !m.getZoom || m.getZoom() <= 1.02;
            }

            // Whether a step in this direction would go anywhere. .NET publishes the answer onto the
            // viewport node on every render (see MultiPanelViewer.OnAfterRenderAsync); an absent
            // marker means "unknown", and unknown is treated as navigable so a missing hint can only
            // ever restore the old behaviour rather than disable the gesture.
            function canNavigate(dx) {
                const dir = dx < 0 ? 'right' : 'left';
                const attr = viewport.getAttribute('data-bw-swipe-' + dir);
                return attr !== 'false';
            }

            // dx < 0 means the content was dragged left, revealing the panel to the RIGHT.
            function navigate(dx) {
                try {
                    dotnet.invokeMethodAsync('OnSwipeNavigate', dx < 0 ? 'right' : 'left');
                } catch (_) { /* circuit gone */ }
            }

            function onStart(e) {
                armed = e.touches && e.touches.length === 1 && notZoomed();
                if (armed) {
                    startX = e.touches[0].clientX;
                    startY = e.touches[0].clientY;
                    startTime = e.timeStamp || Date.now();
                }
            }

            function onEnd(e) {
                if (!armed) {
                    return;
                }

                armed = false;
                if (!notZoomed()) {
                    return;
                }

                const t = e.changedTouches && e.changedTouches[0];
                if (!t) {
                    return;
                }

                const dx = t.clientX - startX;
                const dy = t.clientY - startY;
                const adx = Math.abs(dx);
                const ady = Math.abs(dy);

                // Horizontal only, and only when clearly dominant over any vertical travel, so
                // a diagonal or vertical drag stays a page scroll.
                if (adx <= ady * DOMINANCE) {
                    return;
                }

                const elapsed = Math.max(1, (e.timeStamp || Date.now()) - startTime);
                const decisive = adx >= THRESHOLD ||
                    (adx >= FLICK_DISTANCE && adx / elapsed >= FLICK_SPEED);
                if (decisive) {
                    navigate(dx);
                }
            }

            // The trackpad equivalent of the touch swipe, on the recogniser the carousel around
            // this viewport also uses (wheel-pager.js). It used to latch after one step and unlatch
            // only on a 200ms idle gap — but macOS keeps sending momentum for up to a second after
            // the fingers lift, so the tail swallowed the next flick and two quick flicks stepped
            // one panel. The shared recogniser tells a tail from a fresh push by its shape.
            const pager = window.bwWheelPager.create({
                stepPx: WHEEL_THRESHOLD,
                pageSize: () => viewport.clientWidth || LINE_PX,
                // ctrl/cmd + wheel is a pinch-zoom; above fit the gesture recogniser pans instead.
                // shift+wheel is the browser's own "scroll horizontally" modifier, and a tilt wheel
                // sends deltaX on a mouse with no second axis to give — neither is a panel swipe,
                // and swallowing them is what makes horizontal scrolling read as broken.
                accepts: (e) => !e.ctrlKey && !e.metaKey && !e.shiftKey && notZoomed(),
                // Only take over a gesture we can act on. At the first/last panel in this direction
                // there is nothing to step to, so cancelling would swallow the slide and do nothing
                // with it. Letting it through is what hands it to the carousel instead.
                canStep: (dir) => canNavigate(-dir),
                onStep: (dir) => navigate(-dir),
            });

            function onWheel(e) {
                pager.onWheel(e);
            }

            viewport._bwSwipe = { onStart: onStart, onEnd: onEnd, onWheel: onWheel };
            viewport.addEventListener('touchstart', onStart, { passive: true });
            viewport.addEventListener('touchend', onEnd, { passive: true });
            viewport.addEventListener('wheel', onWheel, { passive: false });
        },
        /**
         * One round-trip that (re)establishes everything a multi-panel viewport needs for the
         * current render: the pan/zoom model, the swipe listeners, and the "is there a panel that
         * way" hints the wheel handler consults before it takes a gesture over.
         *
         * The two setup calls have to re-run on every render anyway — a node replaced by a
         * re-render or a reconnect would otherwise come back inert — so folding them together is
         * what keeps that from costing two interop calls a render instead of one. Both halves stay
         * idempotent in JS, so a repeat call on an already-bound node does nothing.
         */
        setupPanelViewport: function (viewport, dotnet, canLeft, canRight) {
            if (!viewport || !viewport.setAttribute) {
                return;
            }

            this.setupScroll(viewport, null);
            this.fitNextPanel(viewport);
            if (dotnet) {
                this.attachSwipe(viewport, dotnet);
            }

            viewport.setAttribute('data-bw-swipe-left', canLeft ? 'true' : 'false');
            viewport.setAttribute('data-bw-swipe-right', canRight ? 'true' : 'false');
        },

        /**
         * Another panel's photo starts at fit: its element is reused, so the zoom of the one before would carry over. Done
         * here as soon as the photo changes, not by a call from the server: on a slow connection that came seconds later
         * and threw away a zoom somebody had made on the new photo meanwhile. data-bw-panel-place is the panel's
         * place on the wall, so a panel photographed anew keeps the zoom. Fit shows the whole photo because this viewer
         * calls fitBox without a frame; a framed photo is wider than its box at fit and would have to be centred.
         */
        fitNextPanel: function (viewport) {
            if (viewport._bwPanelWatch) {
                return;
            }

            let shown = viewport.dataset.bwPanelPlace;
            viewport._bwPanelWatch = new MutationObserver(function () {
                const m = modelOf(viewport);
                if (m && viewport.dataset.bwPanelPlace !== shown) {
                    shown = viewport.dataset.bwPanelPlace;
                    m.resetToFit();
                }
            });
            viewport._bwPanelWatch.observe(viewport, { attributes: true, attributeFilter: ['data-bw-panel-place'] });
        },

        detachSwipe: function (viewport) {
            // Unbind the node asked for AND any earlier node this page bound and then discarded: a
            // re-render can replace the viewport element, and unbinding only the current ref left
            // the old node holding listeners (and, through them, a DotNetObjectReference) alive.
            const targets = bwSwipeBound.slice();
            if (viewport && targets.indexOf(viewport) === -1) {
                targets.push(viewport);
            }

            bwSwipeBound.length = 0;

            targets.forEach(function (node) {
                const s = node && node._bwSwipe;
                if (!s) {
                    return;
                }

                node.removeEventListener('touchstart', s.onStart);
                node.removeEventListener('touchend', s.onEnd);
                node.removeEventListener('wheel', s.onWheel);
                node._bwSwipe = null;
            });
        },

        /**
         * Warms the browser cache for an image and resolves once it is decodable (or has
         * failed). The multi-panel viewer awaits this before swapping panel, so the new
         * photo and its hold overlay land in the SAME render instead of the overlay
         * trailing the image. Resolves on error too, so a missing panel photo can never
         * wedge navigation.
         *
         * A STALLED request is the case `error` does not cover: a captive portal or a
         * half-open connection leaves the request pending with no event ever firing, and
         * the caller's `_swapping` latch would hold every chevron and swipe until Blazor's
         * own ~1-minute interop timeout expired. So the promise also resolves on a timeout
         * (default 4s) and the viewer simply shows the panel with a cold image — a photo
         * that pops in a frame late is a far better outcome than a viewer that ignores
         * input for a minute.
         */
        preloadImage: function (url, timeoutMs) {
            return new Promise(function (resolve) {
                if (!url) {
                    resolve(false);
                    return;
                }

                let settled = false;
                function finish(ok) {
                    if (settled) {
                        return;
                    }
                    settled = true;
                    clearTimeout(timer);
                    resolve(ok);
                }

                const timer = setTimeout(function () { finish(false); },
                    typeof timeoutMs === 'number' && timeoutMs > 0 ? timeoutMs : 4000);

                const img = new Image();
                img.onload = function () { finish(true); };
                img.onerror = function () { finish(false); };
                img.src = url;
                if (img.complete) {
                    finish(true);
                }
            });
        },

        /** Page-wide: stop the browser's own zoom outside our viewports. */
        blockPageZoom: function () {
            if (window._bwPageZoomBlocked) {
                return;
            }

            window._bwPageZoomBlocked = true;
            window.addEventListener('wheel', function (e) {
                if (e.ctrlKey || e.metaKey) {
                    e.preventDefault();
                }
            }, { passive: false });

            ['gesturestart', 'gesturechange', 'gestureend'].forEach(function (ev) {
                window.addEventListener(ev, function (e) { e.preventDefault(); }, { passive: false });
            });
        },
    };
})();
