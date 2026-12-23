/*
 * Poster frames for beta videos.
 *
 * WHY IN THE BROWSER: the runtime image (see docker/Dockerfile) has no ffmpeg, and adding one just
 * to grab a single frame would drag a large native dependency into the deploy. The browser already
 * has a video decoder, so the file the user just picked is decoded there and one frame is handed
 * back as a small JPEG; the server stores it verbatim next to the clip.
 *
 * Everything here fails soft: if the browser cannot decode the container (an iPhone .mov that
 * Chrome won't touch, say) it returns null, the upload still goes through, and the tile falls back
 * to a placeholder rather than blocking the user over a thumbnail.
 */
window.blocwerkBetaVideo = {
    /**
     * Decodes the file currently selected in the given <input type="file"> and returns a base64
     * JPEG of a frame near the start, or null.
     */
    async captureThumbnail(inputId, maxEdge) {
        const input = document.getElementById(inputId);
        const file = input && input.files && input.files[0];
        if (!file) {
            return null;
        }

        const url = URL.createObjectURL(file);
        try {
            return await grabFrame(url, maxEdge || 480);
        } catch (e) {
            return null;
        } finally {
            URL.revokeObjectURL(url);
        }
    },

    /**
     * Streams the selected clip to the upload endpoint via XHR (so large files never travel over
     * the SignalR circuit), attaching a poster frame. Reports progress back to .NET and resolves
     * to { ok, error }. Once the bytes are sent the request stays open while the server transcodes,
     * which is surfaced as the "processing" phase. The page does not reload itself meanwhile (edit-guard.js).
     */
    async upload(inputId, url, dotNetRef, maxEdge) {
        const input = document.getElementById(inputId);
        const file = input && input.files && input.files[0];
        if (!file) {
            return { ok: false, error: 'No file selected.' };
        }

        const release = window.bwEditGuard.hold('upload');
        try {
            return await sendClip(file, url, dotNetRef, maxEdge);
        } finally {
            release();
        }
    },

    /** Plays a clip from the start. Called when the lightbox opens so a tap goes straight to video. */
    play(element) {
        if (!element) {
            return;
        }

        try {
            element.currentTime = 0;
            const started = element.play();
            if (started && typeof started.catch === 'function') {
                // Autoplay may be refused (no user gesture, low power mode). The controls are
                // visible either way, so a refusal is not worth surfacing.
                started.catch(() => { });
            }
        } catch (e) {
            /* same reasoning as above */
        }
    }
};

/** upload()'s request: the poster frame first, then the clip. */
async function sendClip(file, url, dotNetRef, maxEdge) {
    const form = new FormData();
    form.append('file', file, file.name);
    form.append('fileName', file.name);

    try {
        const objUrl = URL.createObjectURL(file);
        try {
            // Hard-bound the poster step: a large 4K clip can take a long time to decode a frame
            // (or never fire on an unsupported codec). Past a few seconds we skip the poster and
            // upload anyway — the server tolerates a missing thumbnail and the tile falls back —
            // so the "Optimising…" state can never hang here.
            const thumb = await posterFrameBounded(objUrl, maxEdge || 480, 4000);
            if (thumb) {
                form.append('thumbnail', base64ToBlob(thumb, 'image/jpeg'), 'thumb.jpg');
            }
        } finally {
            URL.revokeObjectURL(objUrl);
        }
    } catch (e) {
        // A missing poster frame never blocks the upload.
    }

    return await new Promise((resolve) => {
        const xhr = new XMLHttpRequest();
        xhr.open('POST', url, true);
        // Upload + server transcode can take minutes for a large clip. Keep this just under the
        // .NET interop budget so a real stall resolves here with a clear message rather than a
        // generic interop cancellation.
        xhr.timeout = 15 * 60 * 1000;

        xhr.upload.onprogress = (e) => {
            if (e.lengthComputable && dotNetRef) {
                const pct = Math.round((e.loaded / e.total) * 100);
                dotNetRef.invokeMethodAsync('OnUploadProgress', pct, pct >= 100 ? 'processing' : 'uploading');
            }
        };

        xhr.onload = () => {
            const ok = xhr.status >= 200 && xhr.status < 300;
            resolve({ ok, error: ok ? null : (xhr.responseText || ('Upload failed (HTTP ' + xhr.status + ').')) });
        };
        xhr.onerror = () => resolve({ ok: false, error: 'Network error during upload.' });
        xhr.ontimeout = () => resolve({ ok: false, error: 'Upload timed out — try a shorter clip or a faster connection.' });
        // The browser cancelled it (its stop button): neither an error nor a timeout.
        xhr.onabort = () => resolve({ ok: false, error: 'The upload was stopped.' });
        xhr.send(form);
    });
}

