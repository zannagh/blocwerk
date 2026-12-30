// Where a suggested pull direction is drawn without lying over another hold or reaching over the photo's edge: the arrow gets
// shorter, and is left out where even the shortest one would touch a neighbour's outline or the edge. One rule for every view. No DOM; test/js/pull-arrow-fit.
//
// A shape is { id, x, y, r, box: [x0, y0, x1, y1], rings: [outline, …inner], volume, pull: { x, y, mark } } in photo pixels;
// the pull is a unit vector, its mark 'sure', 'unsure' or 'none' (nobody knows: a "?" below the hold).
import { clamp } from './live-recognition-shapes.js';

// In screen points, for holds of a usual size; `unit` makes photo pixels of them.
const GAP = 4.5;                                        // from the hold's own outline to the arrow
const LONGEST = 27, FULL = { sure: 15, unsure: 23 };    // the full length lies between the two
const SHORTEST = { sure: 10, unsure: 16 };              // dashes need more room to be read as such
const HEAD = 6.4, ROOM = 2.5;                           // the head's length, and the air on each side of every line
const SIGN = { radius: 7.5, below: 10 };                // the "?"

/** One screen point in photo pixels, less where the holds are small. `k`: screen points per photo pixel. */
export function unitOf(shapes, k) {
    const holds = shapes.filter(s => !s.volume), mean = holds.length ? holds.reduce((sum, s) => sum + s.r, 0) / holds.length : 0;
    return (mean ? clamp(mean * k / 15, .55, 1.15) : 1) / k;
}

/** How far the outline reaches from the hold's centre that way; its radius where the ray meets no side. */
export function edgeAt(shape, ux, uy) {
    const ring = shape.rings[0];
    let far = 0;
    for (let i = 0; i < ring.length; i++) {
        const a = ring[i], b = ring[(i + 1) % ring.length], sx = b[0] - a[0], sy = b[1] - a[1], across = ux * sy - uy * sx;
        if (across) {
            const ax = a[0] - shape.x, ay = a[1] - shape.y, along = (ax * sy - ay * sx) / across, at = (ax * uy - ay * ux) / across;
            far = at >= 0 && at <= 1 ? Math.max(far, along) : far;
        }
    }

    return far || shape.r;
}

/** The lines of an arrow: [from, to] for the shaft, [barb, tip, barb] for the head. */
export function arrowLines({ x, y, ux, uy, length, head }) {
    const tx = x + ux * length, ty = y + uy * length, bx = tx - ux * head, by = ty - uy * head, side = head * .8;
    return { shaft: [[x, y], [tx, ty]], head: [[bx - uy * side, by + ux * side], [tx, ty], [bx + uy * side, by - ux * side]] };
}

function inside(ring, [x, y]) {
    let is = false;
    for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
        const [ax, ay] = ring[i], [bx, by] = ring[j];
        is = ay > y !== by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax ? !is : is;
    }

    return is;
}

function awayFromLine([x, y], [ax, ay], [bx, by]) {
    const dx = bx - ax, dy = by - ay, long = dx * dx + dy * dy, p = long ? clamp(((x - ax) * dx + (y - ay) * dy) / long, 0, 1) : 0;
    return Math.hypot(x - ax - dx * p, y - ay - dy * p);
}

const turn = (a, b, c) => (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
const cross = (a, b, c, d) => turn(a, b, c) * turn(a, b, d) < 0 && turn(c, d, a) * turn(c, d, b) < 0;

/** Whether the line from a to b comes closer than `room` to the ring, or lies in it. */
function touches(ring, a, b, room) {
    return inside(ring, a) || ring.some((c, i) => {
        const d = ring[(i + 1) % ring.length];
        return cross(a, b, c, d) || Math.min(awayFromLine(a, c, d), awayFromLine(b, c, d), awayFromLine(c, a, b), awayFromLine(d, a, b)) < room;
    });
}

/** The other holds near a place. A hold on a volume lies on it, so volumes are never in the way. */
function neighbours(shape, shapes, x, y, reach) {
    return shapes.filter(o => o.id !== shape.id && !o.volume
        && o.box[0] < x + reach && o.box[2] > x - reach && o.box[1] < y + reach && o.box[3] > y - reach);
}

/** Whether every point keeps `room` to the photo's edge. */
const within = (points, photo, room) => points.every(([x, y]) => x >= room && y >= room && x <= photo.width - room && y <= photo.height - room);

function sign(shape, shapes, unit, photo, always) {
    const r = SIGN.radius * unit, x = shape.x, y = shape.box[3] + SIGN.below * unit, room = r + ROOM * unit;
    const free = within([[x, y]], photo, room) && !neighbours(shape, shapes, x, y, room).some(o => touches(o.rings[0], [x, y], [x, y], room));
    return always || free ? { mark: 'none', x, y, r } : null;
}

/**
 * How the hold's suggestion is drawn among `shapes` on a photo of { width, height }: { mark, x, y, ux, uy, length, head } for an arrow that starts at x, y,
 * { mark: 'none', x, y, r } for the "?", or null when there is no suggestion or no room for it. `always`: at full length,
 * whatever lies there, for the hold somebody chose.
 */
export function fitArrow(shape, shapes, unit, photo, always = false) {
    if (!shape.pull) {
        return null;
    }

    const { x: ux, y: uy, mark } = shape.pull;
    if (mark === 'none') {
        return sign(shape, shapes, unit, photo, always);
    }

    const from = edgeAt(shape, ux, uy) + GAP * unit, x = shape.x + ux * from, y = shape.y + uy * from;
    const full = clamp(shape.r * .85, FULL[mark] * unit, LONGEST * unit), least = SHORTEST[mark] * unit, room = ROOM * unit;
    const arrow = length => ({ mark, x, y, ux, uy, length, head: Math.min(HEAD * unit, length * .6) });
    if (always) {
        return arrow(full);
    }

    const near = neighbours(shape, shapes, x, y, full + (HEAD + ROOM) * unit);
    const fits = candidate => {
        const { shaft: [a, b], head: [left, tip, right] } = arrowLines(candidate);
        return within([a, b, left, right], photo, room) && !near.some(({ rings: [ring] }) => touches(ring, a, b, room) || touches(ring, left, tip, room) || touches(ring, right, tip, room));
    };
    return [full, full * .8, full * .6, least].filter(length => length >= least).map(arrow).find(fits) ?? null;
}
