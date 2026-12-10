// How far the scan magnifier may turn, and how far it has to zoom in so the mesh fills it. The view stays in front of
// the wall (within MAX_VIEW of the wall's normal), the loaded segment always covers the whole round lens, and holes in
// the mesh do not come into view. No DOM and no three.js, so it runs in tests as it is.
import { cross, dot, sub, unit } from './scan-lens-wall.js';

/**
 * The widest angle between the view and the wall's normal. 50 degrees still shows how far a hold stands out and what its
 * sides look like; further round the scan's texture smears and the view nears the wall's plane (90 degrees).
 */
export const MAX_VIEW = 50 * Math.PI / 180;
export const MAX_ZOOM = 2.5;    // more than this is blur; the tilt stops instead
export const HOLE_TILT = 0.25;  // radians: this much tilt is always allowed, further only with no hole in the lens
export const FRAME_REACH = 0.08; // radians the picture moves in one frame at most, however far the finger got
const MAX_TURN = 2;             // radians of drag taken into account; past it the view has long reached its limit
const MARGIN = 0.97;            // the lens stays this far inside the segment's edge
const STEP = 0.03;              // radians: the turn goes towards the drag in steps this long, so no limit is jumped over
const MAX_STEPS = 200;
const SETTLED = 1e-3;           // radians: as close to the drag as matters

/**
 * The mesh's turn about the spot for a drag: `aroundUp` radians about the photo's up, then `aroundRight` about its right.
 * Returns the point turned.
 */
export function turnPoint(camera, spot, turn, point) {
    return turner(camera, spot, turn)(point);
}

/** The same turn as a function of the point, its matrix worked out once. */
function turner(camera, spot, [aroundUp, aroundRight]) {
    const r = camera.r, up = [-r[3], -r[4], -r[5]], right = [r[0], r[1], r[2]];
    const [x, y, z] = [[1, 0, 0], [0, 1, 0], [0, 0, 1]].map(axis => rotate(rotate(axis, up, aroundUp), right, aroundRight));
    return point => {
        const a = point[0] - spot[0], b = point[1] - spot[1], c = point[2] - spot[2];
        return [
            spot[0] + x[0] * a + y[0] * b + z[0] * c,
            spot[1] + x[1] * a + y[1] * b + z[1] * c,
            spot[2] + x[2] * a + y[2] * b + z[2] * c,
        ];
    };
}

/** The angle (radians) between the wall's normal and the direction to the camera, with the mesh turned by `turn`. */
export function viewAngle(view, turn) {
    const normal = sub(turnPoint(view.camera, view.spot, turn, view.spot.map((v, i) => v + view.normal[i])), view.spot);
    const toCamera = unit(sub(view.origin, view.spot));
    return Math.acos(Math.max(-1, Math.min(1, dot(normal, toCamera))));
}

/**
 * Where the turned point shows in the lens: [x, y] with the lens' edge at distance 1 from [0, 0] when not zoomed, or
 * null behind the camera. The lens is a circle around the spot, `view.half` wide to each side in the camera's image
 * plane at depth 1, with the spot at `view.centre`.
 */
function inLens(view, turned, point) {
    const { r, t } = view.camera, p = turned(point);
    const [x, y, z] = [0, 3, 6].map((i, k) => r[i] * p[0] + r[i + 1] * p[1] + r[i + 2] * p[2] + t[k]);
    return z <= 1e-6 ? null : [(x / z - view.centre[0]) / view.half, (y / z - view.centre[1]) / view.half];
}

/**
 * How much the lens has to zoom in at this turn so the segment covers all of it: 1 or more, Infinity when no zoom does
 * (the spot is on the segment's edge).
 */
export function fillZoom(view, turn) {
    const turned = turner(view.camera, view.spot, turn);
    const outline = view.rim.map(point => inLens(view, turned, point));
    if (outline.includes(null)) {
        return Infinity;
    }

    const inner = Math.min(...outline.map((a, i) => distanceToSegment(a, outline[(i + 1) % outline.length])));
    return inner > 1e-6 ? Math.max(1, 1 / (inner * MARGIN)) : Infinity;
}

