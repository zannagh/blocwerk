// The drawing of the live view of a hold search (live-recognition.js), over the photo on two canvases: finished outlines
// and arrows are drawn once on the lower one, so a frame only pays for what moves. Lengths on the screen go through px() and fine().
import { clamp, easeInOut, easeOut, meltRing, mix } from './live-recognition-shapes.js';
import { BOX, OUTLINE, PULL } from './live-recognition-show.js';
import { createArrows } from './live-recognition-arrows.js';
import { unitOf } from './pull-arrow-fit.js';

const WHITE = [255, 255, 255], INK = [12, 12, 24], RED = [255, 74, 104];

/** The hold's colour, bright enough to read as a line on the photo. One nobody is sure of stays white, like its box. */
const LINE = {
    yellow: [255, 214, 64], red: [255, 104, 104], pink: [255, 146, 192], salmon: [255, 160, 136], orange: [255, 166, 84],
    blue: [98, 176, 255], green: [92, 224, 138], purple: [204, 150, 255], white: WHITE, gray: [190, 197, 205], black: [214, 218, 228],
    'wood-light': [232, 190, 142], 'wood-medium': [214, 160, 104], 'wood-dark': [196, 140, 96],
};
const lineOf = shape => LINE[shape.colour] ?? WHITE;
const rgb = (c, a = 1) => `rgba(${c[0] | 0},${c[1] | 0},${c[2] | 0},${a})`;
const tint = (c, to, p) => c.map((v, i) => mix(v, to[i], p));

/** While nobody knows where the search is, a frame goes over the photo area by area, there and back in rows. */
const COLS = 4, ROWS = 3, DWELL = 520;
function areaAt(i, width, height) {
    const n = i % (COLS * ROWS), row = Math.floor(n / COLS), col = row % 2 ? COLS - 1 - n % COLS : n % COLS;
    return [col * width / COLS, row * height / ROWS, (col + 1) * width / COLS, (row + 1) * height / ROWS];
}

