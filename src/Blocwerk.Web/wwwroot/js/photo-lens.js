/*
 * bwPhotoLens: the round magnifier over a photo. One for the whole app: the press and hold on a wall's photo
 * (viewport-gestures.js) shows it, and an editor shows it while a line is drawn.
 *
 *   const lens = bwPhotoLens.create({ quarterTurned });   quarterTurned(): the photo is drawn a quarter turn clockwise
 *   lens.show(img, x, y, options)                         x, y: the finger, in client px, like everywhere here
 *   lens.move(x, y, clearance)
 *   lens.hide()
 *   lens.shown()
 *
 * options, all of them optional:
 *   overlay      the svg over the photo that is copied into the magnifier
 *   live         a selector in that svg: the group that is copied again whenever it changes, for a line being drawn
 *   clearance    the brush's radius on the screen: the magnifier stands that much higher, and a brush wider than the
 *                magnifier needs none, so it is hidden
 *   photoWidth   (width on the screen, width of the file) => how wide the enlarged photo is; else the file's width times
 *                the person's own setting
 *   scan         where the wall has a 3D scan, show that instead (scan-lens-hook.js)
 *
 * It stands straight above the finger, always: never beside or below it, and it is not pushed back in at the screen's
 * edge, which cuts it off. To see more, the photo is pulled down; the models leave room for that (headroom in viewport.js,
 * and fullscreen-stage-model.js).
 */
