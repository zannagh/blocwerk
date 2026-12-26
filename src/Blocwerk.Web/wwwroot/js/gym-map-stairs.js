/*
 * Stairs as they are put, moved, sized and turned. No DOM. Stairs are { x, y, width, height, turn }: x and y the middle,
 * turn in degrees clockwise. What would leave the floor answers null.
 */
import { edges, segment } from './gym-map-shapes.js';
import { stairCorners } from './gym-map-layers.js';

const SIZE = [2, 3.6];
const LEAST = 0.4;
const NEAR = 40; // pixels: lines this close to the stairs give their direction
const HOLD = 6; // degrees
const STEM = 34; // pixels from the edge to the handle that turns
const MARGIN = 14; // pixels that handle keeps from the canvas's edge

const round = n => Math.round(n * 100) / 100;
// Rounded last, as the server stores it: a lost answer is compared with what was sent, digit by digit.
const degrees = n => round(((n % 360) + 360) % 360) % 360;
const turnBy = ([x, y], turn) => {
    const [cos, sin] = [Math.cos(turn * Math.PI / 180), Math.sin(turn * Math.PI / 180)];
    return [x * cos - y * sin, x * sin + y * cos];
};

export function onFloor(stairs, { width, height }) {
    return stairCorners(stairs).every(([x, y]) => x > -0.01 && x < width + 0.01 && y > -0.01 && y < height + 0.01);
}

/* The usual size, smaller where that is more than half of the floor's side; never outside. */
export function newStairs(floor, [x, y]) {
    const k = Math.min(1, floor.width / (SIZE[0] * 2), floor.height / (SIZE[1] * 2));
    const [width, height] = SIZE.map(n => round(n * k));
    const within = (n, half, most) => round(Math.max(half, Math.min(most - half, n)));
    return { x: within(x, width / 2, floor.width), y: within(y, height / 2, floor.height), width, height, turn: 0 };
}

/* Moved by `by`, as far as every corner stays on the floor. */
export function movedStairs(stairs, by, floor) {
    const corners = stairCorners(stairs);
    const [x, y] = [0, 1].map(axis => {
        const all = corners.map(c => c[axis]);
        const d = Math.max(-Math.min(...all), Math.min([floor.width, floor.height][axis] - Math.max(...all), by[axis]));
        return round([stairs.x, stairs.y][axis] + d);
    });
    return { ...stairs, x, y };
}

/* Corner `index` (as stairCorners counts) goes to `to`; the one across stays. */
export function resizedStairs(stairs, index, to, floor) {
    const [a, b] = [[-1, -1], [1, -1], [1, 1], [-1, 1]][index];
    const fixed = stairCorners(stairs)[(index + 2) % 4];
    const local = turnBy([to[0] - fixed[0], to[1] - fixed[1]], -stairs.turn);
    const width = round(Math.max(LEAST, a * local[0]));
    const height = round(Math.max(LEAST, b * local[1]));
    const middle = turnBy([a * width / 2, b * height / 2], stairs.turn);
    const next = { ...stairs, x: round(fixed[0] + middle[0]), y: round(fixed[1] + middle[1]), width, height };
    return onFloor(next, floor) ? next : null;
}

/* How far a line is from the stairs, in units of the floor. */
function away(stairs, a, b) {
    const corners = stairCorners(stairs);
    return Math.min(
        ...[...corners, [stairs.x, stairs.y]].map(c => segment(a, b, c)),
        ...edges(corners, true).flatMap(([p, q]) => [segment(p, q, a), segment(p, q, b)]));
}

/* The turns along or square to the lines near the stairs, and every 45 degrees. */
function holds(stairs, floor, scale) {
    const lines = [
        ...(floor.outline ? edges(floor.outline, true) : []),
        ...floor.sections.filter(s => s.points).flatMap(s => edges(s.points, true)),
        ...floor.walls.flatMap(w => edges(w.points, false)),
    ].filter(([a, b]) => away(stairs, a, b) * scale <= NEAR);
    const along = lines.map(([a, b]) => Math.atan2(b[1] - a[1], b[0] - a[0]) * 180 / Math.PI);
    return [0, 45, ...along].flatMap(d => [0, 90, 180, 270].map(k => degrees(d + k)));
}

/* Turned to `turn`; with `scale`, the view's pixels per unit, it holds on to what is within a few degrees. */
export function turnedStairs(stairs, turn, floor, scale = null) {
    let best = degrees(turn);
    let nearest = HOLD;
    for (const hold of scale ? holds(stairs, floor, scale) : []) {
        const far = Math.abs(((hold - turn) % 360 + 540) % 360 - 180);
        if (far <= nearest) {
            [best, nearest] = [hold, far];
        }
    }
    const next = { ...stairs, turn: best };
    return onFloor(next, floor) ? next : null;
}

/* Where the handles are on the screen. The one that turns is beyond the top edge, or the bottom one when that is off the canvas. */
export function stairHandles(view, stairs) {
    const corners = stairCorners(stairs).map(p => view.toS(p));
    const beyond = side => {
        const [x, y] = view.toS([stairs.x, stairs.y]);
        const half = stairs.height / 2 * view.s;
        const [a, b] = turnBy([0, side * half], stairs.turn);
        const [c, d] = turnBy([0, side * (half + STEM)], stairs.turn);
        return { from: [x + a, y + b], knob: [x + c, y + d] };
    };
    const top = beyond(-1);
    const [u, v] = top.knob;
    const off = u < MARGIN || v < MARGIN || u > view.w - MARGIN || v > view.h - MARGIN;
    return { corners, ...(off ? beyond(1) : top) };
}
