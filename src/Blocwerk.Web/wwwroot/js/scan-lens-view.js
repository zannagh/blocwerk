// How far the scan magnifier may turn, and how far it has to zoom in so the mesh fills it. The view stays in front of
// the wall (within MAX_VIEW of the wall's normal at the spot), and the loaded segment always covers the whole round
// lens. No DOM and no three.js, so it runs in tests as it is.

/**
 * The widest angle between the view and the wall's normal. 50 degrees still shows how far a hold stands out and what its
 * sides look like; further round the scan's texture smears and the view nears the wall's plane (90 degrees).
 */
export const MAX_VIEW = 50 * Math.PI / 180;
export const MAX_ZOOM = 2.5;    // more than this is blur; the tilt stops instead
const MAX_TURN = 2;             // radians of drag taken into account; past it the view has long reached its limit
const NORMAL_REACH = 200;       // mm around the spot whose triangles say which way the wall faces
const DEPTH = 200;              // mm off the wall's plane that still counts as wall (not the floor or a far surface)
const SECTORS = 48;             // directions around the spot in which the segment's edge is kept
const GAP = 3;                  // so many directions in a row without a mesh point are bridged, not taken for an edge
const MARGIN = 0.97;            // the lens stays this far inside the segment's edge

/**
 * The wall's normal at the spot, towards the camera at `origin`: the triangles around the spot, weighted by area.
 * With no triangle there, the direction to the camera.
 */
export function wallNormal(pieces, spot, origin) {
    const toCamera = unit(sub(origin, spot)), sum = [0, 0, 0];
    for (const { positions: p, index } of pieces) {
        for (let i = 0; i < index.length; i += 3) {
            const a = index[i] * 3, b = index[i + 1] * 3, c = index[i + 2] * 3;
            const x = (p[a] + p[b] + p[c]) / 3 - spot[0];
            const y = (p[a + 1] + p[b + 1] + p[c + 1]) / 3 - spot[1];
            const z = (p[a + 2] + p[b + 2] + p[c + 2]) / 3 - spot[2];
            if (x * x + y * y + z * z <= NORMAL_REACH * NORMAL_REACH) {
                const n = cross(
                    [p[b] - p[a], p[b + 1] - p[a + 1], p[b + 2] - p[a + 2]],
                    [p[c] - p[a], p[c + 1] - p[a + 1], p[c + 2] - p[a + 2]]);
                const side = dot(n, toCamera) < 0 ? -1 : 1;
                n.forEach((v, k) => { sum[k] += side * v; });
            }
        }
    }

    return Math.hypot(...sum) > 0 ? unit(sum) : toCamera;
}

/**
 * The edge of the segment: going round the spot, the point of the mesh furthest out in each direction along the wall,
 * no further than `radius` mm (all of the mesh within that is loaded). A wide stretch with no mesh has the spot itself;
 * a narrow one is just between two mesh points and is left out.
 */
export function segmentRim(pieces, spot, normal, radius) {
    const e1 = unit(cross(normal, Math.abs(normal[0]) < 0.9 ? [1, 0, 0] : [0, 1, 0])), e2 = cross(normal, e1);
    const reach = new Array(SECTORS).fill(0), rim = Array.from({ length: SECTORS }, () => spot.slice());
    for (const { positions: p } of pieces) {
        for (let i = 0; i < p.length; i += 3) {
            const x = p[i] - spot[0], y = p[i + 1] - spot[1], z = p[i + 2] - spot[2];
            if (Math.abs(x * normal[0] + y * normal[1] + z * normal[2]) > DEPTH) {
                continue;
            }

            const u = x * e1[0] + y * e1[1] + z * e1[2], v = x * e2[0] + y * e2[1] + z * e2[2], out = Math.hypot(u, v);
            const sector = Math.min(SECTORS - 1, Math.floor((Math.atan2(v, u) + Math.PI) / (2 * Math.PI) * SECTORS));
            const within = Math.min(out, radius);
            if (within > reach[sector]) {
                reach[sector] = within;
                const k = within / out;
                rim[sector] = [spot[0] + x * k, spot[1] + y * k, spot[2] + z * k];
            }
        }
    }

    // How many sectors on from sector i, going `step`, the next one with mesh is.
    const next = (i, step) => {
        for (let k = 1; k <= GAP; k++) {
            if (reach[(i + step * k + SECTORS) % SECTORS] > 0) {
                return k;
            }
        }

        return Infinity;
    };
    return rim.filter((_, i) => reach[i] > 0 || next(i, 1) + next(i, -1) > GAP + 1);
}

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
 * How much the lens has to zoom in at this turn so the segment covers all of it: 1 or more, Infinity when no zoom does
 * (the spot is on the segment's edge). The lens is a circle around the spot, `view.half` wide to each side in the
 * camera's image plane at depth 1, with the spot at `view.centre`.
 */
export function fillZoom(view, turn) {
    const { r, t } = view.camera, turned = turner(view.camera, view.spot, turn), outline = [];
    for (const point of view.rim) {
        const p = turned(point);
        const [x, y, z] = [0, 3, 6].map((i, k) => r[i] * p[0] + r[i + 1] * p[1] + r[i + 2] * p[2] + t[k]);
        if (z <= 1e-6) {
            return Infinity;
        }

        outline.push([(x / z - view.centre[0]) / view.half, (y / z - view.centre[1]) / view.half]);
    }

    const inner = Math.min(...outline.map((a, i) => distanceToSegment(a, outline[(i + 1) % outline.length])));
    return inner > 1e-6 ? Math.max(1, 1 / (inner * MARGIN)) : Infinity;
}

/**
 * The turn and zoom to show for a drag. A drag past a limit keeps its direction and stops at the limit, so the picture
 * follows the finger without jumps. A view more oblique than MAX_VIEW to begin with (the photo's own) is not turned
 * further out. Where the segment can't fill the lens even unturned (its edge is right there), the picture does not turn.
 * `view`: { camera, origin (the camera's place), spot, normal, rim, centre, half }.
 */
export function clampView(view, [aroundUp, aroundRight]) {
    const length = Math.hypot(aroundUp, aroundRight), k = length > MAX_TURN ? MAX_TURN / length : 1;
    const wanted = [aroundUp * k, aroundRight * k];
    const limit = Math.max(MAX_VIEW, viewAngle(view, [0, 0])) + 1e-6;
    const allowed = turn => viewAngle(view, turn) <= limit && fillZoom(view, turn) <= MAX_ZOOM;
    if (!allowed([0, 0])) {
        return { turn: [0, 0], zoom: 1 };
    }

    let turn = wanted;
    if (!allowed(wanted)) {
        let low = 0, high = 1;
        for (let i = 0; i < 16; i++) {
            const middle = (low + high) / 2;
            if (allowed([wanted[0] * middle, wanted[1] * middle])) {
                low = middle;
            } else {
                high = middle;
            }
        }

        turn = [wanted[0] * low, wanted[1] * low];
    }

    return { turn, zoom: fillZoom(view, turn) };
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

function sub(a, b) {
    return [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
}

function dot(a, b) {
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}

function cross(a, b) {
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
}

function unit(v) {
    const length = Math.hypot(...v);
    return v.map(x => x / length);
}
