/* What lies on a floor beside its sections: mats, climbing walls and stairs, and how thick a wall line is. None is tapped. */

/* For the pages' lists of colours (readColours). climb is laid over a section, whatever its age. */
export const LAYER_COLOURS = {
    mats: '--map-mats', matsEdge: '--map-mats-edge', climb: '--map-climb', climbEdge: '--map-climb-edge', stairs: '--map-stairs',
};

const TREAD = 0.6; // floor units from one tread to the next
const LEAST_TREAD = 4; // pixels
const MOST_STEPS = 60;
const WIDTHS = { thin: [2, 0.17], normal: [3.5, 0.34], thick: [5.5, 0.56] }; // at least so many pixels, else floor units

export const wallPoints = wall => wall.points ?? wall;

export function wallWidth(view, wall) {
    const [least, units] = WIDTHS[wall.thickness] ?? WIDTHS.normal;
    return Math.max(least, view.s * units);
}

/* The corners of stairs, from the left at the top on, turned around their middle. */
export function stairCorners({ x, y, width, height, turn }) {
    const [cos, sin] = [Math.cos(turn * Math.PI / 180), Math.sin(turn * Math.PI / 180)];
    return [[-1, -1], [1, -1], [1, 1], [-1, 1]]
        .map(([a, b]) => [a * width / 2, b * height / 2])
        .map(([a, b]) => [x + a * cos - b * sin, y + a * sin + b * cos]);
}

/* How many steps are drawn: fewer when small, so that they stay lines, and never more than so many (PublicGymStairs.razor). */
export function stepCount({ height }, scale) {
    return Math.max(2, Math.min(MOST_STEPS, Math.round(height / TREAD), Math.floor(height * scale / LEAST_TREAD)));
}

function shape(g, view, points) {
    g.beginPath();
    points.map(p => view.toS(p)).forEach(([x, y], i) => (i ? g.lineTo(x, y) : g.moveTo(x, y)));
    g.closePath();
}

function areas(g, view, list, fill, edge, strength) {
    for (const { points } of list ?? []) {
        shape(g, view, points);
        g.globalAlpha = strength;
        g.fillStyle = fill;
        g.fill();
        g.globalAlpha = 1;
        g.strokeStyle = edge;
        g.lineWidth = 1.2;
        g.stroke();
    }
}

/* Over a picture to trace both let it through. */
export const drawMats = (g, view, floor, colours) => areas(g, view, floor.mats, colours.mats, colours.matsEdge, floor.under ? 0.45 : 1);
export const drawClimbing = (g, view, floor, colours) => areas(g, view, floor.climbing, colours.climb, colours.climbEdge, 1);

export function drawStairs(g, view, floor, colours) {
    for (const stairs of floor.stairs ?? []) {
        const [a, b, c, d] = stairCorners(stairs).map(p => view.toS(p));
        const steps = stepCount(stairs, view.s);
        const between = (p, q, i) => [p[0] + (q[0] - p[0]) * i / steps, p[1] + (q[1] - p[1]) * i / steps];
        shape(g, view, stairCorners(stairs));
        g.globalAlpha = floor.under ? 0.45 : 1;
        g.fillStyle = colours.stairs;
        g.fill();
        g.globalAlpha = 1;
        for (let i = 1; i < steps; i++) {
            g.moveTo(...between(a, d, i));
            g.lineTo(...between(b, c, i));
        }
        g.strokeStyle = colours.line;
        g.lineWidth = 1.2;
        g.stroke();
    }
}
