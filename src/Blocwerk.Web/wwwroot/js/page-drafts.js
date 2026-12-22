/*
 * Keeps what somebody has typed or picked while the live page takes the place of the finished HTML. Blazor puts new
 * elements there: the comment's text, its cursor and the open keyboard would be gone, and the laps of a circuit would be
 * back at one and be logged like that. The new element is found by its boulder; on another page the old one is forgotten.
 */
(function () {
    'use strict';

    const BOX = '.comment-input';
    const LAPS = 'select[id^="bw-laps-"]';

    // The comment box in use and the lists of laps somebody has picked from.
    let box = null;
    const lists = new Set();
    let path = null;
    let lastFocused = null;

    const observer = new MutationObserver(carryOver);

    function boulderOf(input) {
        const button = input.parentElement && input.parentElement.querySelector('[data-bw-action="comment"]');
        return button ? button.getAttribute('data-bw-boulder') : null;
    }

    function watch() {
        if (path !== location.pathname) {
            path = location.pathname;
            box = null;
            lists.clear();
        }
        observer.observe(document.documentElement, { childList: true, subtree: true });
    }

    function carryOver() {
        if (location.pathname !== path) {
            box = null;
            lists.clear();
            observer.disconnect();
            return;
        }
        if (box && !box.input.isConnected) {
            carryBox();
        }
        lists.forEach(old => {
            const list = old.isConnected ? null : document.getElementById(old.id);
            if (list) {
                list.value = old.value;
                lists.delete(old);
                lists.add(list);
            }
        });
    }

    function carryBox() {
        const old = box.input;
        const input = Array.from(document.querySelectorAll(BOX)).find(b => boulderOf(b) === box.boulder);
        if (!input) {
            return;
        }

        box.input = input;
        if (input.value) {
            return;
        }
        input.value = old.value;
        if (lastFocused === old && document.activeElement === document.body) {
            input.focus({ preventScroll: true });
            input.setSelectionRange(old.selectionStart, old.selectionEnd);
        }
    }

    function track(event) {
        if (event.target instanceof Element && event.target.matches(BOX)) {
            watch();
            box = { input: event.target, boulder: boulderOf(event.target) };
        }
    }

    document.addEventListener('focusin', event => {
        lastFocused = event.target;
        track(event);
    });
    document.addEventListener('input', track);
    document.addEventListener('change', event => {
        if (event.target instanceof Element && event.target.matches(LAPS)) {
            watch();
            lists.add(event.target);
        }
    });

    // offline-actions.js: the comment is stored, no box may get its text any more.
    window.blocwerkPageDrafts = {
        commentSent: () => { box = null; }
    };
})();
