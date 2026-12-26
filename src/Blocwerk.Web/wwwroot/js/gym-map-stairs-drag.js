/* What a finger takes hold of on the chosen stairs: a corner, the handle that turns, or the stairs themselves. */
import { inside } from './gym-map-shapes.js';
import { stairCorners } from './gym-map-layers.js';
import { movedStairs, resizedStairs, stairHandles, turnedStairs } from './gym-map-stairs.js';

const far = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);

/* One drag, one step. next(q): the stairs for the finger at q, or null to stay as they are. */
function drag(build, stairs, text, next) {
    const { draft, view } = build;
    draft.begin();
    return {
        move(q) {
            Object.assign(stairs, next(q) ?? {});
            view.paint();
        },
        end: () => build.after(draft.keep(text)),
        cancel() {
            draft.revert();
            view.paint();
        },
    };
}

function resize(build, stairs, index, p) {
    const { draft, view } = build;
    const from = { ...stairs };
    const corner = view.toS(stairCorners(from)[index]);
    const off = [corner[0] - p[0], corner[1] - p[1]];
    return drag(build, stairs, 'Size changed',
        q => resizedStairs(from, index, draft.clamp(view.toW([q[0] + off[0], q[1] + off[1]])), draft.floor));
}

/* The stairs turn as far as the finger goes around their middle. */
function turn(build, stairs, p) {
    const { draft, view } = build;
    const from = { ...stairs };
    const middle = view.toS([from.x, from.y]);
    const angle = q => Math.atan2(q[1] - middle[1], q[0] - middle[0]) * 180 / Math.PI;
    const start = angle(p);
    return drag(build, stairs, 'Stairs turned',
        q => turnedStairs(from, from.turn + angle(q) - start, draft.floor, build.snapping ? view.s : null));
}

function move(build, stairs, p) {
    const { draft, view } = build;
    const from = { ...stairs };
    const start = view.toW(p);
    return drag(build, stairs, 'Stairs moved', q => {
        const now = view.toW(q);
        return movedStairs(from, [now[0] - start[0], now[1] - start[1]], draft.floor);
    });
}

export function grabStairs(build, stairs, p, touch) {
    const { view } = build;
    const { corners, knob } = stairHandles(view, stairs);
    const within = touch ? 26 : 13;
    if (far(p, knob) < within) {
        return turn(build, stairs, p);
    }
    // On small stairs a corner is only taken when it is nearer than the middle, so that they can still be moved.
    const middle = far(p, view.toS([stairs.x, stairs.y]));
    const index = corners.map((c, i) => [far(p, c), i]).sort((a, b) => a[0] - b[0])[0][1];
    if (far(p, corners[index]) < Math.min(within, middle)) {
        return resize(build, stairs, index, p);
    }
    return inside(stairCorners(stairs), view.toW(p)) ? move(build, stairs, p) : null;
}