/** Whether any hole of the mesh shows in the lens at this turn and zoom. */
export function holeShows(view, turn, zoom) {
    const turned = turner(view.camera, view.spot, turn);
    return (view.holes || []).some(hole => {
        const at = inLens(view, turned, hole);
        return at !== null && Math.hypot(...at) * zoom < 1;
    });
}

/**
 * The turn and zoom to show for a drag, going from the turn shown now (`from`) towards the dragged one until a limit,
 * and along the limit as far as that brings it closer. So the picture follows the finger without jumps. A view more
 * oblique than MAX_VIEW to begin with (the photo's own) is not turned further out. Where the segment can't fill the lens
 * even unturned (its edge is right there), the picture does not turn. It goes about `reach` radians at most; `more`
 * says it stopped for that and has further to go.
 * `view`: { camera, origin (the camera's place), spot, normal, rim, holes, centre, half }.
 */
export function clampView(view, wanted, from = [0, 0], reach = Infinity) {
    const limit = Math.max(MAX_VIEW, viewAngle(view, [0, 0])) + 1e-6;
    const allowed = turn => {
        if (viewAngle(view, turn) > limit) {
            return false;
        }

        const zoom = fillZoom(view, turn);
        return zoom <= MAX_ZOOM && (Math.hypot(...turn) <= HOLE_TILT || !holeShows(view, turn, zoom));
    };
    if (!allowed([0, 0])) {
        return { turn: [0, 0], zoom: 1, more: false };
    }

    const length = Math.hypot(...wanted), k = length > MAX_TURN ? MAX_TURN / length : 1;
    const target = [wanted[0] * k, wanted[1] * k];
    let turn = allowed(from) ? from : [0, 0], gone = 0, next = null;
    for (let i = 0; i < MAX_STEPS && gone < reach; i++) {
        next = stepToward(turn, target, allowed);
        if (!next) {
            break;
        }

        gone += distance(turn, next);
        turn = next;
    }

    return { turn, zoom: fillZoom(view, turn), more: next !== null && gone >= reach };
}

/** One short step from `turn` towards `target`, or along the limit in the way; null when it can get no closer. */
function stepToward(turn, target, allowed) {
    const away = distance(turn, target);
    if (away < SETTLED) {
        return null;
    }

    const length = Math.min(STEP, away);
    const ahead = turn.map((v, i) => v + (target[i] - v) / away * length);
    if (allowed(ahead)) {
        return ahead;
    }

    // Slide: the step, drawn back towards the unturned picture by no more than its own length.
    const least = 1 - length / Math.max(Math.hypot(...ahead), length);
    const drawn = s => ahead.map(v => v * (least + (1 - least) * s));
    if (allowed(drawn(0))) {
        const slid = drawn(furthest(s => allowed(drawn(s))));
        if (away - distance(slid, target) > SETTLED / 10) {
            return slid;
        }
    }

    const part = s => turn.map((v, i) => v + (ahead[i] - v) * s);
    const s = furthest(x => allowed(part(x)));
    return s * length > SETTLED ? part(s) : null;
}

/** The largest s from 0 to 1 that is still `ok`, where 0 is. */
function furthest(ok) {
    if (ok(1)) {
        return 1;
    }

    let low = 0, high = 1;
    for (let i = 0; i < 8; i++) {
        const middle = (low + high) / 2;
        if (ok(middle)) {
            low = middle;
        } else {
            high = middle;
        }
    }

    return low;
}

function distance(a, b) {
    return Math.hypot(a[0] - b[0], a[1] - b[1]);
}

/** How far the origin is from the segment between `a` and `b`; 0 when the origin lies on it. */
function distanceToSegment(a, b) {
    const x = b[0] - a[0], y = b[1] - a[1], square = x * x + y * y;
    const k = square > 0 ? Math.max(0, Math.min(1, -(a[0] * x + a[1] * y) / square)) : 0;
    return Math.hypot(a[0] + x * k, a[1] + y * k);
}

/** `v` turned by `angle` about the unit vector `axis` (Rodrigues). */
function rotate(v, axis, angle) {
    const c = Math.cos(angle), s = Math.sin(angle), along = dot(axis, v) * (1 - c), side = cross(axis, v);
    return v.map((x, i) => x * c + side[i] * s + axis[i] * along);
}
