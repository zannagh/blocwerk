/*
 * Scan zoom: turns a zoomed panel photo gradually into sharper imagery of the wall's 3D scan.
 *
 * The scan was rendered beforehand from the panel photo's own camera, so a tile lies at a fixed rectangle of the
 * photo and the hold overlay above stays on it. Where the scan has no good data the tile is transparent and the
 * photo shows through. A layer describes itself in data-bw-scan (JSON):
 *   { "base": "/api/walls/{w}/a/", "width": 4032, "height": 3024, "tile": 1536, "fade": [1.5, 3],
 *     "levels": { "1": { "0_0": "<sha>", … }, "2": {…}, "4": {…} } }
 * Tile `col_row` of level L covers `tile / L` photo pixels from (col, row) * tile / L. A level lacks the tiles where it
 * has no data; there the next coarser level that has one shows instead.
 * A cropped panel photo adds "crop": [left, top, width, height], where it lies in the photo the tiles were made for (as
 * shares of it). The tiles then sit in a frame of that whole photo, placed so the crop covers the layer.
 *
 * Passive like hybrid-zoom.js: it takes no pointer events and never writes the viewport transform. It reads the
 * zoom from the viewport's model and watches the content layer's style, so the fade follows a pinch live.
 *
 * The full screen (fullscreen-stage.js) turns the photo by a quarter on a phone held upright: rectangles are then read
 * the way the photo stands (standing()).
 */
