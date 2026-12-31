/*
 * The wheel and Safari's gestures on a View: a plain wheel (two fingers on a touchpad) moves the floor, a pinch zooms at
 * the pointer (with ctrl on the wheel elsewhere than in Safari). And two fingers on a still View.
 */
const LINE = 16; // pixels, where the wheel counts in lines
const NOTCH = 40; // the most of one event that zooms: a mouse wheel's notch is no huge jump

/* Whether anything around the element can be scrolled down or up. */
function pageScrolls(element) {
    const longer = e => e.scrollHeight > e.clientHeight;
    for (let e = element.parentElement; e; e = e.parentElement) {
        if (longer(e) && /auto|scroll/.test(getComputedStyle(e).overflowY)) {
            return true;
        }
    }
    const page = globalThis.document?.scrollingElement;
    if (!page || !longer(page)) {
        return false;
    }

    const overflow = getComputedStyle(page).overflowY;
    return overflow !== 'hidden' && overflow !== 'clip';
}

/* The whole floor on a page that scrolls (hooks.scrolls): a plain wheel is the page's. */
function pageKeeps(view) {
    const { hooks, home, flying, canvas } = view;
    return !!hooks.scrolls && !!home && !home.part && !flying && !view.shifted() && pageScrolls(canvas);
}

function wheel(view, e) {
    const unit = e.deltaMode === 1 ? LINE : e.deltaMode === 2 ? view.h : 1;
    const [dx, dy] = [e.deltaX * unit, e.deltaY * unit];
    const zooms = e.ctrlKey || e.metaKey;
    if (!zooms && Math.abs(dx) > Math.abs(dy) && view.hooks.pages?.() && view.whole()) {
        return; // the carousel's
    }
    if (!zooms && pageKeeps(view)) {
        if (Math.abs(dx) > Math.abs(dy)) {
            e.preventDefault(); // or it is the browser's "back"
        }
        return;
    }
    e.preventDefault();
    view.stop();
    if (zooms) {
        view.zoomAt(view.at(e), Math.exp(-Math.max(-NOTCH, Math.min(NOTCH, dy)) * 0.012));
    } else {
        view.x -= dx;
        view.y -= dy;
        view.hold();
    }
    view.slid();
}

/* `on` is View's way to listen on its canvas. */
export function wheelAndGestures(view, on) {
    // hooks.pages: the map is one page of a carousel, which one finger turns while the whole floor shows. Two are the map's.
    for (const name of view.hooks.pages ? ['touchstart', 'touchmove'] : []) {
        on(name, e => e.touches.length > 1 && e.cancelable && e.preventDefault(), false);
    }
    let touches = 0;
    let scale = 1;
    on('wheel', e => wheel(view, e), false);
    for (const name of ['touchstart', 'touchend', 'touchcancel']) {
        on(name, e => { touches = e.touches.length; });
    }
    // iOS sends gesture events with a touch pinch too: the fingers themselves zoom that one, never the page.
    const gesture = (name, handler) => on(name, e => {
        e.preventDefault();
        handler(e);
    }, false);
    gesture('gesturestart', () => { scale = 1; });
    gesture('gesturechange', e => {
        if (!touches) {
            const next = e.scale || 1;
            view.stop();
            view.zoomAt(view.at(e), next / scale);
            scale = next;
            view.slid();
        }
    });
    gesture('gestureend', () => {});
}

/* A still View on a touch screen: two fingers on it move and zoom the floor, one is the page's to scroll. */
export function twoFingers(view, on) {
    let last = null;
    const read = e => {
        const [a, b] = [...e.targetTouches].map(t => view.at(t));
        return { c: [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], d: Math.hypot(a[0] - b[0], a[1] - b[1]) };
    };
    // Where the page scrolls already, the event cannot be cancelled: then it stays the page's.
    const ours = e => e.targetTouches.length === 2 && e.cancelable;
    on('touchstart', e => {
        last = ours(e) ? read(e) : null;
        if (last) {
            e.preventDefault();
            view.stop();
        }
    }, false);
    on('touchmove', e => {
        if (!last || !ours(e)) {
            return;
        }
        e.preventDefault();
        const now = read(e);
        view.x += now.c[0] - last.c[0];
        view.y += now.c[1] - last.c[1];
        view.zoomAt(now.c, now.d / (last.d || 1));
        last = now;
    }, false);
    for (const name of ['touchend', 'touchcancel']) {
        on(name, () => { last = null; });
    }
}