export function createDrawing(kept, live, width, height) {
    const lower = kept.getContext('2d'), upper = live.getContext('2d');
    let k = 1, dpr = 1, unit = 1;
    const px = n => n / k, fine = n => n * unit, arrows = createArrows(fine, { width, height });

    function clear(c) {
        c.setTransform(1, 0, 0, 1, 0, 0);
        c.clearRect(0, 0, c.canvas.width, c.canvas.height);
        c.setTransform(k * dpr, 0, 0, k * dpr, 0, 0);
        c.lineJoin = c.lineCap = 'round';
    }

    /** The canvases for a photo shown this wide. Lines are thinner where the holds are small. */
    function fit(shownWidth, ratio, shapes) {
        [k, dpr] = [shownWidth / width, Math.min(2, ratio || 1)];
        unit = unitOf(shapes, k);
        arrows.forget();
        for (const canvas of [kept, live]) {
            canvas.width = Math.round(shownWidth * dpr);
            canvas.height = Math.round(height * k * dpr);
        }

        clear(lower);
        clear(upper);
    }

    const trace = (c, ring) => { ring.forEach((p, i) => i ? c.lineTo(p[0], p[1]) : c.moveTo(p[0], p[1])); c.closePath(); };

    /** Every line has a dark edge, so it reads on pale and on dark holds alike. */
    function cased(c, w, colour, dark = .66) {
        c.strokeStyle = rgb(INK, dark); c.lineWidth = fine(w + 2.6); c.stroke();
        c.strokeStyle = colour; c.lineWidth = fine(w); c.stroke();
    }

    function corners(c, [x0, y0, x1, y1], length) {
        const l = Math.min(length, (x1 - x0) * .36, (y1 - y0) * .36);
        for (const [x, y, sx, sy] of [[x0, y0, 1, 1], [x1, y0, -1, 1], [x1, y1, -1, -1], [x0, y1, 1, -1]]) {
            c.moveTo(x + sx * l, y); c.lineTo(x, y); c.lineTo(x, y + sy * l);
        }
    }

    function drawBoxes(c, shapes) {
        if (!shapes.length) {
            return;
        }

        c.beginPath(); shapes.forEach(({ box: b }) => c.rect(b[0], b[1], b[2] - b[0], b[3] - b[1])); cased(c, .8, rgb(WHITE, .62), .34);
        c.beginPath(); shapes.forEach(({ box }) => corners(c, box, px(9))); cased(c, 2.1, '#fff', .7);
    }

    function drawOutlines(shapes) {
        for (const shape of shapes) {
            lower.beginPath(); shape.rings.forEach(ring => trace(lower, ring)); cased(lower, 2.1, rgb(lineOf(shape)));
        }
    }

    /** A box lands: from larger to its size, red to white, with a flash. */
    function drawLanding(c, { box: [x0, y0, x1, y1] }, p) {
        const grow = mix(1.95, 1, easeOut(clamp(p / .62, 0, 1))), cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        const hw = (x1 - x0) / 2 * grow, hh = (y1 - y0) / 2 * grow, b = [cx - hw, cy - hh, cx + hw, cy + hh];
        c.globalAlpha = clamp(p * 6, 0, 1);
        if (p > .42) {
            c.fillStyle = rgb(WHITE, .42 * (1 - (p - .42) / .58)); c.fillRect(b[0], b[1], b[2] - b[0], b[3] - b[1]);
        }

        c.beginPath(); corners(c, b, px(9)); cased(c, 2.4, rgb(tint(WHITE, RED, clamp((1 - p) / .4, 0, 1))), .7);
        c.globalAlpha = 1;
    }

    /** The box gives way to the outline point by point, round the hold, with a red tip leading. */
    function drawMelt(c, shape, p) {
        const ring = meltRing(shape.from, shape.to, p), colour = lineOf(shape);
        c.beginPath(); trace(c, ring); c.fillStyle = rgb(colour, .34 * Math.sin(Math.PI * p)); c.fill();
        cased(c, mix(1.7, 2.1, p), rgb(tint(WHITE, colour, p)));
        if (p <= .85) {
            const at = ring[Math.floor(clamp(p / .85, 0, .999) * ring.length)];
            c.beginPath(); c.arc(at[0], at[1], fine(2.7), 0, 7); c.fillStyle = rgb(RED); c.fill();
            c.strokeStyle = '#fff'; c.lineWidth = px(1); c.stroke();
        }
    }

    /** The search: the photo in shade but for the area looked at, with a line running through it. Gone soon after the end. */
    function drawSearch(c, now, foundAt) {
        const fade = foundAt === null ? 1 : 1 - (now - foundAt) / 300;
        if (!(fade > 0)) {
            return;
        }

        const i = Math.floor(now / DWELL), p = now % DWELL / DWELL, to = areaAt(i, width, height), from = i ? areaAt(i - 1, width, height) : to;
        const q = easeInOut(clamp(p / .45, 0, 1)), r = from.map((v, n) => mix(v, to[n], q)), gap = px(4);
        c.globalAlpha = fade; c.fillStyle = rgb([14, 14, 32], .4);
        c.beginPath(); c.rect(0, 0, width, height); c.rect(r[0], r[1], r[2] - r[0], r[3] - r[1]); c.fill('evenodd');
        const f = [r[0] + gap, r[1] + gap, r[2] - gap, r[3] - gap], x = mix(f[0], f[2], p), tail = Math.min(px(54), x - f[0]);
        if (foundAt === null && tail > 0) {
            const g = c.createLinearGradient(x - tail, 0, x, 0); g.addColorStop(0, rgb(RED, 0)); g.addColorStop(1, rgb(RED, .36));
            c.fillStyle = g; c.fillRect(x - tail, f[1], tail, f[3] - f[1]); c.fillStyle = '#fff'; c.fillRect(x, f[1], px(1.5), f[3] - f[1]);
        }

        c.beginPath(); corners(c, f, px(17));
        c.strokeStyle = rgb(INK, .6); c.lineWidth = px(5.5); c.stroke(); c.strokeStyle = rgb(RED); c.lineWidth = px(3); c.stroke();
        c.globalAlpha = 1;
    }

    /** The end: a frame closes round the whole photo. */
    function drawClosing(c, sinceEnd) {
        const p = clamp(sinceEnd / 620, 0, 1), i = mix(px(46), px(9), easeOut(p));
        c.globalAlpha = p < .55 ? 1 : 1 - (p - .55) / .45;
        c.beginPath(); corners(c, [i, i, width - i, height - i], px(30)); cased(c, 3, '#fff', .6);
        c.globalAlpha = 1;
    }

    /** One frame of what moves. */
    function frame(show, now) {
        clear(upper);
        drawSearch(upper, now, show.foundAt);
        const { waiting, moving } = show.picture(now);
        drawBoxes(upper, waiting);
        moving.filter(m => m.level === PULL).forEach(m => arrows.draw(upper, m.shape, show.shapes(), clamp(m.p, 0, 1)));
        moving.filter(m => m.level === OUTLINE).forEach(m => drawMelt(upper, m.shape, clamp(m.p, 0, 1)));
        moving.filter(m => m.level === BOX).forEach(m => drawLanding(upper, m.shape, clamp(m.p, 0, 1)));
        if (show.endedAt !== null && show.total) {
            drawClosing(upper, now - show.endedAt);
        }
    }

    /** Draws what is finished for good; `shapes` are all holds, which the arrows keep clear of. */
    function keep({ outlined, directed }, shapes) {
        drawOutlines(outlined);
        directed.forEach(shape => arrows.draw(lower, shape, shapes, 1));
    }

    /** One of the plain pictures of reduced motion. */
    function plain(show) {
        clear(lower);
        clear(upper);
        if (show.plainPicture() === BOX) {
            drawBoxes(lower, show.shapes());
        } else {
            drawOutlines(show.shapes());
        }

        if (show.plainPicture() === PULL) {
            keep({ outlined: [], directed: show.shapes() }, show.shapes());
        }
    }

    return { fit, frame, plain, keep, marks: arrows.marks };
}
