/*
 * Turns the photo magnifier (viewport-gestures.js) into 3D where the wall has a scan mesh. The magnifier opens at once
 * with the photo, as always; the 3D picture of the same spot fades in over it when it is ready, and from then on moving
 * the finger tilts it. Anything missing or failing leaves the photo magnifier.
 *
 * The panel says it has a mesh by data-bw-lens (the scan-view route) and data-bw-lens-panel on its .scan-zoom-layer.
 * Not on boulder pages: there the magnifier shows the marked holds (data-lens-overlay).
 */
(function () {
    'use strict';

    const REST_MS = 200;       // the finger rests this long before 3D is looked up
    const RELEASE_MS = 30000;  // the 3D memory is kept this long after the last use
    const TILT_PER_PX = 0.012;
    const MODULE = new URL('scan-lens.js', document.currentScript ? document.currentScript.src : document.baseURI).href;

    let importModule = function () { return import(MODULE); };
    let session = null;   // the press being magnified
    let lens = null;      // { key, promise }
    let releaseTimer = 0;

    function drop() {
        const old = lens;
        lens = null;
        if (old) {
            old.promise.then(function (made) { if (made) { made.dispose(); } }, function () { });
        }
    }

    async function make(url, panelId) {
        const response = await fetch(url, { credentials: 'same-origin' });
        if (!response.ok) {
            return null;
        }

        const view = await response.json();
        const panel = view.panels.find(function (p) { return p.panelId === panelId; });
        if (!view.mesh || !panel || !panel.camera) {
            return null;
        }

        const module = await importModule();
        const base = url.replace(/scan-view$/, 'a/');
        return module.createScanLens({ view: view, panel: panel, fileUrl: function (sha) { return base + sha; } });
    }

    function lensFor(layer) {
        const key = layer.dataset.bwLens + ' ' + layer.dataset.bwLensPanel + ' ' + layer.dataset.bwScan;
        if (!lens || lens.key !== key) {
            drop();
            const mine = { key: key, promise: make(layer.dataset.bwLens, layer.dataset.bwLensPanel) };
            lens = mine;
            mine.promise.catch(function () {
                if (lens === mine) {
                    lens = null; // the next press tries again
                }
            });
        }

        return lens.promise;
    }

    async function lookUp(s) {
        try {
            const made = await lensFor(s.layer);
            if (!made || session !== s) {
                return;
            }

            // The camera belongs to the photo the scan was made for; a cropped photo is the part `crop` of it.
            const cfg = JSON.parse(s.layer.dataset.bwScan), at = s.point, crop = cfg.crop || [0, 0, 1, 1];
            const shown = await made.show({
                px: (crop[0] + at.fx * crop[2]) * cfg.width, py: (crop[1] + at.fy * crop[3]) * cfg.height,
                span: s.size / at.photoWidth * crop[2] * cfg.width, size: s.size,
                current: function () { return session === s && s.point === at; },
            });
            if (shown && session === s && s.point === at) {
                s.made = made;
                s.element.appendChild(made.canvas);
                requestAnimationFrame(function () { made.canvas.classList.add('shown'); });
            }
        } catch (error) {
            console.warn('The 3D magnifier is not available:', error);
        }
    }

    /** The press point changed while the magnifier still shows the photo: look again once the finger rests. */
    function place(s, point) {
        s.point = point;
        clearTimeout(s.timer);
        s.timer = setTimeout(function () { lookUp(s); }, REST_MS);
    }

    window.bwScanLens = {
        /** The magnifier opened. `point`: { fx, fy (share of the photo), photoWidth (px in the magnifier), x, y }. */
        open: function (element, photo, size, point) {
            this.close();
            const editor = photo.closest('.photo-editor');
            const layer = editor && !editor.dataset.lensOverlay && editor.querySelector('.scan-zoom-layer[data-bw-lens]');
            if (layer) {
                clearTimeout(releaseTimer);
                session = { element: element, layer: layer, size: size, made: null, point: null, timer: 0 };
                place(session, point);
            }
        },

        /** The finger moved. True when the move tilted the 3D picture, so the magnifier stays where it is. */
        move: function (point) {
            if (!session) {
                return false;
            }

            if (!session.made) {
                place(session, point);
                return false;
            }

            session.made.tilt((point.x - session.point.x) * TILT_PER_PX, (point.y - session.point.y) * TILT_PER_PX);
            return true;
        },

        close: function () {
            if (!session) {
                return;
            }

            clearTimeout(session.timer);
            if (session.made) {
                session.made.canvas.classList.remove('shown');
                session.made.canvas.remove();
            }

            session = null;
            clearTimeout(releaseTimer);
            releaseTimer = setTimeout(drop, RELEASE_MS);
        },

        /** For tests. */
        useModule: function (load) { importModule = load; },
    };
})();
