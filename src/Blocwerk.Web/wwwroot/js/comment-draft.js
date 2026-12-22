/*
 * Keeps a comment that is being typed while the live page takes the place of the finished HTML. Blazor puts a new, empty
 * box there, and the text would be gone with the old one. The box is found again by its boulder; on another page, or once
 * the comment is sent, the text is forgotten.
 */
(function () {
    const BOX = '.comment-input';
    let draft = null;
    let lastFocused = null;

    function boulderOf(box) {
        const button = box.parentElement && box.parentElement.querySelector('[data-bw-action="comment"]');
        return button ? button.getAttribute('data-bw-boulder') : null;
    }

    function forget() {
        draft = null;
        observer.disconnect();
    }

    function carryOver() {
        if (!draft || draft.box.isConnected) {
            return;
        }
        if (location.pathname !== draft.path) {
            forget();
            return;
        }

        const box = Array.from(document.querySelectorAll(BOX)).find(b => boulderOf(b) === draft.boulder);
        if (!box) {
            return;
        }

        const hadFocus = lastFocused === draft.box && document.activeElement === document.body;
        draft.box = box;
        if (box.value) {
            return;
        }
        box.value = draft.text;
        if (hadFocus) {
            box.focus({ preventScroll: true });
            box.setSelectionRange(draft.caret, draft.caret);
        }
    }

    const observer = new MutationObserver(carryOver);

    document.addEventListener('focusin', event => { lastFocused = event.target; });

    document.addEventListener('input', event => {
        const box = event.target;
        if (!(box instanceof Element) || !box.matches(BOX)) {
            return;
        }
        if (!box.value) {
            forget();
            return;
        }
        draft = { box: box, boulder: boulderOf(box), path: location.pathname, text: box.value, caret: box.selectionStart };
        observer.observe(document.documentElement, { childList: true, subtree: true });
    });

    // Sent: offline-actions.js, whose listener runs first, has read the text by now.
    document.addEventListener('click', event => {
        if (event.target instanceof Element && event.target.closest('[data-bw-action="comment"]')) {
            forget();
        }
    }, true);
})();
