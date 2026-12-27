/* Where words may stand on a floor: the box they cover, whether it lies in a section, and whether a wall runs through it. */
import { edges, inside } from './gym-map-shapes.js';
import { wallPoints } from './gym-map-layers.js';

export const fontOf = t => `${t.weight} ${t.px}px 'Manrope', ui-sans-serif, system-ui, sans-serif`;
export const clash = (a, b) => a[0] < b[2] && a[2] > b[0] && a[1] < b[3] && a[3] > b[1];

/* The box a word covers on the screen: w and h are its halves. */
export function boxAt(view, { spot, w, h }) {
    const [x, y] = view.toS(spot);
    return [x - w, y - h, x + w, y + h];
}

/* Whether a box lies inside a section's ring of screen points. */
export function within(ring, b) {
    const [cx, cy] = [(b[0] + b[2]) / 2, (b[1] + b[3]) / 2];
    const rim = [[b[0], b[1]], [b[2], b[1]], [b[0], b[3]], [b[2], b[3]], [b[0], cy], [b[2], cy], [cx, b[1]], [cx, b[3]]];
    return rim.every(c => inside(ring, c)) && !ring.some(q => q[0] > b[0] && q[0] < b[2] && q[1] > b[1] && q[1] < b[3]);
}

/* Whether the outline or a wall runs through this box. */
export function crossed(view, floor, b) {
    const lines = [...(floor.outline ? edges(floor.outline, true) : []), ...floor.walls.flatMap(w => edges(wallPoints(w), false))];
    return lines.some(([p, q]) => {
        const [x, y] = view.toS(p);
        const [u, v] = view.toS(q);
        const steps = Math.ceil(Math.hypot(u - x, v - y) / 5);
        return Array.from({ length: steps + 1 }, (_, i) => [x + (u - x) * i / steps, y + (v - y) * i / steps])
            .some(c => c[0] > b[0] && c[0] < b[2] && c[1] > b[1] && c[1] < b[3]);
    });
}
