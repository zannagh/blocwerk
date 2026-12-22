/*
 * A tap that is under way while the live page takes the place of the finished HTML. The pressed button is gone then, and
 * what the browser does differs: no click at all, one on the new button, or one on whatever has moved under the finger.
 * So the tap is finished here, from what the pressed button showed, and that late click is not let through, whatever it
 * hits. That holds for every press: one that began on a picture must not end on "Attempt" either.
 *
 * One press sends at most once (`done`). It sends nothing if it was not a clean tap (scrolled, cancelled, a second finger,
 * the finger left the button), or if the page or the person has changed under it. As long as what was pressed is still
 * there, nothing here acts and the click arrives as always.
 *
 * On window, so it runs before every other click listener. Loaded after offline-actions.js.
 */
(function () {
    'use strict';

    // The switch can also come between the release and the click, and a mouse then makes no click: look once more.
    const LOOK_AGAIN_MS = 150;
    // How long after the release a click still belongs to the press; a mouse may never make one.
    const LATE_CLICK_MS = 1000;
    const PRESSABLE = 'button, a, summary, label, input, select, textarea, [role="button"]';

    let press = null;

    const page = () => [location.pathname, document.body.dataset.bwUser, document.body.dataset.bwKiosk].join('|');

    function isOn(area, event) {
        return event.clientX >= area.left && event.clientX <= area.right && event.clientY >= area.top && event.clientY <= area.bottom;
    }

    function begin(event) {
        if (!event.isPrimary) {
            spoil();
            return;
        }

        // The button, not the icon in it, which may be redrawn without the button going away.
        const target = event.target instanceof Element ? event.target.closest(PRESSABLE) || event.target : null;
        const isAction = target && target.matches('[data-bw-action]') && !target.hasAttribute('disabled') && event.button === 0;
        press = target && {
            pointer: event.pointerId,
            target: target,
            area: target.getBoundingClientRect(),
            page: page(),
            send: isAction ? window.blocwerkOfflineActions.prepare(target) : null,
            clean: true,
            done: false,
            releasedAt: 0
        };
    }

    function spoil() {
        if (press) {
            press.clean = false;
        }
    }

    function move(event) {
        if (press && !press.releasedAt && event.pointerId === press.pointer && !isOn(press.area, event)) {
            press.clean = false;
        }
    }

    function finish(pressed) {
        if (pressed.done || pressed.target.isConnected) {
            return;
        }
        pressed.done = true;
        if (pressed.send && pressed.clean && pressed.page === page()) {
            pressed.send();
        }
    }

    function release(event) {
        const pressed = press;
        if (!pressed || event.pointerId !== pressed.pointer) {
            return;
        }
        move(event);
        pressed.releasedAt = performance.now();
        finish(pressed);
        setTimeout(() => finish(pressed), LOOK_AGAIN_MS);
    }

    function click(event) {
        // The keyboard's click has detail 0, a script's is not trusted: neither comes from a press.
        if (!press || !event.isTrusted || event.detail === 0
            || (press.releasedAt && performance.now() - press.releasedAt > LATE_CLICK_MS)) {
            return;
        }
        if (press.target.isConnected) {
            press.done = true;
            return;
        }
        event.preventDefault();
        event.stopImmediatePropagation();
        move(event);
        finish(press);
    }

    window.addEventListener('pointerdown', begin, true);
    window.addEventListener('pointermove', move, true);
    window.addEventListener('pointerup', release, true);
    window.addEventListener('pointercancel', spoil, true);
    window.addEventListener('contextmenu', spoil, true);
    window.addEventListener('wheel', spoil, { capture: true, passive: true });
    window.addEventListener('keydown', () => { press = null; }, true);
    window.addEventListener('click', click, true);
})();
