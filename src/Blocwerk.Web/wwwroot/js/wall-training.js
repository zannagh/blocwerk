// The training photo upload: sent over HTTP rather than the page's live connection, then on to the new project.
(function () {
    async function send(form) {
        const status = form.querySelector('[data-training-status]');
        const button = form.querySelector('button[type="submit"]');
        const input = form.querySelector('input[type="file"]');
        if (!input.files.length) {
            status.textContent = 'Choose a photo first.';
            return;
        }

        button.disabled = true;
        status.textContent = 'Uploading and checking the photo…';
        try {
            const response = await fetch(form.action, { method: 'POST', body: new FormData(form), credentials: 'same-origin' });
            const answer = await response.json().catch(() => ({}));
            if (response.ok && answer.id) {
                window.location.assign('/wall-training/' + answer.id);
                return;
            }

            status.textContent = answer.error || 'The upload failed.';
        } catch {
            status.textContent = 'The upload failed. Check the connection and try again.';
        }

        button.disabled = false;
    }

    document.addEventListener('submit', function (event) {
        const form = event.target.closest('form[data-training-upload]');
        if (form) {
            event.preventDefault();
            send(form);
        }
    }, true);
})();
