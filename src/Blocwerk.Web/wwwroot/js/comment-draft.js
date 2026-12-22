/*
 * Keeps the comment box somebody is in while the live page takes the place of the finished HTML. Blazor puts a new, empty
 * box there: the text, the cursor and the open keyboard would be gone with the old one. The new box is found by its
 * boulder; on another page, or once the comment is sent, the old one is forgotten.
 */
(function () {
    const BOX = '.comment-input';
    let used = null;
    let lastFocused = null;

    function boulderOf(box) {
        const button = box.parentElement && box.parentElement.querySelector('[data-bw-action="comment"]');
        return button ? button.getAttribute('data-bw-boulder') : null;
    }

    function remember(box) {
        used = { box: box, boulder: boulderOf(box), path: location.pathname };
        observer.observe(document.documentElement, { childList: true, subtree: true });
    }

    function forget() {
        used = null;
        observer.disconnect();
    }

    function carryOver() {
        if (!used || used.box.isConnected) {
            return;
        }
        if (location.pathname !== used.path) {
            forget();
            return;
        }

        const old = used.box;
        const box = Array.from(document.querySelectorAll(BOX)).find(b => boulderOf(b) === used.boulder);
        if (!box) {
            return;
        }

        used.box = box;
        if (box.value) {
            return;
        }
        box.value = old.value;
        if (lastFocused === old && document.activeElement === document.body) {
            box.focus({ preventScroll: true });
            box.setSelectionRange(old.selectionStart, old.selectionEnd);
        }
    }

    const observer = new MutationObserver(carryOver);

    function track(event) {
        if (event.target instanceof Element && event.target.matches(BOX)) {
            remember(event.target);
        }
    }

    document.addEventListener('focusin', event => {
        lastFocused = event.target;
        track(event);
    });
    document.addEventListener('input', track);

    // Sent: offline-actions.js, whose listener runs first, has read the text by now.
    document.addEventListener('click', event => {
        if (event.target instanceof Element && event.target.closest('[data-bw-action="comment"]')) {
            forget();
        }
    }, true);
})();
