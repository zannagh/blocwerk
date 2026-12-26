// The pill of a signed-out visitor (VisitorPill.razor): a tap on anything marked data-visitor says what needs an account.
// Delegated on the document, so it needs no circuit. It sends and queues nothing.
(function () {
    'use strict';

    const SHOWN_FOR = 8000;
    const TO = {
        log: 'log this climb',
        comment: 'comment',
        vote: 'vote on the grade',
        rate: 'rate this boulder',
        video: 'add a beta video',
        save: 'save this boulder',
        add: 'add a boulder',
        filter: 'use your own filters',
    };

    let timer = 0;
    let opener = null;

    const pill = () => document.querySelector('.visitor-pill');

    function close() {
        clearTimeout(timer);
        const box = pill();
        if (!box?.classList.contains('open')) {
            return;
        }

        box.classList.remove('open');
        box.querySelector('.visitor-pill-text').textContent = '';
        box.querySelector('.visitor-pill-more').hidden = true;
    }

    // Not while somebody is on it: the time starts again.
    function arm() {
        clearTimeout(timer);
        timer = setTimeout(() => {
            const box = pill();
            if (box && (box.contains(document.activeElement) || box.matches(':hover'))) {
                arm();
                return;
            }

            close();
        }, SHOWN_FOR);
    }

    function open(button) {
        const box = pill();
        const what = TO[button.getAttribute('data-visitor')];
        if (!box || !what) {
            return;
        }

        opener = button;
        const wall = box.getAttribute('data-wall') ? ' The wall\'s admins then let you in.' : '';
        box.classList.add('open');
        box.querySelector('.visitor-pill-text').textContent = `Create an account or sign in to ${what}.${wall}`;
        box.querySelector('.visitor-pill-more').hidden = false;
        // Safari gives a clicked button no focus of its own.
        button.focus({ preventScroll: true });
        arm();
    }

    document.addEventListener('click', event => {
        const button = event.target.closest?.('[data-visitor]');
        if (button) {
            // A marked box does not stay ticked.
            event.preventDefault();
            open(button);
            return;
        }

        const box = pill();
        if (box && (!box.contains(event.target) || event.target.closest('.visitor-pill-close'))) {
            close();
        }
    }, true);

    document.addEventListener('keydown', event => {
        const box = pill();
        if (event.key !== 'Escape' || !box?.classList.contains('open')) {
            return;
        }

        const inside = box.contains(document.activeElement);
        close();
        if (inside && opener?.isConnected) {
            opener.focus({ preventScroll: true });
        }
    });
})();
