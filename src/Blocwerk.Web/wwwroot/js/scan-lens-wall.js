// What the scan magnifier needs to know about the wall around the pressed spot, read once per press: which way it faces,
// how far the loaded mesh reaches, and where the mesh has holes. No DOM and no three.js, so it runs in tests as it is.
import { inside } from './scan-lens-math.js';

const DEPTH = 200;                  // mm off the wall's plane that still counts as the segment's edge (not the floor)
const HOLE_DEPTH = 300;             // mm off the plane within which a triangle still fills a gap
const SECTORS = 48;                 // directions around the spot in which the segment's edge is kept
const GAP = 3;                      // so many directions in a row without a mesh point are bridged, not taken for an edge
const CELL = 25;                    // mm: the grid on which holes are looked for
const BEYOND = 100;                 // mm past the radius the grid goes, so a hole at the radius is not taken for the edge
const TRIM = [40, 30, 20, 15];      // degrees: the fit drops triangles further than this from it, step by step

/**
 * Which way the wall faces at the spot, towards the camera at `origin`. The geometry model's own facet (a face of the
 * photo with a `normal`) where there is one: holds and volumes do not change it. Else a fit over the whole segment,
 * which also decides between faces whose outlines overlap at the pressed pixel.
 */
export function wallNormal({ faces, px, py, pieces, spot, origin, radius }) {
    const toCamera = unit(sub(origin, spot));
    const facets = (faces || [])
        .filter(face => face.normal && inside(face.outline, px, py))
        .map(face => unit(dot(face.normal, toCamera) < 0 ? face.normal.map(v => -v) : face.normal));
    if (facets.length === 1) {
        return facets[0];
    }

    const fitted = fitNormal(pieces, spot, toCamera, radius);
    return facets.sort((a, b) => dot(b, fitted) - dot(a, fitted))[0] ?? fitted;
}

/**
 * The direction most of the segment faces: its triangles weighted by area, then again and again without the ones that
 * face elsewhere (the sides of holds and volumes). With no triangle there, the direction to the camera.
 */
export function fitNormal(pieces, spot, toCamera, radius) {
    const triangles = [];
    forTriangles(pieces, (a, b, c) => {
        const middle = [0, 1, 2].map(k => (a[k] + b[k] + c[k]) / 3 - spot[k]);
        if (dot(middle, middle) <= radius * radius) {
            const n = cross(sub(b, a), sub(c, a)), size = Math.hypot(...n);
            if (size > 0) {
                const side = dot(n, toCamera) < 0 ? -1 : 1;
                triangles.push({ area: n.map(v => v * side), way: n.map(v => v * side / size) });
            }
        }
    });
    const mean = list => list.reduce((sum, t) => sum.map((v, k) => v + t.area[k]), [0, 0, 0]);
    let normal = triangles.length ? unit(mean(triangles)) : toCamera;
    for (const degrees of TRIM) {
        const near = mean(triangles.filter(t => dot(t.way, normal) >= Math.cos(degrees * Math.PI / 180)));
        normal = Math.hypot(...near) > 0 ? unit(near) : normal;
    }

    return normal;
}

/**
 * The edge of the segment: going round the spot, the point of the mesh furthest out in each direction along the wall,
 * no further than `radius` mm (all of the mesh within that is loaded). A wide stretch with no mesh has the spot itself;
 * a narrow one is just between two mesh points and is left out.
 */