/**
 * grabFrame, but guaranteed to settle within timeoutMs. On a slow decode (large 4K files) or a
 * grabFrame that never resolves, this resolves null so the upload proceeds without a poster rather
 * than hanging. Timers are always cleared and the promise settles exactly once.
 */
function posterFrameBounded(url, maxEdge, timeoutMs) {
    return new Promise((resolve) => {
        let settled = false;
        const finish = (value) => {
            if (!settled) {
                settled = true;
                clearTimeout(timer);
                resolve(value);
            }
        };

        const timer = setTimeout(() => finish(null), timeoutMs);
        grabFrame(url, maxEdge).then((value) => finish(value), () => finish(null));
    });
}

function base64ToBlob(base64, contentType) {
    const bytes = atob(base64);
    const buffer = new Uint8Array(bytes.length);
    for (let i = 0; i < bytes.length; i++) {
        buffer[i] = bytes.charCodeAt(i);
    }
    return new Blob([buffer], { type: contentType });
}

function grabFrame(url, maxEdge) {
    return new Promise((resolve, reject) => {
        const video = document.createElement('video');
        video.muted = true;
        video.playsInline = true;
        video.preload = 'metadata';
        video.crossOrigin = 'anonymous';

        // A clip that never fires loadeddata (unsupported codec, corrupt file) would otherwise
        // leave the upload waiting forever. The upload path bounds this more tightly still
        // (see posterFrameBounded); this is the backstop for any direct caller.
        const timer = setTimeout(() => cleanup(null), 5000);

        function cleanup(result, error) {
            clearTimeout(timer);
            video.removeAttribute('src');
            video.load();
            if (error) {
                reject(error);
            } else {
                resolve(result);
            }
        }

        video.addEventListener('error', () => cleanup(null));

        video.addEventListener('loadeddata', () => {
            // Seek a little way in: the very first frame of a phone recording is often black or
            // still auto-exposing. Stay inside the clip for the ones shorter than that.
            const target = Math.min(0.5, (video.duration || 1) / 4);
            if (Number.isFinite(target) && target > 0 && video.currentTime < target) {
                video.currentTime = target;
            } else {
                draw();
            }
        });

        video.addEventListener('seeked', draw);

        function draw() {
            try {
                const w = video.videoWidth;
                const h = video.videoHeight;
                if (!w || !h) {
                    cleanup(null);
                    return;
                }

                const scale = Math.min(1, maxEdge / Math.max(w, h));
                const canvas = document.createElement('canvas');
                canvas.width = Math.max(1, Math.round(w * scale));
                canvas.height = Math.max(1, Math.round(h * scale));
                canvas.getContext('2d').drawImage(video, 0, 0, canvas.width, canvas.height);

                const dataUrl = canvas.toDataURL('image/jpeg', 0.7);
                const comma = dataUrl.indexOf(',');
                cleanup(comma < 0 ? null : dataUrl.slice(comma + 1));
            } catch (e) {
                // Tainted canvas or a decoder that produced no frame: no thumbnail, no failure.
                cleanup(null);
            }
        }

        video.src = url;
    });
}
