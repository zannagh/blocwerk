/*
 * Scan zoom: turns a zoomed panel photo gradually into sharper imagery of the wall's 3D scan.
 *
 * The scan was rendered beforehand from the panel photo's own camera, so a tile lies at a fixed rectangle of the
 * photo and the hold overlay above stays on it. Where the scan has no good data the tile is transparent and the
 * photo shows through. A layer describes itself in data-bw-scan (JSON):
 *   { "base": "/api/walls/{w}/a/", "width": 4032, "height": 3024, "tile": 1536, "fade": [1.5, 3],
 *     "levels": { "1": { "0_0": "<sha>", … }, "2": {…}, "4": {…} } }
 * Tile `col_row` of level L covers `tile / L` photo pixels from (col, row) * tile / L.
 *
 * Passive like hybrid-zoom.js: it takes no pointer events and never writes the viewport transform. It reads the
 * zoom from the viewport's model and watches the content layer's --zoom, so the fade follows a pinch live.
 */
(function () {
    'use strict';

    const PAD = 0.2;          // also load this share of the visible size on each side
    const SHARP = 1.15;       // a level serves up to this many device px per its own px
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
            st = { source: layer.dataset.bwScan, cfg: cfg, names: names, boxes: {} };
            states.set(layer, st);
        }

        return st;
    }

    function strengthAt(cfg, zoom) {
        const t = Math.min(1, Math.max(0, (zoom - cfg.fade[0]) / (cfg.fade[1] - cfg.fade[0])));
        return enabled ? t * t * (3 - 2 * t) : 0;
    }

    function levelFor(st, devicePerPhotoPx) {
        const levels = Object.keys(st.names).map(Number).sort(function (a, b) { return a - b; });
        return levels.find(function (l) { return devicePerPhotoPx <= l * SHARP; }) || levels[levels.length - 1];
    }

    /** The visible part of the photo, padded, in photo pixels; null when off screen. */
    function visibleArea(cfg, viewport, rect) {
        const v = viewport.getBoundingClientRect();
        const x0 = Math.max(v.left, rect.left, 0), y0 = Math.max(v.top, rect.top, 0);
        const x1 = Math.min(v.right, rect.right, window.innerWidth);
        const y1 = Math.min(v.bottom, rect.bottom, window.innerHeight);
        if (x1 <= x0 || y1 <= y0) {
            return null;
        }

        const k = cfg.width / rect.width, px = (x1 - x0) * PAD, py = (y1 - y0) * PAD;
        return {
            x0: (x0 - px - rect.left) * k, y0: (y0 - py - rect.top) * k,
            x1: (x1 + px - rect.left) * k, y1: (y1 + py - rect.top) * k,
        };
    }

    function tilesIn(st, level, area) {
        const span = st.cfg.tile / level, out = [];
        for (let row = Math.max(0, Math.floor(area.y0 / span)); row * span < Math.min(area.y1, st.cfg.height); row++) {
            for (let col = Math.max(0, Math.floor(area.x0 / span)); col * span < Math.min(area.x1, st.cfg.width); col++) {
                if (st.names[level].has(col + '_' + row)) {
                    out.push({ name: col + '_' + row, x: col * span, y: row * span,
                        w: Math.min(span, st.cfg.width - col * span), h: Math.min(span, st.cfg.height - row * span) });
                }
            }
        }

        return out;
    }

    /** The container of one level's images; finer levels lie above coarser ones. */
    function boxOf(layer, st, level) {
        if (!st.boxes[level]) {
            const el = document.createElement('div');
            el.dataset.level = level;
            const above = Array.from(layer.children).find(function (c) { return Number(c.dataset.level) > level; });
            layer.insertBefore(el, above || null);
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
            setTimeout(refresh, 260);
        };
        img.onerror = function () {
            img.classList.add('failed');
            setTimeout(refresh, 0);
        };
        img.src = st.cfg.base + st.names[level].get(t.name);
        return img;
    }

    /** Brings one level's images in line with the wanted tiles; true once all of them are loaded. */
    function fill(layer, st, level, wanted) {
        const box = boxOf(layer, st, level);
        const keep = new Set(wanted.map(function (t) { return t.name; }));
        box.tiles.forEach(function (img, name) {
            if (!keep.has(name)) {
                img.remove();
                box.tiles.delete(name);
            }
        });
        wanted.forEach(function (t) {
            if (!box.tiles.has(t.name)) {
                const img = tileImage(st, level, t);
                box.tiles.set(t.name, img);
                box.el.appendChild(img);
            }
        });
        return Array.from(box.tiles.values()).every(function (img) { return img.classList.contains('loaded') || img.classList.contains('failed'); });
    }

    /** Drops every other level once the wanted one is complete; until then they stand in. */
    function prune(st, level) {
        Object.keys(st.boxes).forEach(function (l) {
            if (Number(l) !== level) {
                st.boxes[l].el.remove();
                delete st.boxes[l];
            }
        });
    }

    function clear(layer, st) {
        layer.replaceChildren();
        st.boxes = {};
    }

    function evaluate(layer) {
        const viewport = layer.closest('.photo-viewport');
        const photo = layer.parentElement && layer.parentElement.querySelector('img.wall-photo');
        if (!viewport || !photo || !layer.dataset.bwScan) {
            return;
        }

        const st = stateOf(layer);
        const model = viewport._bwModel;
        const strength = strengthAt(st.cfg, model && model.getZoom ? model.getZoom() : 1);
        layer.style.opacity = strength;
        layer.dataset.bwScanStrength = strength.toFixed(2);
        const rect = photo.getBoundingClientRect();
        const area = strength > 0 && rect.width > 0 ? visibleArea(st.cfg, viewport, rect) : null;
        if (!area) {
            if (strength === 0) {
                clear(layer, st);
            }

            return;
        }

        const level = levelFor(st, rect.width * (window.devicePixelRatio || 1) / st.cfg.width);
        layer.dataset.bwScanLevel = level;
        if (fill(layer, st, level, tilesIn(st, level, area))) {
            prune(st, level);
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

    // viewport.js writes --zoom into the content layer's style; a panel swap rewrites data-bw-scan.
    new MutationObserver(function (records) {
        const ours = records.some(function (r) {
            const list = r.target.classList;
            return list && (list.contains('photo-editor') ||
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