(function () {
    'use strict';

    const PAD = 0.2;          // also load this share of the visible size on each side
    const SHARP = 1.15;       // a level serves up to this many device px per its own px
    const ZOOM_MAX = 12;      // SCROLL_ZOOM_MAX in viewport.js
    const states = new WeakMap();
    let enabled = true;
    let frame = 0;

    function stateOf(layer) {
        let st = states.get(layer);
        if (!st || st.source !== layer.dataset.bwScan) {
            layer.replaceChildren();
            const cfg = JSON.parse(layer.dataset.bwScan);
            const names = {};
            Object.keys(cfg.levels).forEach(function (l) { names[l] = new Map(Object.entries(cfg.levels[l])); });
            st = { source: layer.dataset.bwScan, cfg: cfg, names: names, boxes: {}, frame: frameOf(layer, cfg.crop) };
            states.set(layer, st);
        }

        return st;
    }

    /** The element the level boxes go in: the layer itself, or for a crop a frame of the whole photo around it. */
    function frameOf(layer, crop) {
        if (!crop) {
            return layer;
        }

        const el = document.createElement('div');
        el.className = 'scan-zoom-frame';
        el.style.left = (-crop[0] / crop[2] * 100) + '%';
        el.style.top = (-crop[1] / crop[3] * 100) + '%';
        el.style.width = (100 / crop[2]) + '%';
        el.style.height = (100 / crop[3]) + '%';
        layer.appendChild(el);
        return el;
    }

    /** The whole photo's rectangle on screen, from the shown photo's (which is the crop of it, if any). */
    function wholeRect(cfg, rect) {
        const c = cfg.crop || [0, 0, 1, 1], width = rect.width / c[2], height = rect.height / c[3];
        const left = rect.left - c[0] * width, top = rect.top - c[1] * height;
        return { left: left, top: top, width: width, height: height };
    }

    /**
     * The fade counts from the zoom the photo opens at (`base`, the wall editor's; else 1, the whole photo), so that it
     * opens as the plain photo. However high that is, the sharp picture is complete by the largest zoom there is.
     */
    function strengthAt(cfg, zoom, base) {
        const end = Math.min(cfg.fade[1] * base, ZOOM_MAX), start = Math.min(cfg.fade[0] * base, (base + end) / 2);
        const t = Math.min(1, Math.max(0, (zoom - start) / (end - start || 1)));
        return enabled ? t * t * (3 - 2 * t) : 0;
    }

    function levelFor(st, devicePerPhotoPx) {
        const levels = Object.keys(st.names).map(Number).sort(function (a, b) { return a - b; });
        return levels.find(function (l) { return devicePerPhotoPx <= l * SHARP; }) || levels[levels.length - 1];
    }

    /** A rectangle on screen as the photo sees it: `turned` is a photo drawn a quarter turn clockwise. */
    function standing(r, turned) {
        return turned
            ? { left: r.top, right: r.bottom, top: -r.right, bottom: -r.left, width: r.bottom - r.top, height: r.right - r.left }
            : r;
    }

    /** The visible part of the shown photo, padded, in pixels of the whole photo; null when off screen. */
    function visibleArea(cfg, viewport, rect, whole, turned) {
        const v = standing(viewport.getBoundingClientRect(), turned);
        const screen = standing({ left: 0, top: 0, right: window.innerWidth, bottom: window.innerHeight }, turned);
        const x0 = Math.max(v.left, rect.left, screen.left), y0 = Math.max(v.top, rect.top, screen.top);
        const x1 = Math.min(v.right, rect.right, screen.right);
        const y1 = Math.min(v.bottom, rect.bottom, screen.bottom);
        if (x1 <= x0 || y1 <= y0) {
            return null;
        }

        const k = cfg.width / whole.width, px = (x1 - x0) * PAD, py = (y1 - y0) * PAD;
        return {
            x0: (x0 - px - whole.left) * k, y0: (y0 - py - whole.top) * k,
            x1: (x1 + px - whole.left) * k, y1: (y1 + py - whole.top) * k,
        };
    }

    /** Every tile place of the level over the area, whether the level has a tile there or not. */
    function placesIn(st, level, area) {
        const span = st.cfg.tile / level, out = [];
        for (let row = Math.max(0, Math.floor(area.y0 / span)); row * span < Math.min(area.y1, st.cfg.height); row++) {
            for (let col = Math.max(0, Math.floor(area.x0 / span)); col * span < Math.min(area.x1, st.cfg.width); col++) {
                out.push({ name: col + '_' + row, x: col * span, y: row * span,
                    w: Math.min(span, st.cfg.width - col * span), h: Math.min(span, st.cfg.height - row * span) });
            }
        }

        return out;
    }

    /**
     * The tiles to show, per level: the wanted level's over the area, and where it has none a coarser level's, down to
     * level 1. Without this a finer level would drop the coarser data under its gaps.
     */
    function plan(st, level, area) {
        const levels = Object.keys(st.names).map(Number).filter(function (l) { return l <= level; })
            .sort(function (a, b) { return b - a; });
        const out = new Map();
        let gaps = [area];
        levels.forEach(function (l) {
            const wanted = new Map(), next = [];
            gaps.forEach(function (gap) {
                placesIn(st, l, gap).forEach(function (t) {
                    if (st.names[l].has(t.name)) {
                        wanted.set(t.name, t);
                    } else {
                        next.push({ x0: Math.max(gap.x0, t.x), y0: Math.max(gap.y0, t.y),
                            x1: Math.min(gap.x1, t.x + t.w), y1: Math.min(gap.y1, t.y + t.h) });
                    }
                });
            });
            if (wanted.size) {
                out.set(l, Array.from(wanted.values()));
            }

            gaps = next;
        });
        return out;
    }

    /** The container of one level's images; finer levels lie above coarser ones. */
    function boxOf(st, level) {
        if (!st.boxes[level]) {
            const el = document.createElement('div');
            el.dataset.level = level;
            const above = Array.from(st.frame.children).find(function (c) { return Number(c.dataset.level) > level; });
            st.frame.insertBefore(el, above || null);
            st.boxes[level] = { el: el, tiles: new Map() };
        }

        return st.boxes[level];
    }

    function tileImage(st, level, t) {
        const img = document.createElement('img');
        img.alt = '';
        img.draggable = false;
        img.style.left = (t.x / st.cfg.width * 100) + '%';
        img.style.top = (t.y / st.cfg.height * 100) + '%';
        img.style.width = (t.w / st.cfg.width * 100) + '%';
        img.style.height = (t.h / st.cfg.height * 100) + '%';
        img.onload = function () {
            img.classList.add('loaded');
            refresh();
        };
        img.onerror = function () {
            img.classList.add('failed');
            setTimeout(refresh, 0);
        };
        img.src = st.cfg.base + st.names[level].get(t.name);
        return img;
    }

    /** Adds the level's wanted images that are missing; true once all of them are loaded. */
    function fill(st, level, wanted) {
        const box = boxOf(st, level);
        wanted.forEach(function (t) {
            if (!box.tiles.has(t.name)) {
                const img = tileImage(st, level, t);
                box.tiles.set(t.name, img);
                box.el.appendChild(img);
            }
        });
        return wanted.every(function (t) {
            const img = box.tiles.get(t.name);
            return img.classList.contains('loaded') || img.classList.contains('failed');
        });
    }

    /** Once the plan is complete, drops every image outside it; until then the others stand in. */
    function prune(st, wanted) {
        Object.keys(st.boxes).forEach(function (l) {
            const keep = new Set((wanted.get(Number(l)) || []).map(function (t) { return t.name; }));
            if (!keep.size) {
                st.boxes[l].el.remove();
                delete st.boxes[l];
                return;
            }

            st.boxes[l].tiles.forEach(function (img, name) {
                if (!keep.has(name)) {
                    img.remove();
                    st.boxes[l].tiles.delete(name);
                }
            });
        });
    }

    function clear(st) {
        st.frame.replaceChildren();
        st.boxes = {};
    }

    function evaluate(layer) {
        const viewport = layer.closest('.photo-viewport, .picker-viewport, .bw-stage-viewport');
        const photo = layer.parentElement && layer.parentElement.querySelector('img.wall-photo');
        if (!viewport || !photo || !layer.dataset.bwScan) {
            return;
        }

        const st = stateOf(layer);
        const model = viewport._bwModel;
        const strength = strengthAt(st.cfg, model && model.getZoom ? model.getZoom() : 1, viewport._bwScanBase || 1);
        layer.style.opacity = strength;
        layer.dataset.bwScanStrength = strength.toFixed(2);
        const turned = !!layer.closest('.bw-stage-rot[data-bw-rot="90"]');
        const rect = standing(photo.getBoundingClientRect(), turned), whole = wholeRect(st.cfg, rect);
        const area = strength > 0 && rect.width > 0 ? visibleArea(st.cfg, viewport, rect, whole, turned) : null;
        if (!area) {
            if (strength === 0) {
                clear(st);
            }

            return;
        }

        const level = levelFor(st, whole.width * (window.devicePixelRatio || 1) / st.cfg.width);
        layer.dataset.bwScanLevel = level;
        const wanted = plan(st, level, area);
        let complete = true;
        wanted.forEach(function (tiles, l) { complete = fill(st, l, tiles) && complete; });
        if (complete) {
            prune(st, wanted);
        }
    }

    function refresh() {
        if (!frame) {
            frame = requestAnimationFrame(function () {
                frame = 0;
                document.querySelectorAll('.scan-zoom-layer[data-bw-scan]').forEach(evaluate);
            });
        }
    }

    ['scroll', 'pointerup', 'touchend', 'keyup'].forEach(function (type) {
        document.addEventListener(type, refresh, { capture: true, passive: true });
    });
    window.addEventListener('resize', refresh, { passive: true });
    window.addEventListener('load', refresh);

    // viewport.js writes --zoom into the content layer's style, the full screen its transform; a panel swap rewrites data-bw-scan.
    new MutationObserver(function (records) {
        const ours = records.some(function (r) {
            const list = r.target.classList;
            return list && (list.contains('photo-editor') || list.contains('photo-picker') || list.contains('bw-stage-world') ||
                (list.contains('scan-zoom-layer') && r.attributeName === 'data-bw-scan'));
        });
        if (ours) {
            refresh();
        }
    }).observe(document.documentElement, { subtree: true, attributes: true, attributeFilter: ['style', 'data-bw-scan'] });

    window.bwScanZoom = {
        refresh: refresh,
        setEnabled: function (on) {
            enabled = !!on;
            refresh();
        },
    };
})();
