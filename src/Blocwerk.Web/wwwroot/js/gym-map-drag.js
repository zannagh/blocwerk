/*
 * What a finger takes hold of on the builder's canvas: a point, a shape, a label or a new point. A drag is what View's
 * grab hook returns: move, end, cancel and live (it starts at once, without the finger having moved).
 */
import { inside } from './gym-map-shapes.js';
import { nice } from './gym-map-draft.js';
import { shownLabels } from './gym-map-room.js';
import { crosses, foot, shapeFault } from './gym-map-snap.js';
import { grabStairs } from './gym-map-stairs-drag.js';

const same = (a, b) => a[0] === b[0] && a[1] === b[1];

export function nearPoint(build, p, within) {
    let best = -1;
    let nearest = within;
    (build.draft.shape?.points ?? []).forEach((q, i) => {
        const [x, y] = build.view.toS(q);
        const far = Math.hypot(x - p[0], y - p[1]);
        if (far < nearest) {
            [best, nearest] = [i, far];
        }
    });
    return best;
}

/* The line of the points within reach of p: { index (where a new point goes), p }. */
export function nearLine(view, points, closed, p, within) {
    const spot = view.toW(p);
    let best = null;
    let nearest = within;
    points.slice(0, closed ? undefined : -1).forEach((a, i) => {
        const on = foot(a, points[(i + 1) % points.length], spot);
        const far = Math.hypot(on[0] - spot[0], on[1] - spot[1]) * view.s;
        if (far < nearest) {
            [best, nearest] = [{ index: i + 1, p: nice(on) }, far];
        }
    });
    return best;
}

export const labelAt = (build, p) => shownLabels(build.view, build.draft.floor, build.draft.chosen?.id).find(label => {
    const [x, y] = build.view.toS(label.at);
    return Math.abs(p[0] - x) < Math.max(26, label.text.length * 4) && Math.abs(p[1] - y) < 20;
});

/* The point keeps its distance to the finger, so it can be taken from beside it. Sections that share a corner move together. */
function dragPoint(build, index, p) {
    const { draft, view } = build;
    const { kind, id } = draft.chosen;
    const had = draft.point;
    const shape = draft.shape;
    const from = [...shape.points[index]];
    const start = view.toS(from);
    const off = [start[0] - p[0], start[1] - p[1]];
    const mates = kind === 'section'
        ? draft.floor.sections.flatMap(s => (s.points ?? []).flatMap((q, n) => (same(q, from) ? [{ id: s.id, points: s.points, n }] : [])))
        : [{ id, points: shape.points, n: index }];
    const skip = (k, other, n) => k === kind && mates.some(m => m.id === other && m.n === n);
    const near = mates.flatMap(({ points, n }) => [1, points.length - 1].map(step => [...points[(n + step) % points.length]]));
    draft.point = index;
    draft.begin();
    build.hold(p, { p: from, kind: '' });
    return {
        move(q) {
            const held = build.snap([q[0] + off[0], q[1] + off[1]], { skip, near });
            held.p = draft.clamp(held.p);
            mates.forEach(m => { m.points[m.n] = [...held.p]; });
            build.hold(q, held);
        },
        end() {
            build.release();
            const closed = kind !== 'wall';
            const refused = mates.some(m => crosses(m.points, closed))
                ? 'Its lines would cross, so the point went back'
                : mates.map(m => shapeFault(m.points, closed, kind)).find(Boolean);
            if (refused) {
                draft.revert();
                build.after({ refused });
                return;
            }
            build.after(draft.keep(mates.length > 1 ? `Corner of ${mates.length} sections moved` : 'Point moved'));
        },
        cancel() {
            draft.revert();
            draft.point = had;
            build.release();
        },
    };
}

/* The shape goes with the finger; a corner that comes near a point or a line of another one holds on to it. */
function dragShape(build, p) {
    const { draft, view } = build;
    const { kind, id } = draft.chosen;
    const { points, name } = draft.shape;
    const from = points.map(q => [...q]);
    const start = view.toW(p);
    const skip = (k, other) => k === kind && other === id;
    const floor = draft.floor;
    // How far it can go without a corner leaving the floor.
    const limit = (d, axis) => {
        const all = from.map(q => q[axis]);
        return Math.max(-Math.min(...all), Math.min([floor.width, floor.height][axis] - Math.max(...all), d));
    };
    const put = d => from.forEach((q, i) => { points[i] = nice([q[0] + limit(d[0], 0), q[1] + limit(d[1], 1)]); });
    draft.begin();
    return {
        move(q) {
            const now = view.toW(q);
            const by = [now[0] - start[0], now[1] - start[1]];
            let best = null;
            for (const a of from) {
                const at = [a[0] + by[0], a[1] + by[1]];
                const held = build.snap(view.toS(at), { skip });
                const far = Math.hypot(held.p[0] - at[0], held.p[1] - at[1]) + (held.kind === 'edge' ? 0.2 : 0);
                if ((held.kind === 'point' || held.kind === 'edge') && (!best || far < best.far)) {
                    best = { far, by: [held.p[0] - a[0], held.p[1] - a[1]] };
                }
            }
            put(best?.by ?? by);
            view.paint();
        },
        end: () => build.after(draft.keep(`${name} moved`)),
        cancel() {
            draft.revert();
            view.paint();
        },
    };
}

function dragLabel(build, label, p) {
    const { draft, view } = build;
    const from = [...label.at];
    const start = view.toW(p);
    draft.begin();
    return {
        move(q) {
            const now = view.toW(q);
            label.at = draft.clamp(nice([from[0] + now[0] - start[0], from[1] + now[1] - start[1]]));
            view.paint();
        },
        end: () => build.after(draft.keep(`“${label.text}” moved`)),
        cancel() {
            draft.revert();
            view.paint();
        },
    };
}

/* A tap sets the point; with the finger held down one looks for the spot first. */
function dragNew(build, p) {
    let held = build.snapNew(p);
    const move = q => {
        held = build.snapNew(q);
        build.hold(q, held);
    };
    build.hold(p, held);
    return {
        live: true,
        move,
        end() {
            build.release();
            build.after(build.draft.addPoint(held));
        },
        cancel: () => build.release(),
    };
}

export function grab(build, p, touch) {
    const { draft, view } = build;
    if (draft.drawsNow) {
        return dragNew(build, p);
    }
    const shape = draft.shape;
    if (!shape) {
        return null;
    }
    const point = nearPoint(build, p, touch ? 30 : 14);
    if (point >= 0) {
        return dragPoint(build, point, p);
    }
    if (draft.tool !== 'move') {
        return null;
    }
    if (shape.label) {
        return labelAt(build, p) === shape.label ? dragLabel(build, shape.label, p) : null;
    }
    if (shape.stairs) {
        return grabStairs(build, shape.stairs, p, touch);
    }
    const on = shape.closed ? inside(shape.points, view.toW(p)) : nearLine(view, shape.points, false, p, 18);
    return on ? dragShape(build, p) : null;
}
