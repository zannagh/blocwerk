/*
 * The gesture of Components/Shared/SwipeToDelete.razor: a row dragged left uncovers the bin behind it and stays open;
 * dragged back, or touched anywhere else, it closes. A right click or long press (contextmenu) opens it too, and the
 * Delete key on the row presses the bin. The tap that ends a drag, or closes an open row, never follows the row's link.
 */
export const BIN_PX = 72;
const CLAIM_PX = 8;
const FLICK_PX_PER_MS = 0.4;
// Touches this close to a screen edge are the history swipes (edge-swipe.js).
const EDGE_PX = 20;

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

export function attach(root) {
    const content = root.querySelector('.swipe-delete-content');
    const bin = root.querySelector('.swipe-delete-bin');
    const doc = root.ownerDocument;
    let drag = null;
    let swallowClick = false;

    const isOpen = () => root.hasAttribute('data-open');

    function setOpen(open) {
        root.toggleAttribute('data-open', open);
        root.removeAttribute('data-dragging');
        content.style.transform = '';
    }

    function down(event) {
        const width = doc.defaultView.innerWidth;
        swallowClick = false;
        if (!event.isPrimary || event.button !== 0
            || (event.pointerType === 'touch' && (event.clientX <= EDGE_PX || event.clientX >= width - EDGE_PX))) {
            return;
        }
        drag = { id: event.pointerId, x: event.clientX, y: event.clientY, wasOpen: isOpen(), claimed: false,
            lastX: event.clientX, lastAt: event.timeStamp, speed: 0, offset: 0 };
    }

    function move(event) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        const dx = event.clientX - drag.x;
        if (!drag.claimed) {
            const axis = axisOf(dx, event.clientY - drag.y);
            if (axis === null) {
                return;
            }
            // Scrolling, or a rightward drag on a closed row (a carousel's).
            if (axis === 'y' || (!drag.wasOpen && dx > 0)) {
                drag = null;
                return;
            }
            drag.claimed = true;
            content.setPointerCapture?.(drag.id);
            root.setAttribute('data-dragging', '');
        }
        drag.speed = (event.clientX - drag.lastX) / Math.max(1, event.timeStamp - drag.lastAt);
        drag.lastX = event.clientX;
        drag.lastAt = event.timeStamp;
        drag.offset = offsetFor(drag.wasOpen, dx);
        content.style.transform = `translateX(${drag.offset}px)`;
    }

    function up(event) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        if (drag.claimed) {
            swallowClick = true;
            // A finger that rested before lifting has no speed left.
            setOpen(settlesOpen(drag.offset, event.timeStamp - drag.lastAt > 100 ? 0 : drag.speed));
        }
        drag = null;
    }

    function cancel() {
        if (drag?.claimed) {
            setOpen(drag.wasOpen);
        }
        drag = null;
    }

    function click(event) {
        if (!swallowClick && !isOpen()) {
            return;
        }
        event.preventDefault();
        event.stopPropagation();
        if (!swallowClick) {
            setOpen(false);
        }
        swallowClick = false;
    }

    function contextMenu(event) {
        event.preventDefault();
        drag = null;
        // The tap that ends a long press must not follow the link.
        swallowClick = true;
        setOpen(true);
        bin.focus({ preventScroll: true });
    }

    function keyDown(event) {
        if (event.key === 'Delete') {
            event.preventDefault();
            bin.click();
        }
    }

    const outside = event => {
        if (isOpen() && !root.contains(event.target)) {
            setOpen(false);
        }
    };
    const noDrag = event => event.preventDefault();

    const listeners = [
        [content, 'pointerdown', down], [content, 'pointermove', move], [content, 'pointerup', up],
        [content, 'pointercancel', cancel], [content, 'click', click, true], [content, 'contextmenu', contextMenu],
        [content, 'keydown', keyDown], [content, 'dragstart', noDrag], [doc, 'pointerdown', outside, true]
    ];
    listeners.forEach(([target, type, handler, capture]) => target.addEventListener(type, handler, !!capture));

    return {
        close: () => setOpen(false),
        dispose: () => listeners.forEach(([target, type, handler, capture]) => target.removeEventListener(type, handler, !!capture))
    };
}
