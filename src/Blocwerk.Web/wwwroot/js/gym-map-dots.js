/* The boulders' dots on a floor: which show, how large, how they look and which one a tap means. */
import { LARGE_FROM, capAt, largeAt, marksAt, spacingOf } from './gym-map-density.js';

export { LARGE_FROM };
const DARK = '#14141f';
export const DONE_SHARE = 0.7; // how much of its colour a boulder the reader did keeps: about 70 % opaque
export const CHECK = '#22a559'; // the check mark of a done boulder, green on every fill

const SMALL_UNTIL = 10; // pixels per unit: up to here the dots are as small as they get
const TINY = 2.75;
const READABLE = 7; // the smallest a dot is that carries a check, a dashed rim or is tapped

/* The radius of a dot at s: tiny when zoomed out, growing smoothly into the large one with no jump. */
export function radiusAt(s) {
    if (s >= LARGE_FROM) {
        return 13;
    }
    const t = Math.max(0, (s - SMALL_UNTIL) / (LARGE_FROM - SMALL_UNTIL));
    return TINY + (13 - TINY) * t * t * (3 - 2 * t);
}

const spacings = new WeakMap();

/* The room a dot has on this floor (gym-map-density.js), worked out once for a floor's data. */
export function spacingOfFloor(floor) {
    if (!spacings.has(floor)) {
        spacings.set(floor, spacingOf((floor.dots ?? []).map(d => d.at)));
    }
    return spacings.get(floor);
}

/* The dots of the floor; on the whole of it only those that can be tapped. Those the open section, a filter or the zoom brings out are `tap`: they can be tapped and
   keep words away. The others are only small marks on the floor, as large as the floor's density lets them be. */
export function shownDots(view, floor, chosen) {
    // What floats over the map leaves no half dots of other sections beside it (the open one is fitted clear of it). What a
    // filter found always shows.
    const over = view.hooks?.over?.() ?? [];
    const free = d => d.section === chosen || !!floor.filtered || !over.some(b => d.x + d.r > b[0] && d.x - d.r < b[2] && d.y + d.r > b[1] && d.y - d.r < b[3]);
    const spacing = spacingOfFloor(floor);
    const large = largeAt(view.s, spacing, view.floorS);
    const base = Math.min(radiusAt(view.s), capAt(view.s, spacing, view.floorS));
    const marks = marksAt(view.s, view.floorS);
    return (floor.dots ?? []).map(d => {
        const [x, y] = view.toS(d.at);
        const tap = large || !!floor.filtered || d.section === chosen;
        return { ...d, x, y, r: tap ? Math.max(READABLE, base) : base, large, tap };
    }).filter(d => (d.tap || marks) && free(d));
}

/* The dot nearest to p, if one is within reach. */
export function nearest(dots, [x, y], reach) {
    const off = d => Math.hypot(d.x - x, d.y - y);
    return dots.filter(d => d.tap !== false && off(d) <= reach).sort((a, b) => off(a) - off(b))[0] ?? null;
}

/* White or dark, whichever stands out more from a #rrggbb. */
export function textOn(fill) {
    const [r, g, b] = [1, 3, 5].map(i => parseInt(fill.slice(i, i + 2), 16) / 255)
        .map(c => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
    const light = 0.2126 * r + 0.7152 * g + 0.0722 * b;
    return 1.05 / (light + 0.05) >= (light + 0.05) / 0.057 ? '#ffffff' : DARK;
}

/* A #rrggbb mixed with the floor's colour: what a dot that is done or pale looks like. share is how much of it stays. */
export function dimmed(fill, floor, share = 0.6) {
    const at = (c, i) => parseInt(c.slice(i, i + 2), 16);
    return `#${[1, 3, 5].map(i => Math.round(at(fill, i) * share + at(floor, i) * (1 - share)).toString(16).padStart(2, '0')).join('')}`;
}

/* One check mark for a send, two for a flash, around x, in green. */
function checks(g, { x, y, r, fill, checks: count }) {
    const [w, step] = [r * 0.5, r * 0.44];
    const left = x - (w + (count - 1) * step) / 2;
    const path = () => {
        g.beginPath();
        for (let i = 0; i < count; i++) {
            g.moveTo(left + i * step, y);
            g.lineTo(left + i * step + w * 0.36, y + w * 0.36);
            g.lineTo(left + i * step + w, y - w * 0.4);
        }
    };
    path();
    // A dark edge keeps the green readable on any colour, and on the pale floor behind a dimmed dot.
    g.strokeStyle = DARK;
    g.lineWidth = 4;
    g.stroke();
    g.strokeStyle = CHECK;
    g.lineWidth = 1.8;
    g.stroke();
}

function grade(g, { x, y, fill, grade: text }) {
    g.font = `750 ${text.length > 2 ? 10 : 11.5}px 'Manrope', ui-sans-serif, system-ui, sans-serif`;
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    g.fillStyle = fill.length > 1 ? '#ffffff' : textOn(fill[0]);
    if (fill.length > 1) {
        // No one colour stands out on four: a dark edge round the letters.
        g.strokeStyle = DARK;
        g.lineWidth = 3;
        g.strokeText(text, x, y + 0.6);
    }
    g.fillText(text, x, y + 0.6);
}

/* checks: 1 for a boulder the reader sent, 2 for one they flashed. It is dimmed, but its words are not.
   pale: only climbers call it what the map is filtered to, not the gym. It is fainter still, and its rim is dashed. */
export function drawDot(g, dot, colours) {
    const { x, y, r } = dot;
    const readable = r >= READABLE;
    const share = dot.pale ? 0.4 : dot.checks ? DONE_SHARE : 1;
    const fill = share < 1 ? dot.fill.map(colour => dimmed(colour, colours.floor, share)) : dot.fill;
    fill.forEach((colour, i) => {
        const [from, to] = [i, i + 1].map(n => n * 2 * Math.PI / fill.length - Math.PI / 2);
        g.beginPath();
        if (fill.length > 1) {
            g.moveTo(x, y);
        }
        g.arc(x, y, r, from, to);
        g.fillStyle = colour;
        g.fill();
    });
    g.beginPath();
    g.arc(x, y, r, 0, 2 * Math.PI);
    g.strokeStyle = colours.head;
    g.lineWidth = Math.min(1.6, r * 0.35);
    const dashed = dot.pale && readable;
    if (dashed) {
        g.setLineDash([3, 3]);
    }
    g.stroke();
    if (dashed) {
        g.setLineDash([]);
    }
    const worded = dot.large && dot.grade;
    if (worded) {
        grade(g, { ...dot, fill, y: dot.checks ? y - 3 : y });
    }
    if (dot.checks && readable) {
        checks(g, { ...dot, fill, y: worded ? y + 7 : y });
    }
}