window.bwPhotoLens = (function () {
    'use strict';

    const SIZE = 140;
    const GAP = 24;
    const MAG_DEFAULT = 2;
    const MAG_MIN = 1;
    const MAG_MAX = 16;
    // The setting is a number on a dial; a quarter of it is applied to the photo's own size.
    const MAG_SCALE = 0.25;

    function clamp(v, lo, hi) {
        return Math.max(lo, Math.min(hi, v));
    }

    /** The person's magnification, read each time, so a change on the profile page needs no reload. */
    function magnification() {
        try {
            const m = window.bwPrefs.getZoomLensMag();
            if (typeof m === 'number' && m >= MAG_MIN && m <= MAG_MAX) {
                return m * MAG_SCALE;
            }
        } catch (_) { /* no setting: the default */ }
        return MAG_DEFAULT * MAG_SCALE;
    }

    function build() {
        const el = document.createElement('div');
        el.className = 'bw-zoom-lens';
        el.style.cssText = 'position:fixed; z-index:2000; width:' + SIZE + 'px; height:' + SIZE + 'px; ' +
            'border-radius:50%; border:3px solid rgba(255,255,255,0.9); box-shadow:0 6px 24px rgba(0,0,0,0.45); ' +
            'overflow:hidden; background-repeat:no-repeat; background-color:#000; pointer-events:none; display:none;';
        document.body.appendChild(el);
        return el;
    }

    /**
     * A copy of the svg over the photo, as a layer of the magnifier. place() gives it the enlarged photo's size and origin,
     * so each outline lies on its hold. With `live`, that group follows the original; the rest is copied once.
     */
    function overlayCopy(host, source, live) {
        const copy = source.cloneNode(true);
        copy.style.position = 'absolute';
        copy.style.pointerEvents = 'none';
        host.appendChild(copy);
        const watcher = live ? new MutationObserver(follow) : null;

        function follow() {
            const from = source.querySelector(live);
            const to = copy.querySelector(live);
            if (from && to) {
                to.replaceWith(from.cloneNode(true));
            } else if (from) {
                copy.appendChild(from.cloneNode(true));
            } else if (to) {
                to.remove();
            }
        }

        if (watcher) {
            watcher.observe(source, { subtree: true, childList: true, attributes: true, characterData: true });
        }

        return {
            place: function (left, top, width, height) {
                copy.style.left = left + 'px';
                copy.style.top = top + 'px';
                copy.style.width = width + 'px';
                copy.style.height = height + 'px';
            },
            remove: function () {
                if (watcher) {
                    watcher.disconnect();
                }

                copy.remove();
            },
        };
    }

    function create(host) {
        let el = null;
        let img = null;
        let overlay = null;
        let options = {};
        let clearance = 0;

        function quarterTurned() {
            return !!(host && host.quarterTurned && host.quarterTurned());
        }

        /** A screen point as the viewer sees it, who holds the phone sideways while the photo is turned. */
        function asViewed(x, y) {
            return quarterTurned() ? { x: y, y: -x } : { x: x, y: y };
        }

        /** Where the finger is on the photo (shares of its width and height), and the enlarged photo's size. */
        function reading(x, y) {
            const r = img.getBoundingClientRect();
            if (!(r.width > 0 && r.height > 0)) {
                return null;
            }

            const turned = quarterTurned();
            const across = clamp((x - r.left) / r.width, 0, 1);
            const down = clamp((y - r.top) / r.height, 0, 1);
            const shown = turned ? r.height : r.width;
            const natural = img.naturalWidth > 0 ? img.naturalWidth : shown;
            const width = options.photoWidth ? options.photoWidth(shown, natural) : natural * magnification();
            const aspect = img.naturalWidth > 0 ? img.naturalHeight / img.naturalWidth : (turned ? r.width : r.height) / shown;
            return { fx: turned ? down : across, fy: turned ? 1 - across : down, width: width, height: width * aspect };
        }

        // The press as scan-lens-hook.js takes it. The finger as the viewer sees it, so the 3D picture tilts the way it goes.
        function scanPoint(x, y) {
            const at = reading(x, y);
            const finger = asViewed(x, y);
            return at && { fx: at.fx, fy: at.fy, photoWidth: at.width, x: finger.x, y: finger.y };
        }

        function update(x, y) {
            const at = reading(x, y);
            if (!at) {
                return;
            }

            const left = (SIZE / 2) - (at.fx * at.width);
            const top = (SIZE / 2) - (at.fy * at.height);
            el.style.backgroundSize = at.width + 'px ' + at.height + 'px';
            el.style.backgroundPosition = left + 'px ' + top + 'px';
            if (overlay) {
                overlay.place(left, top, at.width, at.height);
            }

            place(x, y);
        }

        // Reckoned the viewer's way up, and turned back at the end.
        function place(x, y) {
            const half = SIZE / 2;
            const turned = quarterTurned();
            const finger = asViewed(x, y);
            const up = finger.y - clearance - GAP - half;
            const centre = turned ? { x: -up, y: finger.x } : { x: finger.x, y: up };
            el.style.left = (centre.x - half) + 'px';
            el.style.top = (centre.y - half) + 'px';
            el.style.transform = turned ? 'rotate(90deg)' : '';
            el.style.display = clearance > half ? 'none' : 'block';
        }

        function hide() {
            if (!img) {
                return;
            }

            if (overlay) {
                overlay.remove();
                overlay = null;
            }

            if (options.scan && window.bwScanLens) {
                window.bwScanLens.close();
            }

            el.style.display = 'none';
            img = null;
        }

        return {
            shown: function () { return !!img; },
            hide: hide,
            show: function (photo, x, y, how) {
                hide();
                el = el || build();
                img = photo;
                options = how || {};
                clearance = options.clearance || 0;
                el.style.backgroundImage = 'url("' + (img.currentSrc || img.src) + '")';
                overlay = options.overlay ? overlayCopy(el, options.overlay, options.live) : null;
                update(x, y);
                const point = options.scan && window.bwScanLens ? scanPoint(x, y) : null;
                if (point) {
                    window.bwScanLens.open(el, img, SIZE, point);
                }
            },
            // Where a 3D scan shows, a move tilts it; else the magnifier follows the finger.
            move: function (x, y, brush) {
                if (!img) {
                    return;
                }

                clearance = brush === undefined ? clearance : brush;
                const point = options.scan && window.bwScanLens ? scanPoint(x, y) : null;
                if (!point || !window.bwScanLens.move(point)) {
                    update(x, y);
                }
            },
        };
    }

    return { create: create };
})();
