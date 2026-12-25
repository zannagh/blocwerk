/* What fits on the builder's canvas at its present size: how large the handles are, and which labels have room. No DOM. */
import { box, edges } from './gym-map-shapes.js';

const LARGEST = 8;
const SMALLEST = 3.5;
const CLOSE = 9; // pixels per unit of the floor: from here on a label shows although a line runs through it

const clash = (a, b) => a[0] < b[2] && a[2] > b[0] && a[1] < b[3] && a[3] > b[1];

/* The radius of a shape's handles: they get smaller before they cover its sides. A finger's reach stays (gym-map-drag.js). */
export function handleSize(view, points, closed) {
    const [x, y, u, v] = box(points);
    const sides = edges(points, closed).map(([a, b]) => Math.hypot(a[0] - b[0], a[1] - b[1]));
    // A wall line may be level: only what it has in length counts there.
    const room = Math.min(Math.min(...sides) / 5, closed ? Math.min(u - x, v - y) / 9 : Infinity) * view.s;
    return Math.max(SMALLEST, Math.min(LARGEST, room));
}

function crossed(view, floor, [left, top, right, bottom]) {
    const lines = [...(floor.outline ? edges(floor.outline, true) : []), ...floor.walls.flatMap(w => edges(w.points ?? w, false))];
    return lines.some(([p, q]) => {
        const [a, b] = [view.toS(p), view.toS(q)];
        const steps = Math.ceil(Math.hypot(b[0] - a[0], b[1] - a[1]) / 4) || 1;
        return Array.from({ length: steps + 1 }, (_, i) => [a[0] + (b[0] - a[0]) * i / steps, a[1] + (b[1] - a[1]) * i / steps])
            .some(([x, y]) => x > left && x < right && y > top && y < bottom);
    });
}

/* The labels that are shown: the chosen one always, then the newest first, each while it lies over none of these. */
export function shownLabels(view, floor, chosen = null) {
    const taken = [];
    const first = [...floor.labels].reverse().sort((a, b) => (b.id === chosen) - (a.id === chosen));
    const shown = first.filter(({ id, text, at }) => {
        const [x, y] = view.toS(at);
        const half = text.length * 3.4 + 3;
        const area = [x - half, y - 8, x + half, y + 8];
        if (id !== chosen && (taken.some(t => clash(t, area)) || (view.s < CLOSE && crossed(view, floor, area)))) {
            return false;
        }
        taken.push(area);
        return true;
    });
    return floor.labels.filter(label => shown.includes(label));
}
