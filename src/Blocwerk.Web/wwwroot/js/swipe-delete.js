/*
 * The gesture of Components/Shared/SwipeToDelete.razor: a row dragged left uncovers the bin behind it and stays open;
 * dragged back, scrolled, or touched anywhere else, it closes. A long press (touch or pen; a mouse keeps the browser's
 * menu) opens it too, and the Delete key on the row presses the bin. The tap that ends a drag, or closes an open row,
 * never follows the row's link. Touches at a screen edge belong to the history swipes of edge-swipe.js.
 *
 * Inside the carousel (a horizontal scroll-snap scroller) the row keeps a sideways drag from the scroller twice over:
 * `touch-action: pan-y` on the row, and a touchmove listener that cancels the move. Safari on iOS does not honour the
 * CSS for a child of a scroller reliably: it pans the carousel and cancels the pointer, so the row never saw the drag.
 * Cancelling touchmove (a non-passive listener, before the pan starts) is the one thing it always obeys.
 */
export const BIN_PX = 72;
const CLAIM_PX = 8;
const FLICK_PX_PER_MS = 0.4;

/** 'x' for a sideways drag, 'y' for scrolling, null while the finger has not said yet. */
export function axisOf(dx, dy) {
    if (Math.abs(dx) < CLAIM_PX && Math.abs(dy) < CLAIM_PX) {
        return null;
    }
    return Math.abs(dx) > Math.abs(dy) ? 'x' : 'y';
}

/** Where the row sits for a drag of `dx` that began open or closed: never right of home, never past the bin. */
export function offsetFor(wasOpen, dx) {
    return Math.min(0, Math.max(-BIN_PX, (wasOpen ? -BIN_PX : 0) + dx));
}

/** Whether a row let go at `offset`, last moving at `speed` px/ms (negative is leftward), stays open. */
export function settlesOpen(offset, speed) {
    if (Math.abs(speed) >= FLICK_PX_PER_MS) {
        return speed < 0;
    }
    return offset <= -BIN_PX / 2;
}

class SwipeRow {
    constructor(root) {
        this.root = root;
        this.content = root.querySelector('.swipe-delete-content');
        this.bin = root.querySelector('.swipe-delete-bin');
        this.drag = null;
        this.touch = null;
        this.swallowClick = false;
        this.pointerType = '';
        this.listeners = this.listen();
    }

    listen() {
        const doc = this.root.ownerDocument;
        // Only a listener given `passive` gets an options object; the others stay as they were (capture flag only).
        const on = (target, type, method, capture = false, passive = undefined) => {
            const handler = event => this[method](event);
            const options = passive === undefined ? capture : { capture, passive };
            target.addEventListener(type, handler, options);
            return () => target.removeEventListener(type, handler, options);
        };
        return [
            on(this.content, 'pointerdown', 'down'), on(this.content, 'pointermove', 'move'),
            on(this.content, 'pointerup', 'up'), on(this.content, 'pointercancel', 'cancel'),
            on(this.content, 'click', 'click', true), on(this.content, 'contextmenu', 'contextMenu'),
            on(this.content, 'keydown', 'keyDown'), on(this.content, 'dragstart', 'noNativeDrag'),
            // touchmove is explicitly non-passive: it may cancel the move, which keeps the touch from panning an ancestor
            // scroller. The touch listeners that only watch are passive.
            on(this.content, 'touchstart', 'touchStart', false, true), on(this.content, 'touchmove', 'touchMove', false, false),
            on(this.content, 'touchend', 'touchEnd', false, true), on(this.content, 'touchcancel', 'touchEnd', false, true),
            on(doc, 'pointerdown', 'outside', true),
            // Scrolling does not bubble: capture hears every scroller, whatever moved it.
            on(doc, 'scroll', 'scrolled', true)
        ];
    }

    isOpen() {
        return this.root.hasAttribute('data-open');
    }

    setOpen(open) {
        this.root.toggleAttribute('data-open', open);
        this.root.removeAttribute('data-dragging');
        this.content.style.transform = '';
    }

    down(event) {
        this.swallowClick = false;
        this.pointerType = event.pointerType;
        const width = this.root.ownerDocument.defaultView.innerWidth;
        const atEdge = event.pointerType === 'touch' && !!globalThis.bwEdgeSwipe?.edgeOf(event.clientX, width);
        if (!event.isPrimary || event.button !== 0 || atEdge) {
            return;
        }
        this.drag = { id: event.pointerId, x: event.clientX, y: event.clientY, wasOpen: this.isOpen(), claimed: false,
            lastX: event.clientX, lastAt: event.timeStamp, speed: 0, offset: 0 };
    }

