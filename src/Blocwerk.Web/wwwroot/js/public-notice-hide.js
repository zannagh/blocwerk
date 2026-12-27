/*
 * "Got it" on the card of the public wall notice (PublicWallNoticeCard): the card goes at the tap, in the browser, and
 * the server closes it in parallel. Production showed taps on a card that stayed on the screen for seconds on a phone
 * (render batches that were sent and not shown), each one logged as a failed close. The server ignores a press with
 * nothing to close, and a failed close brings a new card (the card has a new key then, so a new element), so hiding the
 * old one here loses nothing. The click is not stopped: it goes on to Blazor as always.
 *
 * A click that never reached the server must not hide the card for the whole page view: a real close removes the
 * element, so one that is still in the page after SHOW_AGAIN_MS was not closed, and it is shown again.
 */
(function () {
    'use strict';

    const SHOW_AGAIN_MS = 5000;

    document.addEventListener('click', function (event) {
        const target = event.target instanceof Element ? event.target : null;
        const button = target ? target.closest('.public-wall-notice [data-notice-close]') : null;
        const card = button ? button.closest('.public-wall-notice') : null;
        if (!card) {
            return;
        }

        card.style.display = 'none';
        setTimeout(function () {
            if (card.isConnected) {
                card.style.display = '';
            }
        }, SHOW_AGAIN_MS);
    }, true);
})();
