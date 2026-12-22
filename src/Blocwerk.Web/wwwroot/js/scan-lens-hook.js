/*
 * Turns the photo magnifier (viewport-gestures.js) into 3D where the wall has a scan mesh. The magnifier opens at once
 * with the photo, as always; the 3D picture of the same spot fades in over it when it is ready, and from then on moving
 * the finger tilts it. Anything missing or failing leaves the photo magnifier.
 *
 * The panel says it has a mesh by data-bw-lens (the scan-view route) and data-bw-lens-panel on its .scan-zoom-layer.
 * On a boulder page (data-lens-overlay) the photo magnifier shows the boulder's marked holds; the 3D picture draws the
 * same outlines, read here from the page's hold overlay, in its colours and widths. Where the 3D picture does not show
 * (a face without a lens camera), the photo magnifier with its marks stays.
 */
(function () {
    'use strict';

    const REST_MS = 200;       // the finger rests this long before 3D is looked up
    const RELEASE_MS = 30000;  // the 3D memory is kept this long after the last use
    const FADE_MS = 260;       // the 3D canvas fades in over this long (scan-zoom.css, .bw-scan-lens)
    const TILT_PER_PX = 0.012;
    const SAMPLE_STEP = 0.2;   // overlay units (a hundredth of the photo) between two points of a mark's outline
    const SHAPES = 'path, polygon, polyline, circle, ellipse, rect';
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

        // Three logs an error if it has to create a context and WebGL2 is unavailable.
        const picture = document.createElement('canvas');
        const context = picture.getContext('webgl2', { alpha: true, antialias: true });
        if (!context) {
            return null;
        }

        const module = await importModule();
        const base = url.replace(/scan-view$/, 'a/');
        return module.createScanLens({ picture, context, view, panel, fileUrl: function (sha) { return base + sha; } });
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
            const span = s.size / at.photoWidth * crop[2] * cfg.width;
            s.marks = s.marks || overlayMarks(s.editor, cfg);
            const shown = await made.show({
                px: (crop[0] + at.fx * crop[2]) * cfg.width, py: (crop[1] + at.fy * crop[3]) * cfg.height,
                span: span, size: s.size, marks: s.marks, unit: s.size / span * crop[2] * cfg.width / 100,
                current: function () { return session === s && s.point === at; },
            });
            if (shown && session === s && s.point === at) {
                s.made = made;
                s.element.appendChild(made.canvas);
                // The 3D picture draws the marks itself; the photo's marks would show through where it has no mesh. They
                // go once the canvas has faded in, so they do not blink out before it is there.
                s.photoMarks = s.element.querySelector ? s.element.querySelector('svg.hold-overlay') : null;
                requestAnimationFrame(function () {
                    if (session !== s) {
                        return; // closed within this frame: the canvas is off the page and must not stay 'shown'
                    }

                    made.canvas.classList.add('shown');
                    if (s.photoMarks) {
                        setTimeout(function () {
                            if (session === s && s.photoMarks) {
                                s.photoMarks.style.visibility = 'hidden';
                            }
                        }, FADE_MS);
                    }
                });
            }
        } catch (error) {
            console.warn('The 3D magnifier is not available:', error);
        }
    }

    /**
     * The marks of a boulder page, as its hold overlay draws them: every outline in photo pixels of the photo the scan
     * was made for (`cfg`), with the overlay's own stroke. None off a boulder page.
     */
    function overlayMarks(editor, cfg) {
        const svg = editor.dataset.lensOverlay ? editor.querySelector('svg.hold-overlay') : null;
        const toScreen = svg && svg.getScreenCTM && svg.getScreenCTM();
        if (!toScreen) {
            return [];
        }

        const back = toScreen.inverse(), crop = cfg.crop || [0, 0, 1, 1], marks = [];
        const toPhoto = function (p) {
            return [(crop[0] + p[0] / 100 * crop[2]) * cfg.width, (crop[1] + p[1] / 100 * crop[3]) * cfg.height];
        };
        svg.querySelectorAll(SHAPES).forEach(function (shape) {
            const style = getComputedStyle(shape), mark = markStyle(shape, style, svg);
            if (mark && !shape.closest('.heat-badge') && shape.getScreenCTM()) {
                mark.rings = sample(shape, back.multiply(shape.getScreenCTM())).map(function (ring) { return ring.map(toPhoto); });
                marks.push(mark);
            }
        });
        return marks;
    }

    /** How the overlay strokes and fills the shape, or null when it draws nothing. */
    function markStyle(shape, style, svg) {
        const stroke = painted(style.stroke) ? style.stroke : null, fill = painted(style.fill) ? style.fill : null;
        let opacity = 1;
        for (let node = shape; node && node !== svg; node = node.parentNode) {
            opacity *= parseFloat(getComputedStyle(node).opacity);
        }

        if ((!stroke && !fill) || style.display === 'none' || style.visibility === 'hidden' || !(opacity > 0)) {
            return null;
        }

        return {
            stroke: stroke, fill: fill, opacity: opacity, width: parseFloat(style.strokeWidth) || 1,
            strokeOpacity: parseFloat(style.strokeOpacity), fillOpacity: parseFloat(style.fillOpacity),
            scales: style.vectorEffect !== 'non-scaling-stroke',
            dash: style.strokeDasharray && style.strokeDasharray !== 'none' ? style.strokeDasharray.split(/[\s,]+/).map(parseFloat) : [],
            blur: /^blur\(/.test(style.filter || '') ? parseFloat(style.filter.slice(5)) || 0 : 0,
        };
    }

    function painted(paint) {
        return !!paint && paint !== 'none' && paint !== 'transparent' && !/rgba\([^)]*,\s*0\)$/.test(paint);
    }

    /** Points along the shape in overlay units (0 to 100); a jump starts a new ring (a hole of the outline). */
    function sample(shape, m) {
        const length = shape.getTotalLength(), steps = Math.min(400, Math.max(12, Math.ceil(length / SAMPLE_STEP)));
        const step = length / steps, rings = [[]];
        for (let i = 0; i <= steps; i++) {
            const p = shape.getPointAtLength(i * step), u = m.a * p.x + m.c * p.y + m.e, v = m.b * p.x + m.d * p.y + m.f;
            const ring = rings[rings.length - 1], last = ring[ring.length - 1];
            if (last && Math.hypot(u - last[0], v - last[1]) > step * 3) {
                rings.push([]);
            }

            rings[rings.length - 1].push([u, v]);
        }

        return rings;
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
            const editor = photo.closest('.photo-editor, .bw-stage-world');
            const layer = editor && editor.querySelector('.scan-zoom-layer[data-bw-lens]');
            if (layer) {
                clearTimeout(releaseTimer);
                session = { element: element, editor: editor, layer: layer, size: size, made: null, point: null, timer: 0, marks: null };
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

            if (session.photoMarks) {
                session.photoMarks.style.visibility = '';
            }

            session = null;
            clearTimeout(releaseTimer);
            releaseTimer = setTimeout(drop, RELEASE_MS);
        },

        /** For tests. */
        useModule: function (load) { importModule = load; },

        /** For tests: the marks of a boulder page's overlay, as the 3D picture gets them. */
        marksOf: function (editor, cfg) { return overlayMarks(editor, cfg); },
    };
})();
