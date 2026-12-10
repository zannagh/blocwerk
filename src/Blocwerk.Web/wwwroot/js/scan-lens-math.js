// The maths of the scan magnifier: a point on a panel photo to a ray in the wall's world (mm), and where that ray meets
// the scan mesh, whose pieces come in the BWM1 format. No DOM and no three.js, so it runs in tests as it is.

const HEADER = 36;

/** The direction (camera axes: x right, y down, z forward) that the photo pixel (px, py) looks along. */
export function pixelToCamera(camera, px, py) {
    const xd = (px - camera.cx) / camera.f, yd = (py - camera.cy) / camera.f;
    let x = xd, y = yd;
    for (let i = 0; i < 12; i++) {
        const q = x * x + y * y, s = 1 + camera.k1 * q + camera.k2 * q * q;
        x = xd / s;
        y = yd / s;
    }

    return [x, y, 1];
}

/** The photo pixel that shows the world point, or null when it lies behind the camera. */
export function worldToPixel(camera, p) {
    const [x, y, z] = rotate(camera.r, p).map((v, i) => v + camera.t[i]);
    if (z <= 1e-6) {
        return null;
    }

    const u = x / z, v = y / z, q = u * u + v * v, s = 1 + camera.k1 * q + camera.k2 * q * q;
    return [camera.f * s * u + camera.cx, camera.f * s * v + camera.cy];
}

/** The ray of the photo pixel: { origin, direction } in wall-model mm, the direction with length 1. */
export function photoRay(camera, px, py) {
    const d = turnBack(camera.r, pixelToCamera(camera, px, py));
    const length = Math.hypot(d[0], d[1], d[2]);
    return { origin: turnBack(camera.r, camera.t).map(v => -v), direction: d.map(v => v / length) };
}

/** How far along the ray it enters the box [min, max], or null when it misses. */
export function boxEntry(ray, min, max) {
    let near = 0, far = Infinity;
    for (let i = 0; i < 3; i++) {
        const o = ray.origin[i], d = ray.direction[i];
        if (Math.abs(d) < 1e-12) {
            if (o < min[i] || o > max[i]) {
                return null;
            }
        } else {
            const a = (min[i] - o) / d, b = (max[i] - o) / d;
            near = Math.max(near, Math.min(a, b));
            far = Math.min(far, Math.max(a, b));
        }
    }

    return near <= far ? near : null;
}

/** The pieces whose box the ray passes through, nearest first: [{ chunk, distance }]. */
export function chunksAlong(ray, chunks) {
    return chunks.map(chunk => ({ chunk, distance: boxEntry(ray, chunk.min, chunk.max) }))
        .filter(hit => hit.distance !== null)
        .sort((a, b) => a.distance - b.distance);
}

/** The pieces whose box comes within `radius` mm of the point. */
export function chunksNear(point, chunks, radius) {
    return chunks.filter(chunk => {
        const away = point.map((v, i) => Math.max(chunk.min[i] - v, 0, v - chunk.max[i]));
        return Math.hypot(...away) <= radius;
    });
}

/** Reads a BWM1 piece: { positions (mm), uvs, index }. Throws when the data is not one whole piece. */
export function readChunk(buffer) {
    const view = new DataView(buffer);
    if (buffer.byteLength < HEADER || view.getUint32(0, false) !== 0x42574d31) {
        throw new Error('not a mesh piece');
    }

    const vertices = view.getUint32(4, true), indices = view.getUint32(8, true);
    if (buffer.byteLength !== HEADER + vertices * 12 + indices * 2) {
        throw new Error('the mesh piece is cut off');
    }

    const at = (offset, i) => view.getFloat32(offset + i * 4, true);
    const packed = new Uint16Array(buffer, HEADER, vertices * 4);
    const positions = new Float32Array(vertices * 3);
    for (let v = 0; v < vertices; v++) {
        for (let i = 0; i < 3; i++) {
            positions[v * 3 + i] = at(12, i) + packed[v * 4 + i] / 65535 * at(24, i);
        }
    }

    const index = new Uint16Array(buffer, HEADER + vertices * 12, indices);
    if (index.some(i => i >= vertices)) {
        throw new Error('the mesh piece names a point it does not have');
    }

    return { positions, uvs: new Uint16Array(buffer, HEADER + vertices * 8, vertices * 2), index };
}

