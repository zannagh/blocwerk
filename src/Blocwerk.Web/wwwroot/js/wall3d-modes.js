// Viewing modes of the 3D wall view (wall3d.js):
//   schematic — plain plywood facets with every hold as its coloured outline slab (no imagery);
//   photos    — the rectified per-facet photos, with the holds' traced outlines drawn over them;
//   photoreal — the captured Gaussian splat (wall3d-splat.js) instead of the modelled wall.
// Photos needs facet textures and photo-real a splat; a mode without its imagery is not offered.
import { describeShaderFailure } from './wall3d-splat-safe.js';
import { PhotoRealCancelledError, PhotoRealTooLargeError, PhotoRealUnsupportedError } from './wall3d-splat-fetch.js';

export const MODE_LABELS = { schematic: 'Schematic', photos: 'Photos', photoreal: 'Photo-real' };

/** The modes this view can show, in switch order. */
export function availableModes(view, photoRealAvailable) {
    const modes = ['schematic'];
    if ((view.textures || []).length > 0) modes.push('photos');
    if (photoRealAvailable) modes.push('photoreal');
    return modes;
}

/** `?mode=` style names, forgiving about case and the "photo-real" spelling; null when unknown. */
export function normalizeMode(name) {
    const key = String(name || '').toLowerCase().replace(/[^a-z]/g, '');
    return MODE_LABELS[key] ? key : null;
}

/** The line shown when the switch to photo-real failed with `err`. */
function failureText(err) {
    if (err instanceof PhotoRealTooLargeError) return err.message;
    return err instanceof PhotoRealUnsupportedError
        ? 'This device cannot show the photo-real view (its graphics are too limited).'
        : 'The photo-real view could not be loaded.';
}

/**
 * Switches the scene between modes. `parts`: { textures, slabs: [lit, dim], outlines, photos } (`photos`:
 * the lazy facet photos, wall3d-photos.js, loaded on the first switch to Photos). `photo` is the
 * photo-real controller; `ui` gets setMode(mode, loading) and say(text); `request` asks for a frame;
 * `onMode(mode)` runs once a mode shows (the photo-real hold overlay, wall3d-overlay.js).
 * While photo-real loads, picking another mode cancels the load (`photo.cancel()`).
 */
export function createModeController({ modes, parts, photo, ui, request, onMode }) {
    let mode = null;
    let pending = Promise.resolve();
    let photoLoading = false;
    let photosAsked = false;

    function showModelled(name) {
        parts.textures.visible = name === 'photos';
        parts.outlines.visible = name === 'photos';
        for (const s of parts.slabs) s.visible = name === 'schematic';
        if (name === 'photos' && !photosAsked && parts.photos) {
            photosAsked = true;
            // Starting in Photos: the first-visit gesture hint stays; a later switch says it is loading.
            const quiet = mode === null;
            if (!quiet) ui.say('Loading the photos…');
            parts.photos.load().then(failed => {
                if (mode !== 'photos') return;
                if (failed > 0) ui.say('Some wall photos could not be loaded.');
                else if (!quiet) ui.hideHint(false);
            });
        }
    }

    async function showPhotoReal(previous) {
        ui.setMode('photoreal', true);
        if (!photo.loaded) ui.say('Loading the photo-real view…');
        photoLoading = true;
        try {
            const instead = await photo.setActive(true);
            if (instead) ui.say(instead);
            else ui.hideHint();
            return true;
        } catch (err) {
            if (err instanceof PhotoRealCancelledError) {
                ui.hideHint(false);
            } else {
                ui.say(failureText(err));
                console.warn('wall3d: photo-real view failed', err);
            }
            ui.setMode(previous, false);
            request();
            return false;
        } finally {
            photoLoading = false;
        }
    }

    async function switchTo(name) {
        const previous = mode;
        if (name === 'photoreal') {
            if (!await showPhotoReal(previous)) return;
        } else {
            await photo.setActive(false);
            showModelled(name);
        }
        mode = name;
        onMode?.(name);
        ui.setMode(name, false);
        request();
    }

    return {
        get mode() { return mode; },
        /**
         * The photo-real view cannot go on (shader error, or its context lost for good): drops it,
         * falls back to Schematic and says so quietly, instead of leaving a black canvas. `shader`:
         * the failing program's numbered source, for the diagnostics beacon.
         */
        fail(message, reason, shader) {
            const showing = mode === 'photoreal';
            // a switch still loading it now throws instead; a mesh with the splat behind it names its own line
            const instead = photo.fail(reason, shader);
            if (!showing) return pending;
            pending = pending.then(() => {
                showModelled('schematic');
                mode = 'schematic';
                onMode?.(mode);
                ui.setMode(mode, false);
                ui.say(instead || message);
                request();
            });
            return pending;
        },
        /** Switches to `name` (ignored when not offered); calls queue so a double tap cannot interleave. */
        set(name) {
            const next = normalizeMode(name);
            if (!next || !modes.includes(next)) return pending;
            if (photoLoading) {
                if (next === 'photoreal') return pending;
                photo.cancel();                   // another mode picked while photo-real loads
            } else if (next === mode) {
                return pending;
            }
            pending = pending.then(() => switchTo(next));
            return pending;
        },
    };
}

/** What the viewer is told when the photo-real view cannot go on (a quiet note, not an alarm). */
export const PHOTO_REAL_FAILED = 'Photo-real is not available on this device right now, so the view shows Schematic.';

/**
 * Keeps render failures from leaving a black canvas. A lost WebGL context (iOS Safari drops it when
 * a frame is too heavy or the tab too big; three.js keeps it restorable) is the photo-real view's to
 * recover from (`photo.contextLost` / `contextRestored`, wall3d-splat.js: it resumes a level lower);
 * a shader that does not compile on this GPU is retried once on Spark's plainest path
 * (`photo.retrySimple`), then falls back to Schematic with a note (`modes.fail`).
 * `request` asks for a frame once the context is back. Returns `dispose()`.
 */
export function watchRenderFailures(renderer, modes, request, photo) {
    const canvas = renderer.domElement;
    const onLost = event => {
        console.warn('wall3d: WebGL context lost');
        event.preventDefault();
        photo.contextLost(event);
    };
    const onRestored = () => {
        photo.contextRestored();
        request();
    };
    canvas.addEventListener('webglcontextlost', onLost);
    canvas.addEventListener('webglcontextrestored', onRestored);
    renderer.debug.onShaderError = (gl, program, vertexShader, fragmentShader) => {
        const failure = describeShaderFailure(gl, program, vertexShader, fragmentShader);
        console.error('wall3d: shader failed to compile', failure.log);
        if (photo.retrySimple(failure)) return;
        modes.fail(PHOTO_REAL_FAILED, `shader: ${failure.log}`, failure.source);
    };
    return {
        dispose() {
            canvas.removeEventListener('webglcontextlost', onLost);
            canvas.removeEventListener('webglcontextrestored', onRestored);
            renderer.debug.onShaderError = null;
        },
    };
}
