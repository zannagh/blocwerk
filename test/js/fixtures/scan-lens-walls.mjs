// Synthetic walls for the scan magnifier's tests, and its two modules loaded for them.
import { readFileSync } from 'node:fs';

const load = (name, swap = {}) => {
    let source = readFileSync(new URL(`../../../src/Blocwerk.Web/wwwroot/js/${name}`, import.meta.url), 'utf8');
    for (const [from, to] of Object.entries(swap)) {
        source = source.replace(`'./${from}'`, JSON.stringify(to));
    }

    return 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');
};
const mathUrl = load('scan-lens-math.js');
const wallUrl = load('scan-lens-wall.js', { 'scan-lens-math.js': mathUrl });
export const wallModule = await import(wallUrl);
export const viewModule = await import(load('scan-lens-view.js', { 'scan-lens-wall.js': wallUrl }));

export const DEGREES = Math.PI / 180;
// A camera at the origin looking along +z; the wall goes through the spot.
export const CAMERA = { r: [1, 0, 0, 0, 1, 0, 0, 0, 1], t: [0, 0, 0] };
export const DISTANCE = 2500, SPOT = [0, 0, DISTANCE], RADIUS = 400;

/**
 * The wall's directions: `oblique` turns it about the vertical, `overhang` about the horizontal axis (radians).
 * Returns { along, down, out } (out: its normal, towards the camera).
 */
export function axes({ oblique = 0, overhang = 0 } = {}) {
    const along = [Math.cos(oblique), 0, Math.sin(oblique)];
    const down = [-Math.sin(oblique) * Math.sin(overhang), Math.cos(overhang), Math.cos(oblique) * Math.sin(overhang)];
    const out = [
        down[1] * along[2] - down[2] * along[1], down[2] * along[0] - down[0] * along[2], down[0] * along[1] - down[1] * along[0]];
    return { along, down, out };
}

/** A flat piece of 20 mm squares: u from `left` to `right`, v from `top` to `bottom`, placed by `at(u, v)`. */
export function grid({ left = -500, right = 500, top = -500, bottom = 500 }, at, skip = () => false) {
    const positions = [], index = [], step = 20;
    const columns = Math.round((right - left) / step), rows = Math.round((bottom - top) / step);
    for (let j = 0; j <= rows; j++) {
        for (let i = 0; i <= columns; i++) {
            positions.push(...at(left + i * step, top + j * step));
        }
    }

    for (let j = 0; j < rows; j++) {
        for (let i = 0; i < columns; i++) {
            const a = j * (columns + 1) + i, b = a + 1, c = a + columns + 2, d = a + columns + 1;
            if (!skip(left + (i + 0.5) * step, top + (j + 0.5) * step)) {
                index.push(a, b, c, a, c, d);
            }
        }
    }

    return { positions: new Float32Array(positions), index: new Uint32Array(index) };
}

/** A wall through the spot; `hole`: [uMin, uMax, vMin, vMax] left out of it. */
export function wall(shape = {}) {
    const { along, down } = axes(shape), { hole } = shape;
    return grid(
        shape,
        (u, v) => SPOT.map((x, k) => x + along[k] * u + down[k] * v),
        (u, v) => !!hole && u > hole[0] && u < hole[1] && v > hole[2] && v < hole[3]);
}

/** The view of the spot on those pieces, with a lens that shows `across` mm of the wall when not zoomed. */
export function viewOf(pieces, { across = 440, faces } = {}) {
    const origin = [0, 0, 0];
    const normal = wallModule.wallNormal({ faces, px: 0, py: 0, pieces, spot: SPOT, origin, radius: RADIUS });
    return {
        camera: CAMERA, origin, spot: SPOT, normal, centre: [0, 0], half: across / 2 / DISTANCE,
        rim: wallModule.segmentRim(pieces, SPOT, normal, RADIUS), holes: wallModule.segmentHoles(pieces, SPOT, normal, RADIUS),
    };
}

/** Drags in every direction, from none to far past any limit. */
export function drags() {
    const list = [];
    for (let direction = 0; direction < 360; direction += 15) {
        for (const length of [0, 0.2, 0.5, 0.8, 1, 1.4, 2, 5, 40]) {
            list.push([length * Math.cos(direction * DEGREES), length * Math.sin(direction * DEGREES)]);
        }
    }

    return list;
}

/** Whether every point on the rim of the round lens shows wall: its ray meets the wall inside the wall's own square. */
export function covered(shape, view, { turn, zoom }) {
    const { left = -500, right = 500, top = -500, bottom = 500 } = shape;
    const turned = d => viewModule.turnPoint(CAMERA, SPOT, turn, SPOT.map((x, k) => x + d[k])).map((x, k) => x - SPOT[k]);
    const { along, down, out } = axes(shape), a = turned(along), b = turned(down), n = turned(out);
    const dot = (p, q) => p[0] * q[0] + p[1] * q[1] + p[2] * q[2];
    for (let angle = 0; angle < 360; angle += 3) {
        const ray = [view.half / zoom * Math.cos(angle * DEGREES), view.half / zoom * Math.sin(angle * DEGREES), 1];
        const t = dot(SPOT, n) / dot(ray, n);
        const hit = ray.map((x, k) => x * t - SPOT[k]);
        const u = dot(hit, a), v = dot(hit, b);
        if (!(t > 0 && u >= left - 1 && u <= right + 1 && v >= top - 1 && v <= bottom + 1)) {
            return false;
        }
    }

    return true;
}