/** How far along the ray it first meets the piece (either side of a triangle), or null. Allocates nothing per triangle. */
export function meshHit(ray, piece) {
    const p = piece.positions, index = piece.index;
    const [dx, dy, dz] = ray.direction, [ox, oy, oz] = ray.origin;
    let best = null;
    for (let i = 0; i < index.length; i += 3) {
        const a = index[i] * 3, b = index[i + 1] * 3, c = index[i + 2] * 3;
        const ax = p[a], ay = p[a + 1], az = p[a + 2];
        const e1x = p[b] - ax, e1y = p[b + 1] - ay, e1z = p[b + 2] - az;
        const e2x = p[c] - ax, e2y = p[c + 1] - ay, e2z = p[c + 2] - az;
        const hx = dy * e2z - dz * e2y, hy = dz * e2x - dx * e2z, hz = dx * e2y - dy * e2x;
        const det = e1x * hx + e1y * hy + e1z * hz;
        if (Math.abs(det) < 1e-9) {
            continue;
        }

        const sx = ox - ax, sy = oy - ay, sz = oz - az;
        const u = (sx * hx + sy * hy + sz * hz) / det;
        if (u < 0 || u > 1) {
            continue;
        }

        const qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
        const v = (dx * qx + dy * qy + dz * qz) / det, t = (e2x * qx + e2y * qy + e2z * qz) / det;
        if (v >= 0 && u + v <= 1 && t > 0 && (best === null || t < best)) {
            best = t;
        }
    }

    return best;
}

/**
 * The world point the ray first meets, or null. `load(chunk)` gives a piece (a promise); pieces are loaded nearest
 * first, and only until no further one can be in front of the hit.
 */
export async function findSpot(ray, chunks, load) {
    let best = null;
    for (const { chunk, distance } of chunksAlong(ray, chunks)) {
        if (best !== null && distance > best) {
            break;
        }

        const hit = meshHit(ray, await load(chunk));
        if (hit !== null && (best === null || hit < best)) {
            best = hit;
        }
    }

    return best === null ? null : ray.origin.map((v, i) => v + ray.direction[i] * best);
}

/**
 * Whether the magnifier may turn into 3D at the photo pixel: the pixel lies on a face that allows it, and no other face
 * comes into its square (`span` photo pixels a side). Off every face it stays a photo.
 */
export function lensAllowed(faces, px, py, span) {
    const list = faces || [];
    return list.some(face => face.lens && inside(face.outline, px, py))
        && !list.some(face => !face.lens && touchesSquare(face.outline, px, py, span / 2));
}

/** Whether the point lies inside the outline (a list of [x, y] corners). */
export function inside(outline, x, y) {
    let odd = false;
    outline.forEach(([ax, ay], i) => {
        const [bx, by] = outline[(i + 1) % outline.length];
        if ((ay > y) !== (by > y) && x < (bx - ax) * (y - ay) / (by - ay) + ax) {
            odd = !odd;
        }
    });
    return odd;
}

/** Whether the outline covers the square's middle or any of its edges enters the square. */
function touchesSquare(outline, x, y, half) {
    return inside(outline, x, y) || outline.some(([ax, ay], i) => {
        const [bx, by] = outline[(i + 1) % outline.length];
        const ray = { origin: [ax, ay, 0], direction: [bx - ax, by - ay, 0] };
        const entry = boxEntry(ray, [x - half, y - half, 0], [x + half, y + half, 0]);
        return entry !== null && entry <= 1;
    });
}

function rotate(r, v) {
    return [0, 3, 6].map(i => r[i] * v[0] + r[i + 1] * v[1] + r[i + 2] * v[2]);
}

function turnBack(r, v) {
    return [0, 1, 2].map(i => r[i] * v[0] + r[i + 3] * v[1] + r[i + 6] * v[2]);
}
