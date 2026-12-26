/* What the builder's canvas shows: grid, floor, labels, the chosen shape's handles, the drawing and what it holds on to. */
import { drawFloor } from './gym-map-draw.js';
import { edges } from './gym-map-shapes.js';
import { handleSize, shownLabels } from './gym-map-room.js';
import { stairHandles } from './gym-map-stairs.js';

function line(g, view, points, closed, colour, width) {
    g.beginPath();
    points.map(p => view.toS(p)).forEach(([x, y], i) => (i ? g.lineTo(x, y) : g.moveTo(x, y)));
    if (closed) {
        g.closePath();
    }
    g.strokeStyle = colour;
    g.lineWidth = width;
    g.stroke();
}

function ring(g, [x, y], radius, fill, edge, width = 2.4) {
    g.beginPath();
    g.arc(x, y, radius, 0, 7);
    g.fillStyle = fill;
    g.fill();
    g.lineWidth = width;
    g.strokeStyle = edge;
    g.stroke();
}

function grid(g, view, { width, height, under }, colours) {
    const [left, top] = view.toS([0, 0]);
    const [right, bottom] = view.toS([width, height]);
    g.fillStyle = colours.surface;
    g.fillRect(left, top, right - left, bottom - top);
    // No grid under a picture: its own lines are what is traced.
    if (under) {
        return;
    }
    g.beginPath();
    for (let x = 0; x <= width; x += 2) {
        const at = Math.round(view.toS([x, 0])[0]) + 0.5;
        g.moveTo(at, top);
        g.lineTo(at, bottom);
    }
    for (let y = 0; y <= height; y += 2) {
        const at = Math.round(view.toS([0, y])[1]) + 0.5;
        g.moveTo(left, at);
        g.lineTo(right, at);
    }
    g.strokeStyle = colours.grid;
    g.lineWidth = 1;
    g.stroke();
}

/* Every label that has room, also one a wall runs through once zoomed in: here it has to be found to be changed. */
function labels(g, view, floor, colours, chosen) {
    g.font = '600 12.5px \'Manrope\', ui-sans-serif, system-ui, sans-serif';
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    g.fillStyle = floor.under ? colours.head : colours.soft;
    for (const { text, at } of shownLabels(view, floor, chosen)) {
        // Over a picture of any colour the words keep an edge of the page's own ground.
        if (floor.under) {
            g.strokeStyle = colours.surface;
            g.lineWidth = 4;
            g.lineJoin = 'round';
            g.strokeText(text, ...view.toS(at));
        }
        g.fillText(text, ...view.toS(at));
    }
}

/* The accent line around the chosen stairs, a handle at each corner and one on a stem that turns them. */
function stairs(g, view, shape, colours) {
    const { corners, from, knob } = stairHandles(view, shape);
    g.beginPath();
    corners.forEach(([x, y], i) => (i ? g.lineTo(x, y) : g.moveTo(x, y)));
    g.closePath();
    g.moveTo(...from);
    g.lineTo(...knob);
    g.strokeStyle = colours.accent;
    g.lineWidth = 2.4;
    g.stroke();
    corners.forEach(c => ring(g, c, 6, '#fff', colours.accent, 2.1));
    ring(g, knob, 8, colours.accent, '#fff');
}

function chosen(g, view, draft, colours) {
    const shape = draft.shape;
    if (!shape) {
        return;
    }
    if (shape.stairs) {
        stairs(g, view, shape.stairs, colours);
        return;
    }
    if (shape.label) {
        const [x, y] = view.toS(shape.label.at);
        const half = g.measureText(shape.label.text).width / 2 + 9;
        g.beginPath();
        g.roundRect(x - half, y - 14, half * 2, 28, 9);
        g.strokeStyle = colours.accent;
        g.lineWidth = 2.4;
        g.stroke();
        return;
    }
    if (draft.chosen.kind !== 'section') {
        line(g, view, shape.points, shape.closed, colours.accent, 3);
    }
    // A small ring in the middle of a long line: a tap there adds a point.
    for (const [p, q] of edges(shape.points, shape.closed)) {
        const a = view.toS(p);
        const b = view.toS(q);
        if (Math.hypot(a[0] - b[0], a[1] - b[1]) > 64) {
            ring(g, [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], 3.6, colours.surface, colours.accent);
        }
    }
    const size = handleSize(view, shape.points, shape.closed);
    shape.points.forEach((q, i) => {
        const on = i === draft.point;
        ring(g, view.toS(q), on ? size + 3 : size, on ? colours.accent : '#fff', on ? '#fff' : colours.accent, 1.2 + size * 0.15);
    });
}

function unfinished(g, view, draft, held, colours, inLens) {
    const set = draft.drawing?.points ?? [];
    const points = held && draft.drawsNow ? [...set, held.p] : set;
    const wall = draft.tool === 'wall';
    if (!points.length) {
        return;
    }
    if (points.length > 2 && !wall) {
        line(g, view, points, true, 'transparent', 0);
        // A climbing wall and mats look as they will; the climbing wall's colour lets through by itself.
        const own = { climbing: colours.climb, mats: colours.mats }[draft.tool];
        g.globalAlpha = own ? 1 : 0.6;
        g.fillStyle = own ?? colours.fresh;
        g.fill();
        g.globalAlpha = 1;
    }
    line(g, view, points, false, colours.accent, wall ? 5 : 3);
    if (!inLens) {
        set.forEach((q, i) =>
            ring(g, view.toS(q), !i && !wall && set.length > 2 ? 11 : 7, i ? '#fff' : colours.accent, i ? colours.accent : '#fff'));
    }
}

/* What the point holds on to. */
function holding(g, view, held, colours) {
    const at = view.toS(held.p);
    g.save();
    g.setLineDash([5, 5]);
    for (const q of held.guides ?? []) {
        line(g, view, [q, held.p], false, colours.accent, 1.6);
    }
    g.setLineDash([]);
    if (held.kind === 'edge') {
        g.globalAlpha = 0.45;
        line(g, view, [held.a, held.b], false, colours.accent, 6);
    }
    if (held.kind === 'point' || held.kind === 'start') {
        g.beginPath();
        g.arc(...at, 16, 0, 7);
        g.strokeStyle = colours.accent;
        g.lineWidth = 2.4;
        g.stroke();
    }
    g.restore();
}

/* held: what snapTo gave for the finger that is down, else null. under: the picture to trace, else null. */
export function drawScene(g, view, draft, held, colours, { inLens = false, under = null } = {}) {
    const floor = { ...draft.drawn(), under };
    grid(g, view, floor, colours);
    drawFloor(g, view, { ...floor, labels: [] }, colours, draft.chosen?.kind === 'section' ? draft.chosen.id : null);
    if (!inLens) {
        labels(g, view, floor, colours, draft.chosen?.id);
        chosen(g, view, draft, colours);
    }
    unfinished(g, view, draft, held, colours, inLens);
    if (held) {
        holding(g, view, held, colours);
    }
}
