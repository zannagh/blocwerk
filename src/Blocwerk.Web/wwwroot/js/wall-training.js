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
            const response = await fetch(form.action, { method: 'POST', body: new FormData(form), credentials: 'same-origin', headers: { 'X-Blocwerk-Upload': '1' } });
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

// "Are these photos yours?": the answer goes over HTTP, because it changes this browser's cookies.
(function () {
    document.addEventListener('click', async function (event) {
        const button = event.target.closest('button[data-training-answer]');
        if (!button) {
            return;
        }

        const panel = button.closest('[data-training-question]');
        panel.querySelectorAll('button').forEach(b => { b.disabled = true; });
        try {
            const response = await fetch(button.dataset.trainingAnswer, { method: 'POST', credentials: 'same-origin', headers: { 'X-Blocwerk-Upload': '1' } });
            if (response.ok) {
                window.location.reload();
                return;
            }

            const answer = await response.json().catch(() => ({}));
            if (answer.error) {
                panel.querySelector('[data-training-status]').textContent = answer.error;
                panel.querySelectorAll('button').forEach(b => { b.disabled = false; });
                return;
            }
        } catch {
            // Said below.
        }

        panel.querySelector('[data-training-status]').textContent = 'That did not work. Reload the page and try again.';
    });
})();

// Drawing an area on a training photo: one drag draws a box; its corners go back as fractions of the photo.
window.wallTraining = {
    drawBoxes(surface, dotnet) {
        if (!surface || surface.dataset.boxes) {
            return;
        }

        surface.dataset.boxes = 'on';
        const box = document.createElement('div');
        box.className = 'area-drawing';
        surface.appendChild(box);
        let start = null;
        const at = event => {
            const r = surface.getBoundingClientRect();
            return [
                Math.min(1, Math.max(0, (event.clientX - r.left) / r.width)),
                Math.min(1, Math.max(0, (event.clientY - r.top) / r.height))
            ];
        };
        const show = end => {
            box.style.left = Math.min(start[0], end[0]) * 100 + '%';
            box.style.top = Math.min(start[1], end[1]) * 100 + '%';
            box.style.width = Math.abs(end[0] - start[0]) * 100 + '%';
            box.style.height = Math.abs(end[1] - start[1]) * 100 + '%';
        };
        surface.addEventListener('pointerdown', event => {
            if (surface.dataset.drawing !== 'on' || event.button !== 0) {
                return;
            }

            start = at(event);
            surface.setPointerCapture(event.pointerId);
            box.style.display = 'block';
            show(start);
            event.preventDefault();
        });
        surface.addEventListener('pointermove', event => start && show(at(event)));
        surface.addEventListener('pointercancel', () => {
            start = null;
            box.style.display = 'none';
        });
        surface.addEventListener('pointerup', event => {
            if (!start) {
                return;
            }

            const end = at(event);
            const from = start;
            start = null;
            box.style.display = 'none';
            if (Math.abs(end[0] - from[0]) > 0.01 && Math.abs(end[1] - from[1]) > 0.01) {
                dotnet.invokeMethodAsync('BoxDrawn', from[0], from[1], end[0], end[1]);
            }
        });
    }
};
