/* The builder's magnifier: straight above the finger, there when the finger rests or is slow, away when it is fast. */

export const LENS = { size: 136, gap: 24, reach: 12, zoom: 2, most: 70, slow: 60, showAfter: 150, fast: 250, hideAfter: 80, window: 100 };

/* The finger's speed (px a second) over the last window, and whether the magnifier shows. Times are in ms. */
export class Pace {
    began(p, t) {
        Object.assign(this, { track: [[t, ...p]], slow: t, fast: null, shown: false });
    }

    moved(p, t) {
        const track = this.track;
        const since = t - LENS.window;
        track.push([t, ...p]);
        while (track.length > 2 && track[1][0] <= since) {
            track.shift();
        }
        let way = 0;
        for (let i = 1; i < track.length; i++) {
            const [a, x, y] = track[i - 1];
            const [b, u, v] = track[i];
            if (b > since) {
                way += Math.hypot(u - x, v - y) * (b > a ? Math.min(1, (b - since) / (b - a)) : 1);
            }
        }
        const speed = way / LENS.window * 1000;
        this.slow = speed < LENS.slow ? this.slow ?? t : null;
        this.fast = speed > LENS.fast ? this.fast ?? t : null;
        if (this.slow !== null && t - this.slow >= LENS.showAfter) {
            this.shown = true;
        } else if (this.fast !== null && t - this.fast >= LENS.hideAfter) {
            this.shown = false;
        }
    }
}

function cross(g, colours) {
    const c = LENS.size / 2;
    g.beginPath();
    g.moveTo(c + 7, c);
    g.arc(c, c, 7, 0, 7);
    for (const [a, b] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
        g.moveTo(c + a * 7, c + b * 7);
        g.lineTo(c + a * 16, c + b * 16);
    }
    for (const [width, colour] of [[4.5, colours.surface], [1.8, colours.head]]) {
        g.lineWidth = width;
        g.strokeStyle = colour;
        g.stroke();
    }
}

/* Above the finger; where the canvas has no room there, beside it and inside the canvas. */
export function lensPlace({ w, h }, [x, y]) {
    const { size, reach, gap } = LENS;
    const above = y - reach - gap - size;
    if (above >= 0) {
        return [x - size / 2, above];
    }
    const right = x + reach + gap;
    const beside = right + size <= w ? right : x - reach - gap - size;
    return [Math.max(0, beside), Math.max(0, Math.min(h - size, y - size / 2))];
}

/*
 * Draws the floor around `spot` enlarged into the round canvas `lens`, placed above the finger at `at` over the map's
 * canvas. scene(g, view) draws what the map shows.
 */
export function drawLens(lens, map, { at, spot }, colours, scene) {
    const size = LENS.size;
    const half = size / 2;
    const s = Math.max(map.s, Math.min(map.s * LENS.zoom, LENS.most));
    const x = half - spot[0] * s;
    const y = half - spot[1] * s;
    const [left, top] = lensPlace(map, at);
    lens.style.left = `${map.canvas.offsetLeft + left}px`;
    lens.style.top = `${map.canvas.offsetTop + top}px`;
    if (lens.width !== size * map.dpr) {
        lens.width = lens.height = size * map.dpr;
    }
    const g = lens.getContext('2d');
    g.setTransform(map.dpr, 0, 0, map.dpr, 0, 0);
    g.fillStyle = colours.ground;
    g.fillRect(0, 0, size, size);
    scene(g, { s, toS: p => [p[0] * s + x, p[1] * s + y] });
    cross(g, colours);
}