export function segmentRim(pieces, spot, normal, radius) {
    const [e1, e2] = across(normal);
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
 * Places inside the segment where the mesh has nothing: the cells of a grid on the wall's plane that no triangle covers
 * and that mesh surrounds on all sides (what is open to the outside is the edge, which the rim handles). Single cells
 * are left out. Returns their middles, on the plane through the spot.
 */
export function segmentHoles(pieces, spot, normal, radius) {
    const [e1, e2] = across(normal), side = Math.ceil((radius + BEYOND) / CELL) * 2, covered = new Uint8Array(side * side);
    for (const piece of pieces) {
        const flat = onGrid(piece.positions, spot, [e1, e2, normal], side), index = piece.index;
        for (let i = 0; i < index.length; i += 3) {
            cover(covered, side, flat, index[i] * 3, index[i + 1] * 3, index[i + 2] * 3);
        }
    }

    return enclosed(covered, side)
        .map(cell => [(cell % side + 0.5 - side / 2) * CELL, (Math.floor(cell / side) + 0.5 - side / 2) * CELL])
        .filter(([u, v]) => Math.hypot(u, v) <= radius)
        .map(([u, v]) => spot.map((x, k) => x + e1[k] * u + e2[k] * v));
}

/** Each point as [column, row, distance off the plane in mm] on the grid of `side` cells around the spot. */
function onGrid(positions, spot, [e1, e2, normal], side) {
    const flat = new Float32Array(positions.length);
    for (let i = 0; i < positions.length; i += 3) {
        const x = positions[i] - spot[0], y = positions[i + 1] - spot[1], z = positions[i + 2] - spot[2];
        flat[i] = (x * e1[0] + y * e1[1] + z * e1[2]) / CELL + side / 2;
        flat[i + 1] = (x * e2[0] + y * e2[1] + z * e2[2]) / CELL + side / 2;
        flat[i + 2] = Math.abs(x * normal[0] + y * normal[1] + z * normal[2]);
    }

    return flat;
}

/** Marks the cells whose middle the triangle of the points at `a`, `b`, `c` in `p` (see onGrid) covers. */
function cover(covered, side, p, a, b, c) {
    const ax = p[a], ay = p[a + 1], bx = p[b], by = p[b + 1], cx = p[c], cy = p[c + 1];
    const left = Math.max(0, Math.ceil(Math.min(ax, bx, cx) - 0.5)), right = Math.min(side - 1, Math.floor(Math.max(ax, bx, cx) - 0.5));
    const top = Math.max(0, Math.ceil(Math.min(ay, by, cy) - 0.5)), bottom = Math.min(side - 1, Math.floor(Math.max(ay, by, cy) - 0.5));
    // Most triangles are far smaller than a cell and cover no middle.
    if (left > right || top > bottom || Math.min(p[a + 2], p[b + 2], p[c + 2]) > HOLE_DEPTH) {
        return;
    }

    const area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
    if (area === 0) {
        return;
    }

    for (let j = top; j <= bottom; j++) {
        for (let i = left; i <= right; i++) {
            const x = i + 0.5, y = j + 0.5;
            if (((bx - ax) * (y - ay) - (by - ay) * (x - ax)) / area >= -1e-6
                && ((cx - bx) * (y - by) - (cy - by) * (x - bx)) / area >= -1e-6
                && ((ax - cx) * (y - cy) - (ay - cy) * (x - cx)) / area >= -1e-6) {
                covered[j * side + i] = 1;
            }
        }
    }
}

/** The uncovered cells that no path of uncovered cells links to the grid's border, in groups of two or more. */
function enclosed(covered, side) {
    const seen = covered.slice();
    const group = start => {
        const cells = [start];
        seen[start] = 1;
        for (let n = 0; n < cells.length; n++) {
            const x = cells[n] % side, y = Math.floor(cells[n] / side);
            for (const [i, j] of [[x - 1, y], [x + 1, y], [x, y - 1], [x, y + 1]]) {
                if (i >= 0 && i < side && j >= 0 && j < side && !seen[j * side + i]) {
                    seen[j * side + i] = 1;
                    cells.push(j * side + i);
                }
            }
        }

        return cells;
    };
    for (let i = 0; i < side; i++) {
        for (const cell of [i, (side - 1) * side + i, i * side, i * side + side - 1]) {
            if (!seen[cell]) {
                group(cell);
            }
        }
    }

    const holes = [];
    for (let cell = 0; cell < seen.length; cell++) {
        const cells = seen[cell] ? [] : group(cell);
        if (cells.length > 1) {
            holes.push(...cells);
        }
    }

    return holes;
}

function forTriangles(pieces, visit) {
    for (const { positions: p, index } of pieces) {
        const corner = i => [p[index[i] * 3], p[index[i] * 3 + 1], p[index[i] * 3 + 2]];
        for (let i = 0; i < index.length; i += 3) {
            visit(corner(i), corner(i + 1), corner(i + 2));
        }
    }
}

/** Two directions along the wall, at right angles to each other and to its normal. */
function across(normal) {
    const e1 = unit(cross(normal, Math.abs(normal[0]) < 0.9 ? [1, 0, 0] : [0, 1, 0]));
    return [e1, cross(normal, e1)];
}

export function sub(a, b) {
    return [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
}

export function dot(a, b) {
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}

export function cross(a, b) {
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
}

export function unit(v) {
    const length = Math.hypot(...v);
    return v.map(x => x / length);
}
