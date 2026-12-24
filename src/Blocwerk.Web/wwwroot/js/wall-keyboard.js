/*
 * Typing in the options of the wall editor on a phone (wall-editor-phone.css): the options stand on the keyboard while it is
 * there, and what was typed counts with the next touch. The photo stays as it is, behind both.
 */
window.bwWallKeyboard = (function () {
    'use strict';

    const FIELD = '.wall-phone .bw-toolbar :is(input[type=text], input:not([type]))';

    function follow(shell) {
        const seen = window.visualViewport, field = document.activeElement;
        const typing = field && shell.contains(field) && field.matches(FIELD);
        // The keyboard covers the tools first; only what is more lifts the options.
        const covered = typing ? shell.getBoundingClientRect().bottom - (seen.offsetTop + seen.height) : 0;
        const tools = shell.querySelector('.wall-tools');
        shell.style.setProperty('--keyboard', Math.max(0, Math.round(covered - (tools ? tools.offsetHeight : 0))) + 'px');
        shell.style.setProperty('--seen', Math.round(seen.height) + 'px');
        if (typing) {
            bringUp(field);
        }
    }

    /** The field to where it is seen in its list, below the part of a card that does not scroll. */
    function bringUp(field) {
        const list = field.closest('.bw-toolbar-row'), r = field.getBoundingClientRect(), l = list.getBoundingClientRect();
        const top = l.top + (list.querySelector('.wall-hold-top')?.offsetHeight || 0) + 6;
        if (r.top < top || r.bottom > l.bottom - 6) {
            list.scrollTop += r.top - top;
        }
    }

    function watch(shell) {
        const seen = window.visualViewport;
        if (!seen) {
            return;
        }

        const later = () => requestAnimationFrame(() => follow(shell));
        const changed = () => {
            if (shell.isConnected) {
                later();
            } else {
                seen.removeEventListener('resize', changed);
                seen.removeEventListener('scroll', changed);
            }
        };
        seen.addEventListener('resize', changed);
        seen.addEventListener('scroll', changed);
        shell.addEventListener('focusin', later);
        shell.addEventListener('focusout', later);
    }

    // Safari leaves a field focused when a button or the photo is touched, so it would never say that its text changed.
    document.addEventListener('pointerdown', e => {
        const field = document.activeElement;
        if (field && field !== e.target && field.matches('.wall-phone .wall-hold-name input')) {
            field.dispatchEvent(new Event('change', { bubbles: true }));
            if (e.target.closest('.editor-stage')) {
                field.blur();
            }
        }
    }, true);

    return { watch: watch };
})();
