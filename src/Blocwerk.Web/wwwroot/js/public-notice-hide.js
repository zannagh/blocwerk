/*
 * "Got it" on the card of the public wall notice (PublicWallNoticeCard): the card goes at the tap, in the browser, and
 * the server closes it in parallel. Production showed taps on a card that stayed on the screen for seconds on a phone
 * (render batches that were sent and not shown), each one logged as a failed close. The server ignores a press with
 * nothing to close, and a failed close brings a new card (a new element), so hiding the old one here loses nothing.
 * The click is not stopped: it goes on to Blazor as always.
 */
(function () {
    'use strict';

    document.addEventListener('click', function (event) {
        const target = event.target instanceof Element ? event.target : null;
        const button = target ? target.closest('.public-wall-notice [data-notice-close]') : null;
        const card = button ? button.closest('.public-wall-notice') : null;
        if (card) {
            card.style.display = 'none';
        }
    }, true);
})();
