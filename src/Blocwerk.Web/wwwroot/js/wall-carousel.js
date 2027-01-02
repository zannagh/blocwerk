window.wallCarousel = {
    // A stylesheet may lay the pages side by side in a wide window (display: grid on the track, a gym's page). All of them
    // are on screen then: nothing scrolls sideways, none is inert, and no page is "the current one" by its offset.
    beside(el) {
        return !!el && getComputedStyle(el).display === 'grid';
    },
    // First landing: jump straight to the target page with no animation, before the carousel is
    // revealed, so the very first frame the user sees is already the target page (no visible swipe
    // from page 1).
    //
    // Returns a promise that resolves only once the offset is actually applied, so the caller keeps
    // the carousel hidden (.carousel-pending) until then.
    //
    // Two things must be true for this to land exactly on `idx`:
    //   1. The container must be laid out and the flex track wide enough to hold page `idx`. We wait
    //      for that — however many frames it takes, up to a generous cap — rather than giving up
    //      after a fixed handful and positioning against a half-built track.
    //   2. The positioning must be INSTANT, or `scroll-snap-type: x mandatory` snaps to whatever near
    //      page an animation has reached. The stylesheet deliberately sets no scroll-behavior, and we
    //      pin it to `auto` inline anyway so a future rule can't reintroduce the animation here.
    initPage(el, idx) {
        if (!el) {
            return Promise.resolve();
        }
        // Shown before this call arrived, and somebody has turned it since: it stays where they are (seedPage). One that
        // is hidden again (an enhanced navigation kept the element) is a page to land anew.
        if (el._bwHand && !el.classList.contains('carousel-pending')) {
            return Promise.resolve();
        }
        el._bwHand = false;
        if (el._bwCarousel) {
            el._bwCarousel.page = idx;
        }
        if (this.beside(el)) {
            this.markActive(el, idx);
            el.classList.remove('carousel-pending');
            if (window.bwCarouselNav) {
                window.bwCarouselNav.landed(el);
            }
            return Promise.resolve();
        }
        return new Promise((resolve) => {
            const prevBehavior = el.style.scrollBehavior;
            el.style.scrollBehavior = 'auto';
            const done = () => {
                el.style.scrollBehavior = prevBehavior;
                this.markActive(el, el._bwHand ? this.currentPage(el) : idx);
                // Reveal here, the moment the offset holds, instead of waiting for .NET's re-render
                // after three more interop round-trips: that wait was the visible blank page.
                el.classList.remove('carousel-pending');
                if (window.bwCarouselNav) {
                    window.bwCarouselNav.landed(el);
                }
                resolve();
            };
            // ~4s at 60fps. Only a container that never gets laid out reaches this, and then the
            // carousel is revealed wherever it is rather than staying hidden forever.
            const maxFrames = 240;
            let frames = 0;
            const laidOut = () => el.clientWidth > 0 && el.scrollWidth >= (idx + 1) * el.clientWidth - 1;
            // Assign, then confirm next frame that the offset actually stuck: a late reflow can move
            // the track after we wrote scrollLeft, and revealing then would show the wrong page.
            const position = () => {
                if (el._bwHand) {
                    done();
                    return;
                }
                const target = this.targetOffset(el, idx);
                el.scrollLeft = target;
                requestAnimationFrame(() => {
                    frames++;
                    const settled = Math.abs(el.scrollLeft - this.targetOffset(el, idx)) <= 2;
                    if (settled || frames >= maxFrames) {
                        done();
                        return;
                    }
                    position();
                });
            };
            const settle = () => {
                frames++;
                if (laidOut()) {
                    position();
                    return;
                }
                if (frames >= maxFrames) {
                    done();
                    return;
                }
                requestAnimationFrame(settle);
            };
            requestAnimationFrame(settle);
        });
    },
    // Notes that a finger or a wheel has been on a carousel that is on screen. The server positions it only a round trip
    // after it is shown (initPage), which on a slow connection is long enough to swipe.
    watchHand(el) {
        let width = el.clientWidth;
        const touched = () => {
            el._bwHand = true;
            width = el.clientWidth;
        };
        ['pointerdown', 'touchstart', 'wheel'].forEach(type => el.addEventListener(type, touched, { passive: true }));
        el.addEventListener('scroll', () => {
            // After a rotation the browser snaps the track against the new width by itself: that is nobody's choice.
            if (!el._bwHand || el._bwCarousel || el.clientWidth !== width) {
                return;
            }
            el._bwPage = this.currentPage(el);
            // Pages in the finished HTML are replaced by new elements when the page goes live: where they were turned
            // to is kept for those (heldPage).
            this.held = { href: location.href, page: el._bwPage };
        }, { passive: true });
    },
    // The page somebody turned to on the pages that stood here a moment ago, or null. Only under the same address.
    heldPage(el) {
        const held = this.held;
        return held && held.href === location.href && held.page < el.children.length ? held.page : null;
    },
    // Called on leaving a page: what was turned to there does not come back with it.
    forgetHeld() {
        if (this.held && this.held.href !== location.href) {
            this.held = null;
        }
    },
    // The page the component starts from: `idx`, unless somebody has turned the carousel already.
    seedPage(el, idx) {
        if (!el || !el._bwHand) {
            // A settle can beat this call with no hand on the track (a click scrolled its target into view). It has reported
            // where the track stands: marking `idx` then would leave the page on screen inert, with no settle to come.
            // Without one the track says nothing yet: a node built anew stands at its first page.
            const settled = el?._bwCarousel?.reported >= 0 && !this.beside(el) && el.clientWidth > 0;
            const at = settled ? this.currentPage(el) : idx;
            this.markPage(el, at);
            return at;
        }
        const page = el._bwPage ?? this.currentPage(el);
        this.markPage(el, page);
        if (page !== this.currentPage(el)) {
            this.scrollToPage(el, page, false);
        }
        return page;
    },
    // Real horizontal offset of page `idx` inside the scroll container, measured from the actual page
    // element so it stays correct even if a page isn't exactly clientWidth wide. Falls back to the
    // uniform-width estimate if the child isn't present yet.
    targetOffset(el, idx) {
        const child = el.children && el.children[idx];
        if (child) {
            return Math.round(child.getBoundingClientRect().left - el.getBoundingClientRect().left + el.scrollLeft);
        }
        return idx * el.clientWidth;
    },
    // Every page but the current one is `inert`, which takes it out of the browser's find-in-page (Ctrl+F used to
    // match boulders on the list while the wall page was showing, and scroll there) and out of Tab order and the
    // accessibility tree. Inert changes nothing that is painted, so the neighbour a swipe reveals still shows; it only
    // stops a tap landing on a page that is not settled yet, and the track still scrolls under such a tap.
    // Re-applied on every settle, so a page Blazor (re)creates is picked up the next time the track comes to rest.
    //
    // Focus inside a page that goes inert is moved on purpose, the same way in every engine: Chromium would drop it to
    // <body> and WebKit would leave it on the inert element (an iOS keyboard stays up, typing a search into a list that
    // is off screen). It is blurred, and the page now on screen takes it, so a keyboard user carries on from there.
    markActive(el, page) {
        const pages = el && el.children ? el.children : [];
        const focused = document.activeElement;
        const beside = this.beside(el);
        let moveFocus = false;
        for (let i = 0; i < pages.length; i++) {
            const inert = i !== page && !beside;
            if (pages[i].inert === inert) {
                continue;
            }
            if (inert && focused && focused !== document.body && pages[i].contains(focused)) {
                focused.blur();
                moveFocus = true;
            }
            pages[i].inert = inert;
        }
        const target = pages[page];
        if (moveFocus && target) {
            if (!target.hasAttribute('tabindex')) {
                target.setAttribute('tabindex', '-1');
            }
            target.focus({ preventScroll: true });
        }
    },
    // The page under the track right now is usable at once, without waiting for the settle: on iOS (no scrollend) the
    // settle is an idle timer that every touch restarts, so a page that stayed inert until then could not be scrolled
    // or tapped for as long as the user kept trying. Only ever lifts inert; the settle re-marks the rest.
    releaseNearest(el) {
        const count = el && el.children ? el.children.length : 0;
        if (count === 0 || el.clientWidth === 0) {
            return;
        }
        const nearest = el.children[Math.min(count - 1, Math.max(0, Math.round(el.scrollLeft / el.clientWidth)))];
        if (nearest.inert) {
            nearest.inert = false;
        }
    },
    scrollToPage(el, idx, smooth) {
        if (!el || this.beside(el)) return;
        // `behavior: 'auto'` would resolve to the element's CSS scroll-behavior, so a non-smooth
        // caller asks for 'instant' explicitly to guarantee a jump whatever the stylesheet says.
        el.scrollTo({ left: this.targetOffset(el, idx), behavior: smooth ? 'smooth' : 'instant' });
    },
    // Moves exactly one page in `dir` from wherever the track currently rests, and reports it
    // straight away so the dots follow the gesture instead of waiting for the settle timer.
    // `swiped` is set because this IS user input: the correction the settle may add should glide.
    stepPage(el, state, dir) {
        const count = el.children ? el.children.length : 0;
        if (count === 0) {
            return;
        }
        const target = Math.min(count - 1, Math.max(0, this.currentPage(el) + dir));
        state.page = target;
        state.swiped = true;
        this.markActive(el, target);
        this.scrollToPage(el, target, true);
        if (target !== state.reported) {
            state.reported = target;
            this.report(state, target);
        }
    },
    // Nearest page by MEASURED offset, so the dots agree with what initPage/scrollToPage aimed at
    // even when a page isn't exactly clientWidth wide (a uniform-width estimate drifts on those).
    currentPage(el) {
        if (!el || el.clientWidth === 0) return 0;
        const count = el.children ? el.children.length : 0;
        if (count === 0) return 0;
        let best = 0;
        let bestDistance = Infinity;
        for (let i = 0; i < count; i++) {
            const distance = Math.abs(this.targetOffset(el, i) - el.scrollLeft);
            if (distance < bestDistance) {
                bestDistance = distance;
                best = i;
            }
        }
        return best;
    },

    // ---- settle handling -------------------------------------------------------------------
    //
    // Why this exists: the track is `scroll-snap-type: x mandatory`, so a swipe should always come
    // to rest on a page boundary. It sometimes doesn't, because a pending snap is CANCELLED by a
    // DOM/layout mutation inside the snap container while momentum scrolling is still running (on
    // WebKit the scroller then simply stops where it is). Nothing re-snapped it afterwards, and the
    // dots could be left on the page the last coalesced scroll event happened to see.
    //
    // So: don't react per scroll event. Wait until the container is actually STILL, then make one
    // authoritative correction — that covers a cancelled snap, sub-pixel rounding and a fractional
    // page width alike — and report the settled page to .NET exactly ONCE, so no re-render can
    // happen while a scroll is in flight.
    //
    // `scrollend` is the precise signal; Safari doesn't have it, so an idle timer runs alongside.
    // Both funnel into the same idempotent settle().
    //
    // The idle timer is the delicate one, because the browsers that need it (iOS Safari) are exactly
    // the touch tablets this runs on. A finger that drags and then simply HOLDS STILL stops emitting
    // scroll events while the gesture is very much still in progress, so a short idle timeout fires
    // mid-gesture and smooth-scrolls the track out from under the finger. Two guards:
    //   1. a pointer/touch that is currently DOWN suppresses the timer entirely — the gesture ends on
    //      pointerup/touchend, and that is when the idle countdown is (re)started;
    //   2. the countdown itself is well past a human pause, not the ~120 ms one that caused the yank.
    // `scrollend`, where it exists, still settles immediately; nothing waits on the timer there.
    observe(el, dotNet) {
        if (!el || el._bwCarousel) {
            return;
        }
        // Live from here on: nothing is carried over any more.
        this.held = null;
        // Momentum scrolling continues after the finger lifts, so this is only the floor for a settle
        // that the idle timer — not scrollend — has to decide on its own.
        const idleMs = 450;
        const state = {
            el: el,
            dotNet: dotNet,
            locked: false,
            timer: 0,
            reported: -1,
            pointers: 0,
            // A finger on the glass. Not the pointer count: once the browser takes a touch over to pan the
            // track it sends pointercancel, while the finger is still down.
            touching: false,
            // The page the track is CONSIDERED to be on, tracked forward through every move
            // instead of being re-derived from scrollLeft. It exists for one reason: a width
            // change (rotation, or any resize) leaves scrollLeft pointing at a different page
            // than before, and the scroll events it emits arrive with no pointer down — so the
            // settle below would measure the stale offset against the new width and report a
            // page the user never asked for. That is what "rotating breaks navigation" was.
            page: 0,
            // Set while a resize-induced re-snap is in flight: settle() then restores `page`
            // rather than deriving one, and must NOT report anything to .NET (nothing changed
            // from the server's point of view — only the window did).
            resnapping: false,
            // Whether the scroll this settle is correcting came from a FINGER. Only a genuine swipe
            // gets the smooth correction; a scroll nobody asked for — a panel switch calling
            // bwViewport.fitBox rewrites the viewport's aspect-ratio, which perturbs the mandatory
            // snap container — realigns instantly, so a button-initiated switch never plays the
            // swipe animation. markPage (a dot/arrow/deep-link move) clears it for the same reason.
            swiped: false,
        };
        state.arm = () => arm(false);
        const arm = waitedAgain => {
            if (state.timer) {
                clearTimeout(state.timer);
                state.timer = 0;
            }
            // A gesture is in progress: the user's finger decides where this lands, not a timer.
            if (state.disposed || state.pointers > 0 || state.touching) {
                return;
            }
            // An idle period is not yet rest: a main thread that stalls in a smooth scroll runs the overdue timer before
            // the next scroll event. A track that has moved since waits one period more, and so does a timer that comes
            // late, once: the track itself may have stood still with the page.
            const left = el.scrollLeft, due = performance.now() + idleMs;
            state.timer = setTimeout(() => {
                const late = !waitedAgain && performance.now() - due > 25;
                if (late || Math.abs(el.scrollLeft - left) > 1) {
                    arm(late);
                } else {
                    state.settle();
                }
            }, idleMs);
        };
        state.settle = () => {
            if (state.timer) {
                clearTimeout(state.timer);
                state.timer = 0;
            }
            // Consumed FIRST, before any early return: a re-snap flag that outlives the settle it
            // was armed for poisons the next one. Locking the track inside the idle window armed by
            // resnap() used to bail out below with the flag still set, and the settle that unlocking
            // then runs took the re-snap branch — which returns without reporting, so a real page
            // change never reached .NET. Dropping it here is safe: resnap() has already scrolled the
            // track onto the remembered page, so a later settle derives that same page anyway.
            const resnapping = state.resnapping;
            state.resnapping = false;
            // Edit mode freezes the track on purpose (scroll-snap-type: none, overflow hidden); a
            // correction then would scroll the edit surface out from under the user.
            if (state.locked || !el.isConnected || el.clientWidth === 0) {
                return;
            }
            if (this.beside(el)) {
                state.width = el.clientWidth;
                this.markActive(el, state.page);
                return;
            }
            // The width changed and nothing has re-snapped for it yet. A rotation makes the browser
            // re-snap the mandatory track against the NEW page width — 3 x 390px is 1.95 pages of 600px,
            // so it lands on page 2 — and that snap ends in a `scrollend` (WebKit has one since Safari
            // 26) which arrives BEFORE the ResizeObserver or the window resize. Measured here, it reported
            // the wrong page to .NET, which moved ?view= and the dots there for good. Hand it to the
            // width-change path, which restores the remembered page instead.
            if (!resnapping && el.clientWidth !== state.width) {
                state.onWidthChange();
                return;
            }
            // A settle raised while the finger is still down (a stray scrollend during a gesture)
            // must not move anything either; the release re-arms it.
            if (state.pointers > 0 || state.touching) {
                return;
            }
            // A re-snap restores the remembered page; everything else measures where the track
            // actually came to rest.
            const page = resnapping ? Math.min(Math.max(0, state.page), Math.max(0, (el.children ? el.children.length : 1) - 1))
                : this.currentPage(el);
            state.page = page;
            this.markActive(el, page);
            const smooth = state.swiped && !resnapping;
            state.swiped = false;
            // Correct only when there is something to correct. Re-aiming at an offset we are already
            // on is not free on fractional device-pixel ratios: the smooth scroll lands a rounding
            // remainder away, which emits scroll events, which settle again — an oscillation that
            // never converges. One device pixel of slack ends it.
            if (Math.abs(el.scrollLeft - this.targetOffset(el, page)) > 1) {
                this.scrollToPage(el, page, smooth);
            }
            if (resnapping) {
                // The window changed, not the page. Adopt it silently so a later genuine settle
                // on the same page still counts as "already reported".
                state.reported = page;
                return;
            }
            if (page !== state.reported) {
                state.reported = page;
                this.report(state, page);
            }
        };
        state.onScroll = () => {
            // Remember where the track was in PAGES, but only while the width is the one we know:
            // a scroll event fired by a resize reports an offset in the old geometry against the
            // new width. See onWidthChange().
            if (el.clientWidth > 0 && el.clientWidth === state.width) {
                state.frac = el.scrollLeft / el.clientWidth;
            } else if (el.clientWidth > 0) {
                // The first scroll of a resize can beat every resize signal: re-snap from here.
                state.onWidthChange();
                return;
            }
            this.releaseNearest(el);
            state.arm();
        };
        state.width = el.clientWidth;
        state.frac = state.width > 0 ? el.scrollLeft / state.width : 0;
        // initPage ran BEFORE observe(), so the remembered page must be read off where the track
        // actually is — left at 0, the first rotation re-snapped to page 1.
        state.page = this.currentPage(el);
        // The container's WIDTH changed (rotation, split view, window resize, address-bar/viewport
        // changes that reflow it). Whatever gesture was in flight is over — a rotation makes iOS drop
        // the touch without a pointerup/pointercancel, and a pointer count left above zero used to
        // veto every re-snap and every settle for the rest of the page's life, which is exactly the
        // "stuck between pages until the app is restarted" report.
        state.onWidthChange = () => {
            const width = el.clientWidth;
            if (width === 0 || width === state.width) {
                return;
            }
            state.width = width;
            if (state.pointers > 0 || state.touching) {
                // Mid-swipe: keep the page the finger had reached rather than the one it started on.
                const count = el.children ? el.children.length : 1;
                state.page = Math.min(Math.max(0, count - 1), Math.max(0, Math.round(state.frac)));
                state.pointers = 0;
            }
            this.resnap(el);
            // WebKit reports the final geometry late; one more instant pass once it has settled.
            clearTimeout(state.confirmTimer);
            state.confirmTimer = setTimeout(() => {
                // A finger that landed since owns the track; do not yank it.
                if (state.pointers === 0) {
                    this.resnap(el);
                }
            }, 300);
        };
        state.onWindowResize = () => {
            cancelAnimationFrame(state.resizeFrame);
            state.resizeFrame = requestAnimationFrame(state.onWidthChange);
        };
        window.addEventListener('resize', state.onWindowResize, { passive: true });
        window.addEventListener('orientationchange', state.onWindowResize, { passive: true });
        if (window.visualViewport && window.visualViewport.addEventListener) {
            window.visualViewport.addEventListener('resize', state.onWindowResize, { passive: true });
        }
        if (window.ResizeObserver) {
            state.resizeObserver = new ResizeObserver(state.onWidthChange);
            state.resizeObserver.observe(el);
        }
        // ---- trackpad paging ------------------------------------------------------------------
        //
        // The recogniser is shared with the panel stepper inside this carousel (viewport.js), so a
        // flick means the same thing at both depths — see wheel-pager.js for why a wheel stream
        // needs one at all, and how a momentum tail is told from a second push.
        //
        // 40px of travel commits a page. `canStep` is unconditional here because this is the
        // OUTERMOST surface: there is nothing further out to hand a gesture to, and the inner
        // surfaces have already had their say by the time the event bubbles up — anything they
        // consumed arrives `defaultPrevented`, which the recogniser yields to on its own.
        state.pager = window.bwWheelPager.create({
            stepPx: 40,
            // Edit mode freezes the track on purpose; the wheel must behave as it did before.
            accepts: () => !state.locked && !this.beside(el),
            pageSize: () => el.clientWidth,
            onStep: (dir) => this.stepPage(el, state, dir),
        });
        state.onWheel = (e) => state.pager.onWheel(e);
        state.onPointerDown = () => {
            state.pointers++;
            this.releaseNearest(el);
            clearTimeout(state.confirmTimer);
            state.swiped = true;
            // A finger beats a pending re-snap: from here the user decides the page again.
            state.resnapping = false;
            if (state.timer) {
                clearTimeout(state.timer);
                state.timer = 0;
            }
        };
        state.onPointerUp = () => {
            state.pointers = Math.max(0, state.pointers - 1);
            this.releaseNearest(el);
            state.arm();
        };
        // Lifted is heard on the touched node itself, which still gets it after a re-render removed it.
        state.onTouchStart = (e) => {
            state.touching = true;
            clearTimeout(state.timer);
            const lift = (end) => {
                if (end.touches.length > 0) {
                    return;
                }
                e.target.removeEventListener('touchend', lift);
                e.target.removeEventListener('touchcancel', lift);
                state.touching = false;
                state.arm();
            };
            e.target.addEventListener('touchend', lift, { passive: true });
            e.target.addEventListener('touchcancel', lift, { passive: true });
        };
        el.addEventListener('touchstart', state.onTouchStart, { passive: true });
        el.addEventListener('scroll', state.onScroll, { passive: true });
        // NOT passive: a horizontally dominant wheel is cancelled and paged by hand (see onWheel).
        el.addEventListener('wheel', state.onWheel, { passive: false });
        // pointer* covers touch and mouse on everything current; the touch* pair is the fallback for
        // an engine without Pointer Events, and the counter tolerates both firing.
        if (window.PointerEvent) {
            el.addEventListener('pointerdown', state.onPointerDown, { passive: true });
            el.addEventListener('pointerup', state.onPointerUp, { passive: true });
            el.addEventListener('pointercancel', state.onPointerUp, { passive: true });
        } else {
            el.addEventListener('touchstart', state.onPointerDown, { passive: true });
            el.addEventListener('touchend', state.onPointerUp, { passive: true });
            el.addEventListener('touchcancel', state.onPointerUp, { passive: true });
        }
        if ('onscrollend' in window) {
            state.onScrollEnd = state.settle;
            el.addEventListener('scrollend', state.onScrollEnd, { passive: true });
        }
        el._bwCarousel = state;
    },
    report(state, page) {
        // The URL follows the page the user settled on, so a history entry comes back to it.
        if (window.bwCarouselNav && state.el) {
            window.bwCarouselNav.pageChanged(state.el, page);
        }
        if (!state.dotNet) {
            return;
        }
        try {
            // Fire and forget: the circuit may already be gone during teardown, and a settle is not
            // worth failing over.
            const result = state.dotNet.invokeMethodAsync('CarouselSettled', page);
            if (result && typeof result.catch === 'function') {
                result.catch(() => { });
            }
        } catch (e) {
            /* circuit gone */
        }
    },
    // Keeps the JS side in step with the component's Locked (edit-mode) parameter. Locking mid-swipe
    // freezes the track wherever it is (the stylesheet drops scroll snapping while editing), so
    // unlocking settles once to put it back on a page boundary.
    setLocked(el, locked) {
        const state = el && el._bwCarousel;
        if (!state) {
            return;
        }
        const was = state.locked;
        state.locked = !!locked;
        if (!was && state.locked && el.clientWidth === state.width) {
            // Editing can start before a swipe has settled. No settle follows while locked, and a turned
            // phone puts back the remembered page: remember the one being edited.
            state.page = this.currentPage(el);
        }
        if (was && !state.locked) {
            state.settle();
        }
    },
    // Lets a programmatic move (dot click, arrow key, deep link) tell the settle handler which page
    // is already reported, so the scroll it causes doesn't echo back to .NET.
    markPage(el, idx) {
        if (!el || !el._bwCarousel) {
            return;
        }
        el._bwCarousel.reported = idx;
        el._bwCarousel.page = idx;
        this.markActive(el, idx);
        if (window.bwCarouselNav) {
            window.bwCarouselNav.pageChanged(el, idx);
        }
        // The scroll it is about to cause is its own, not a swipe: any correction that follows must
        // not animate on top of it (see `swiped`).
        el._bwCarousel.swiped = false;
    },
    // Re-aligns the track on the page it is already on after the container's WIDTH changed
    // (rotation / resize). Called by orientation.js, never by .NET.
    //
    // The page index survives the width change because it is remembered (state.page), not
    // re-derived: `scrollLeft` is in pixels, so the same offset means a different page once the
    // pages are a different width, and deriving from it is precisely how a rotation used to
    // teleport the user to another wall page and report it to the server.
    //
    // Also while the track is locked: editing drops the scroll snapping, so nothing else would put the
    // edited page back, and it stays the same page.
    //
    // Instant, never smooth: this is not user input, and a smooth scroll during a rotation
    // fights the browser's own re-layout.
    resnap(el) {
        const state = el && el._bwCarousel;
        if (!state || !el.isConnected || el.clientWidth === 0) {
            return;
        }
        const count = el.children ? el.children.length : 0;
        if (count === 0) {
            return;
        }
        // Called for a width change, which ends any gesture (see onWidthChange): a finger count that
        // is still above zero here is a touch the browser dropped, not one still on the glass.
        state.pointers = 0;
        state.touching = false;
        state.page = Math.min(count - 1, Math.max(0, state.page));
        state.resnapping = true;
        state.swiped = false;
        if (this.beside(el)) {
            state.resnapping = false;
            this.markActive(el, state.page);
            return;
        }
        const target = this.targetOffset(el, state.page);
        if (Math.abs(el.scrollLeft - target) > 1) {
            el.scrollTo({ left: target, behavior: 'instant' });
        }
        // Arm a settle regardless: the scroll above may have been a no-op (nothing to correct)
        // while a late reflow still moves the track, and settle() is idempotent.
        state.arm();
    },
    // ---- fold marker ----------------------------------------------------------------------
    //
    // A carousel page is its own vertical scroller, so the document reports no scroll at all and the
    // bottom edge of the slide looks exactly like the end of the page. The boulder list is 4+ slides
    // of cards deep, so it needs to SAY that it continues: the page carries `has-more` while it is
    // scrolled anywhere above its own bottom, and the stylesheet fades the last 48px.
    //
    // `child` is an element inside the page (the .boulder-section) — the page itself is created by
    // WallCarousel, so the caller can only hand us something within it.
    //
    // Deliberately no unobserve: both listeners and the observer are attached to nodes that die with
    // the page, and a detached node takes its listeners with it. Nothing here writes layout, so the
    // mandatory snap container is never perturbed — only a class that drives an opacity.
    watchFold(child) {
        const el = child && child.closest ? child.closest('.wall-page') : null;
        if (!el || el._bwFold) {
            return;
        }
        const state = {};
        state.apply = () => {
            // 2px of slack: a fractional device-pixel ratio leaves a sub-pixel remainder at the very
            // bottom that would otherwise keep the fade on forever.
            const more = el.scrollHeight - el.clientHeight - el.scrollTop > 2;
            if (more !== state.last) {
                state.last = more;
                el.classList.toggle('has-more', more);
            }
        };
        state.last = undefined;
        el.addEventListener('scroll', state.apply, { passive: true });
        if (window.ResizeObserver) {
            // The list changes height without scrolling: a filter, a new boulder, the archive
            // section opening. Watch both the page (viewport) and the content.
            state.ro = new ResizeObserver(state.apply);
            state.ro.observe(el);
            state.ro.observe(child);
        }
        el._bwFold = state;
        state.apply();
    },
    unobserve(el) {
        const state = el && el._bwCarousel;
        if (!state) {
            return;
        }
        state.disposed = true;
        if (state.timer) {
            clearTimeout(state.timer);
        }
        clearTimeout(state.confirmTimer);
        cancelAnimationFrame(state.resizeFrame);
        window.removeEventListener('resize', state.onWindowResize);
        window.removeEventListener('orientationchange', state.onWindowResize);
        if (window.visualViewport && window.visualViewport.removeEventListener) {
            window.visualViewport.removeEventListener('resize', state.onWindowResize);
        }
        if (state.resizeObserver) {
            state.resizeObserver.disconnect();
        }
        el.removeEventListener('touchstart', state.onTouchStart);
        el.removeEventListener('scroll', state.onScroll);
        el.removeEventListener('wheel', state.onWheel);
        el.removeEventListener('pointerdown', state.onPointerDown);
        el.removeEventListener('pointerup', state.onPointerUp);
        el.removeEventListener('pointercancel', state.onPointerUp);
        el.removeEventListener('touchstart', state.onPointerDown);
        el.removeEventListener('touchend', state.onPointerUp);
        el.removeEventListener('touchcancel', state.onPointerUp);
        if (state.onScrollEnd) {
            el.removeEventListener('scrollend', state.onScrollEnd);
        }
        state.dotNet = null;
        delete el._bwCarousel;
    }
};
