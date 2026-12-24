/*
 * A page that wants to answer the back button (leave-guard.js) puts a second entry of its own address on top of the
 * history: going back then stays on the page. That entry is never taken away, because a step back that is still under way
 * takes away whatever page is entered meanwhile. Instead both entries are marked in their state, and going back from the
 * upper one to the lower one goes one step further when nobody wants to answer: for a person they are one.
 *
 * Loaded on every page, since the entries outlive a reload.
 */
window.bwSecondEntry = (function () {
    'use strict';

    /** The mark of the upper entry this tab was on last, or null. */
    let from = history.state?.bwUpper ?? null;
    let answer = null;

    window.addEventListener('popstate', e => {
        const left = from;
        from = history.state?.bwUpper ?? null;
        if (left === null || history.state?.bwLower !== left) {
            return;
        }

        e.stopImmediatePropagation();
        if (answer) {
            answer();
        } else {
            history.back();
        }
    }, true);

    /** Puts the second entry there, unless the page is on it already. */
    function put() {
        if (!history.state?.bwUpper) {
            const mark = history.state?.bwLower ?? Date.now() + '-' + Math.random();
            history.replaceState({ ...history.state, bwLower: mark }, '');
            history.pushState({ ...history.state, bwLower: undefined, bwUpper: mark }, '', location.href);
        }

        from = history.state.bwUpper;
    }

    return {
        /** From now on `back` is called when somebody goes back; the page is still there then. */
        watch: function (back) {
            answer = () => {
                put();
                // The first page of its tab: there is none to go back to.
                if (history.length > 2) {
                    back();
                }
            };
            put();
        },
        /** Going back is going back again. */
        release: function () {
            answer = null;
        },
        /** To the page before this one, from the second entry. */
        leave: function () {
            answer = null;
            from = null;
            history.go(-2);
        }
    };
})();
