/*
 * A tap that is under way while the live page takes the place of the finished HTML. The pressed button is gone then, and
 * what the browser does differs: no click at all, one on the new button, or one on whatever has moved under the finger.
 * So the tap is finished here, from what the pressed button showed, and that late click is not let through, whatever it
 * hits. That holds for every press: one that began on a picture must not end on "Attempt" either.
 *
 * A link is finished the same way: it is followed. So is the line of a part that folds (open-parts.js).
 *
 * One press sends at most once (`done`). It sends nothing if it was not a clean tap (scrolled, cancelled, a second finger,
 * the finger left the button), or if the page or the person has changed under it. As long as what was pressed is still
 * there, nothing here acts and the click arrives as always, unless it lands on a button that came after the press.
 *
 * One press has one click. With that, or once it is cancelled, it is forgotten: a click that comes without a press (a
 * screen reader, voice control) must get through.
 *
 * A browser may send the rest of a touch to the element it began on, even when that has left the page. The window never
 * hears of it then, so the pressed element is listened to as well.
 *
 * On window, so it runs before every other click listener. Loaded after offline-actions.js.
 */
(function () {
    'use strict';

    // The switch can also come between the release and the click, and a mouse then makes no click: look once more.
    const LOOK_AGAIN_MS = 150;
    // How long after the release a click still belongs to the press; a mouse may never make one. Going live can block the
    // page for longer than that, so what counts is when the finger did it (timeStamp). A browser may stamp the click only
    // when the page gets to it: then the press lasts until the page has had that time, and GRACE_MS to hand the click on.
    const LATE_CLICK_MS = 1000;
    const GRACE_MS = 100;
    // A touch this soon after the page moved may only have stopped it, and the browser makes no click of that.
    const STOPS_SCROLL_MS = 150;
    // A link or such a line can be as wide as the page: a finger that moves this far on it swipes.
    const SWIPES_PX = 10;
    const PRESSABLE = 'button, a, summary, label, input, select, textarea, [role="button"]';
    const ACTION = '[data-bw-action]';

    let press = null;
    let scrolledAt = -STOPS_SCROLL_MS;

    const page = () => [location.pathname, document.body.dataset.bwUser, document.body.dataset.bwKiosk].join('|');

    function isOn(area, event) {
        return event.clientX >= area.left && event.clientX <= area.right && event.clientY >= area.top && event.clientY <= area.bottom;
    }

    // A plain press on a link of this site. What opens elsewhere, or is pressed with a key held, is not finished here.
    function linkOf(link, event) {
        return link && link.matches('a[href]') && event.button === 0 && !(event.ctrlKey || event.metaKey || event.shiftKey || event.altKey)
            && link.origin === location.origin && !link.target && !link.hasAttribute('download') ? link : null;
    }

    // Through the live page's own link where there is one already, so that it goes there as from any tap.
    function follow(href) {
        const link = Array.from(document.links).find(a => a.href === href && !a.target && !a.hasAttribute('download'));
        if (link) {
            link.click();
        } else {
            location.assign(href);
        }
    }

    function finishOf(target, event) {
        if (target && target.matches(ACTION)) {
            const works = !target.hasAttribute('disabled') && event.button === 0;
            return works ? window.blocwerkOfflineActions.prepare(target) : null;
        }
        if (target && target.matches('details > summary') && event.button === 0) {
            const part = target.parentElement;
            return () => window.blocwerkOpenParts.toggle(part);
        }
        const link = linkOf(target, event);
        const href = link && link.href;
        return href ? () => follow(href) : null;
    }

    function begin(event) {
        if (!event.isPrimary) {
            spoil();
            return;
        }

        // The button, not the icon in it, which may be redrawn without the button going away.
        const target = event.target instanceof Element ? event.target.closest(PRESSABLE) || event.target : null;
        press = target && {
            pointer: event.pointerId,
            target: target,
            area: target.getBoundingClientRect(),
            x: event.clientX,
            y: event.clientY,
            actions: new Set(document.querySelectorAll(ACTION)),
            page: page(),
            send: finishOf(target, event),
            clean: event.pointerType !== 'touch' || event.timeStamp - scrolledAt >= STOPS_SCROLL_MS,
            done: false,
            releasedAt: null,
            over: false
        };
        event.target.addEventListener('pointermove', move);
        event.target.addEventListener('pointerup', release);
        event.target.addEventListener('pointercancel', cancel);
    }

    function spoil() {
        if (press) {
            press.clean = false;
        }
    }

    function cancel(event) {
        if (press && event.pointerId === press.pointer) {
            press = null;
        }
    }

    function move(event) {
        if (!press || press.releasedAt !== null || event.pointerId !== press.pointer) {
            return;
        }
        const swipes = press.target.matches('a, summary') && Math.hypot(event.clientX - press.x, event.clientY - press.y) > SWIPES_PX;
        if (swipes || !isOn(press.area, event)) {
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
        if (!pressed || pressed.releasedAt !== null || event.pointerId !== pressed.pointer) {
            return;
        }
        move(event);
        pressed.releasedAt = event.timeStamp;
        finish(pressed);
        setTimeout(() => finish(pressed), LOOK_AGAIN_MS);
        setTimeout(() => setTimeout(() => { pressed.over = true; }, GRACE_MS), LATE_CLICK_MS);
    }

    // A press whose release was never seen is not over either: its click is stopped, and nothing is sent.
    function belongsTo(pressed, event) {
        return pressed && (!pressed.over || event.timeStamp - pressed.releasedAt <= LATE_CLICK_MS);
    }

    function hitsNewAction(pressed, event) {
        const action = event.target instanceof Element ? event.target.closest(ACTION) : null;
        return action !== null && !pressed.actions.has(action);
    }

    function click(event) {
        // The keyboard's click has detail 0, a script's is not trusted: neither comes from a press.
        const pressed = press;
        if (!event.isTrusted || event.detail === 0 || !belongsTo(pressed, event)) {
            return;
        }
        press = null;
        if (pressed.target.isConnected && !hitsNewAction(pressed, event)) {
            pressed.done = true;
            return;
        }
        event.preventDefault();
        event.stopImmediatePropagation();
        if (pressed.releasedAt !== null) {
            finish(pressed);
        }
    }

    window.addEventListener('pointerdown', begin, true);
    window.addEventListener('pointermove', move, true);
    window.addEventListener('pointerup', release, true);
    window.addEventListener('pointercancel', cancel, true);
    window.addEventListener('contextmenu', spoil, true);
    window.addEventListener('wheel', spoil, { capture: true, passive: true });
    window.addEventListener('scroll', event => { scrolledAt = event.timeStamp; }, { capture: true, passive: true });
    window.addEventListener('keydown', () => { press = null; }, true);
    window.addEventListener('click', click, true);
})();
