/* What a point of the builder holds on to. No DOM; `view` gives toS, toW and s (pixels per unit of the floor). */
import { edges, segment } from './gym-map-shapes.js';
import { AREAS } from './gym-map-kinds.js';

const START = 20;
const POINT = 16;
const LINE = 12;
const STRAIGHT = 8;

const round = p => p.map(n => Math.round(n * 100) / 100);

/* Whether two of the lines cross. Lines that share a corner only touch there. */
export function crosses(points, closed) {
    const lines = edges(points, closed);
    const side = (a, b, p) => Math.sign(Math.round(((b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0])) * 1e6));
    const shared = (p, q) => p[0] === q[0] && p[1] === q[1];
    return lines.some(([a, b], i) => lines.slice(i + 1).some(([c, d]) =>
        ![c, d].some(p => shared(p, a) || shared(p, b)) && side(a, b, c) * side(a, b, d) < 0 && side(c, d, a) * side(c, d, b) < 0));
}

/* Why a shape can't stay as it is, or null. Crossing lines are crosses(). */
export function shapeFault(points, closed, kind = 'section') {
    // A wall line may end where it began, as around a pillar.
    const ring = !closed && points.length > 2 && String(points[0]) === String(points.at(-1));
    if (new Set(points.map(String)).size < points.length - (ring ? 1 : 0)) {
        return 'Two points can\'t be in the same place.';
    }
    const [[x, y], [u, v]] = points;
    const flat = points.every(([a, b]) => Math.abs((u - x) * (b - y) - (v - y) * (a - x)) < 1e-6);
    const what = AREAS.includes(kind) ? 'A climbing wall or a mat' : 'A section';
    return closed && points.length > 2 && flat ? `${what} needs some room inside.` : null;
}

const shapesOf = floor => [
    ['outline', undefined, floor.outline, true],
    ...floor.sections.map(s => ['section', s.id, s.points, true]),
    ...floor.walls.map(w => ['wall', w.id, w.points, false]),
    ...AREAS.flatMap(kind => (floor[kind] ?? []).map(a => [kind, a.id, a.points, true])),
].filter(shape => shape[2]);

function nearestPoint(view, shapes, at, skip) {
    let best = null;
    let within = POINT;
    for (const [kind, id, points] of shapes) {
        points.forEach((q, i) => {
            const [x, y] = view.toS(q);
            const far = Math.hypot(x - at[0], y - at[1]);
            if (far < within && !skip(kind, id, i)) {
                [best, within] = [{ p: [...q], kind: 'point' }, far];
            }
        });
    }
    return best;
}

/* The nearest spot on a line from a to b. */
export function foot(a, b, p) {
    const dx = b[0] - a[0];
    const dy = b[1] - a[1];
    const length = dx * dx + dy * dy;
    const t = length ? Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / length)) : 0;
    return [a[0] + dx * t, a[1] + dy * t];
}

function nearestLine(view, shapes, spot, skip) {
    let best = null;
    let within = LINE;
    for (const [kind, id, points, closed] of shapes) {
        edges(points, closed).forEach(([a, b], i) => {
            const far = segment(a, b, spot) * view.s;
            if (far < within && !skip(kind, id, i) && !skip(kind, id, (i + 1) % points.length)) {
                [best, within] = [{ p: round(foot(a, b, spot)), kind: 'edge', a, b }, far];
            }
        });
    }
    return best;
}

/* Level or upright with one of `near`, the neighbouring points. */
function straight(view, spot, near) {
    const p = [...spot];
    const guides = [];
    for (const axis of [0, 1]) {
        let within = STRAIGHT / view.s;
        for (const q of near) {
            if (Math.abs(q[axis] - spot[axis]) < within) {
                within = Math.abs(q[axis] - spot[axis]);
                p[axis] = q[axis];
                guides[axis] = q;
            }
        }
    }
    return { p: round(p), kind: '', guides: guides.filter(Boolean) };
}

/*
 * Where a finger at `at` (on the screen) puts a point: { p, kind: 'start' | 'point' | 'edge' | '' }. first: the drawing's
 * first point, which closes it; skip(kind, id, index): the points that move with the finger; on: holding on is wanted.
 */
export function snapTo(view, floor, at, { first = null, near = [], skip = () => false, on = true } = {}) {
    if (first) {
        const [x, y] = view.toS(first);
        if (Math.hypot(x - at[0], y - at[1]) < START) {
            return { p: first, kind: 'start' };
        }
    }
    const spot = view.toW(at);
    if (!on) {
        return { p: round(spot), kind: '' };
    }
    const shapes = shapesOf(floor);
    return nearestPoint(view, shapes, at, skip) ?? nearestLine(view, shapes, spot, skip) ?? straight(view, spot, near);
}
