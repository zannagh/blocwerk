/*
 * The wheel and Safari's gestures on a View: a plain wheel (two fingers on a touchpad) moves the floor, a pinch zooms at
 * the pointer (with ctrl on the wheel elsewhere than in Safari).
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
    return !!page && longer(page);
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
    let touches = 0;
    let scale = 1;
    on('wheel', e => wheel(view, e), false);
    for (const name of ['touchstart', 'touchend', 'touchcancel']) {
        on(name, e => { touches = e.touches.length; });
    }
    // iOS sends gesture events with a touch pinch too: View's pointers zoom that one, and a still view leaves it to the page.
    const gesture = (name, handler) => on(name, e => {
        if (!(view.hooks.still && touches)) {
            e.preventDefault();
            handler(e);
        }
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