    touchStart(event) {
        const first = event.touches?.[0];
        const width = this.root.ownerDocument.defaultView.innerWidth;
        const atEdge = !!first && !!globalThis.bwEdgeSwipe?.edgeOf(first.clientX, width);
        this.touch = first && event.touches.length === 1 && !atEdge
            ? { x: first.clientX, y: first.clientY, wasOpen: this.isOpen(), axis: null }
            : null;
    }

    /** Keeps a sideways drag the row claims from also panning the carousel; vertical moves are left to the page. */
    touchMove(event) {
        const touch = this.touch;
        const first = event.touches?.[0];
        if (!touch || !first) {
            return;
        }
        if (touch.axis === null) {
            // The pointer side's rule (axisOf, and claim's: a rightward drag on a closed row is not the row's), so the two
            // never disagree about whose drag it is.
            const dx = first.clientX - touch.x;
            const axis = axisOf(dx, first.clientY - touch.y);
            if (axis === null) {
                return;
            }
            touch.axis = axis === 'x' && (dx < 0 || touch.wasOpen) ? 'x' : 'y';
        }
        if (touch.axis === 'x' && event.cancelable !== false) {
            event.preventDefault();
        }
    }

    touchEnd() {
        this.touch = null;
    }

    move(event) {
        const drag = this.drag;
        if (!drag || event.pointerId !== drag.id || (!drag.claimed && !this.claim(event))) {
            return;
        }
        drag.speed = (event.clientX - drag.lastX) / Math.max(1, event.timeStamp - drag.lastAt);
        drag.lastX = event.clientX;
        drag.lastAt = event.timeStamp;
        drag.offset = offsetFor(drag.wasOpen, event.clientX - drag.x);
        this.content.style.transform = `translateX(${drag.offset}px)`;
    }

    /** Whether the drag has just become the row's. */
    claim(event) {
        const dx = event.clientX - this.drag.x;
        const axis = axisOf(dx, event.clientY - this.drag.y);
        if (axis === null) {
            return false;
        }
        if (axis === 'y' || (!this.drag.wasOpen && dx > 0)) {
            if (axis === 'y' && this.drag.wasOpen) {
                this.setOpen(false);
            }
            this.drag = null;
            return false;
        }
        this.drag.claimed = true;
        this.content.setPointerCapture?.(this.drag.id);
        this.root.setAttribute('data-dragging', '');
        return true;
    }

    up(event) {
        const drag = this.drag;
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        if (drag.claimed) {
            this.swallowClick = true;
            // A finger that rested before lifting has no speed left.
            this.setOpen(settlesOpen(drag.offset, event.timeStamp - drag.lastAt > 100 ? 0 : drag.speed));
        }
        this.drag = null;
    }

    cancel() {
        if (this.drag?.claimed) {
            this.setOpen(this.drag.wasOpen);
        }
        this.drag = null;
    }

    click(event) {
        if (!this.swallowClick && !this.isOpen()) {
            return;
        }
        event.preventDefault();
        event.stopPropagation();
        if (!this.swallowClick) {
            this.setOpen(false);
        }
        this.swallowClick = false;
    }

    contextMenu(event) {
        // Not every browser says on the event what pressed; the last pointer down does.
        const type = event.pointerType || this.pointerType;
        if (type !== 'touch' && type !== 'pen') {
            return;
        }
        event.preventDefault();
        this.drag = null;
        // The tap that ends a long press must not follow the link.
        this.swallowClick = true;
        this.setOpen(true);
        this.bin.focus({ preventScroll: true });
    }

    keyDown(event) {
        // The menu key is not a long press.
        this.pointerType = '';
        if (event.key === 'Delete') {
            event.preventDefault();
            this.bin.click();
        }
    }

    noNativeDrag(event) {
        event.preventDefault();
    }

    outside(event) {
        if (this.isOpen() && !this.root.contains(event.target)) {
            this.setOpen(false);
        }
    }

    scrolled() {
        if (this.isOpen() && !this.drag?.claimed) {
            this.setOpen(false);
        }
    }

    close() {
        this.setOpen(false);
    }

    dispose() {
        this.listeners.forEach(remove => remove());
        this.drag = null;
        this.touch = null;
        this.setOpen(false);
    }
}

export function attach(root) {
    return new SwipeRow(root);
}
