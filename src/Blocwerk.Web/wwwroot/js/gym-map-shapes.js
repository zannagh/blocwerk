/* Shapes on a floor of a gym's map. A point is [x, y]; a box is [left, top, right, bottom]. */

export function box(points) {
    const x = points.map(p => p[0]);
    const y = points.map(p => p[1]);
    return [Math.min(...x), Math.min(...y), Math.max(...x), Math.max(...y)];
}

export const edges = (points, closed) => points.slice(0, closed ? undefined : -1).map((a, i) => [a, points[(i + 1) % points.length]]);

export function inside(points, [x, y]) {
    let within = false;
    for (const [[a, b], [u, v]] of edges(points, true)) {
        if (b > y !== v > y && x < ((u - a) * (y - b)) / (v - b) + a) {
            within = !within;
        }
    }
    return within;
}

/* Whether the shape's outline has a point in the box, or an edge of it passes through (it crosses or runs inside). */
export function meetsBox(points, [l, t, r, d]) {
    if (points.some(([x, y]) => x > l && x < r && y > t && y < d)) {
        return true;
    }
    const sides = edges([[l, t], [r, t], [r, d], [l, d]], true);
    const turn = (a, b, c) => Math.sign((b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]));
    const cross = (a, b, c, e) => turn(a, b, c) * turn(a, b, e) < 0 && turn(c, e, a) * turn(c, e, b) < 0;
    return edges(points, true).some(([a, b]) => sides.some(([c, e]) => cross(a, b, c, e)));
}

/* How far p is from the line a to b. */
export function segment(a, b, p) {
    const dx = b[0] - a[0];
    const dy = b[1] - a[1];
    const length = dx * dx + dy * dy;
    const t = length ? Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / length)) : 0;
    return Math.hypot(p[0] - a[0] - dx * t, p[1] - a[1] - dy * t);
}

/* The room around p inside the shape, -1 outside it. */
export const room = (points, p) => (inside(points, p) ? Math.min(...edges(points, true).map(([a, b]) => segment(a, b, p))) : -1);

/* The spot with the most room around it, rather near the middle. */
export function heart(points) {
    const [x, y, u, v] = box(points);
    let best = [(x + u) / 2, (y + v) / 2];
    let most = -1;
    for (let i = 1; i < 24; i++) {
        for (let j = 1; j < 24; j++) {
            const p = [x + (u - x) * i / 24, y + (v - y) * j / 24];
            const worth = room(points, p) - Math.hypot(p[0] - (x + u) / 2, p[1] - (y + v) / 2) * 0.06;
            if (worth > most) {
                [best, most] = [p, worth];
            }
        }
    }
    return best;
}
