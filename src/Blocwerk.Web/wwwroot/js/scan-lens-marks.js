// The boulder's marked holds in the 3D magnifier. The photo overlay's outlines (read by scan-lens-hook.js, in photo
// pixels) are cast onto the scan mesh, so they tilt with it, and drawn over the 3D picture in the overlay's own colours
// and widths. No DOM and no three.js, so it runs in tests as it is.
import { chunksAlong, meshHit, photoRay } from './scan-lens-math.js';

const GLOW_FADE = 0.7; // a blurred stroke drawn wider is this much fainter, about as bright as the blur looks
export const MAX_HITS = 20000;  // mesh points remembered; the longest unused go first
export const MAX_MISSES = 5000; // fewer: each key also names its set of pieces

/** The marks with a point within `reach` photo pixels of (px, py): the ones the magnifier can show. */
export function marksNear(marks, px, py, reach) {
    return (marks || []).filter(mark => mark.rings.some(ring =>
        ring.some(([x, y]) => Math.abs(x - px) <= reach && Math.abs(y - py) <= reach)));
}

/**
 * The marks with every outline point moved into the wall's world (mm): where its photo ray first meets the loaded
 * pieces, or, off them, as far along the ray as `spot` is from the camera. No mark is ever left out: the photo
 * magnifier showed it, so the 3D one does too. `pieces`: [{ chunk, piece }], already loaded. `hits` (a Map kept by the
 * lens) remembers the mesh points found before, so a later press near the same holds casts only what is new; `misses`
 * (a Set) remembers the points that met no mesh, for the same set of pieces only: other pieces may be hit there.
 */
export function placeMarks(marks, camera, pieces, spot, hits = new Map(), misses = new Set()) {
    const set = pieces.map(p => p.chunk.sha ?? [...p.chunk.min, ...p.chunk.max].join()).sort().join(';') + '|';
    const pieceOf = new Map(pieces.map(p => [p.chunk, p.piece]));
    const chunks = pieces.map(p => p.chunk);
    const eye = photoRay(camera, camera.cx, camera.cy).origin;
    const depth = Math.hypot(...spot.map((v, i) => v - eye[i]));
    const placed = new Map();

    function cast(x, y) {
        const ray = photoRay(camera, x, y);
        let best = null;
        if (misses.has(set + key(x, y))) {
            misses.delete(set + key(x, y));
            misses.add(set + key(x, y)); // used again: last to be trimmed
            return ray.origin.map((v, i) => v + ray.direction[i] * depth);
        }

        for (const { chunk, distance } of chunksAlong(ray, chunks)) {
            if (best !== null && distance > best) {
                break;
            }

            const hit = meshHit(ray, pieceOf.get(chunk));
            if (hit !== null && (best === null || hit < best)) {
                best = hit;
            }
        }

        const point = ray.origin.map((v, i) => v + ray.direction[i] * (best ?? depth));
        if (best !== null) {
            hits.set(key(x, y), point);
            trim(hits, MAX_HITS);
        } else {
            misses.add(set + key(x, y));
            trim(misses, MAX_MISSES);
        }

        return point;
    }

    // The overlay draws one outline several times (glow, casing, colour, light line): each point is cast once.
    function place([x, y]) {
        const k = key(x, y);
        if (!placed.has(k)) {
            placed.set(k, reuse(k) ?? cast(x, y));
        }

        return placed.get(k);
    }

    /** The remembered mesh point, moved to the end of the trim order. */
    function reuse(k) {
        const point = hits.get(k);
        if (point) {
            hits.delete(k);
            hits.set(k, point);
        }

        return point;
    }

    return marks.map(mark => ({ ...mark, rings: mark.rings.map(ring => ring.map(place)) }));
}

/** Drops the first (longest unused) entry of a Map or Set grown past `max`. */
function trim(cache, max) {
    if (cache.size > max) {
        cache.delete(cache.keys().next().value);
    }
}

function key(x, y) {
    return x.toFixed(1) + ',' + y.toFixed(1);
}

/**
 * Draws the placed marks in the order the overlay draws them. `project(point)` gives the lens pixel [x, y] of a world
 * point, or null; `unit` is the lens pixels of one overlay unit, for strokes that scale with the photo. A blurred
 * stroke (the glow) is drawn as a wider, fainter one: no canvas filter per frame, and Safari has none.
 */
export function drawMarks(ctx, marks, project, unit) {
    for (const mark of marks) {
        const scale = mark.scales ? unit : 1, blur = mark.blur || 0;
        ctx.save();
        ctx.lineJoin = 'round';
        ctx.lineCap = 'round';
        ctx.setLineDash((mark.dash || []).map(v => v * scale));
        ctx.beginPath();
        mark.rings.forEach(ring => trace(ctx, ring, project));
        if (mark.fill) {
            ctx.globalAlpha = mark.opacity * mark.fillOpacity;
            ctx.fillStyle = mark.fill;
            ctx.fill('evenodd');
        }

        if (mark.stroke) {
            ctx.globalAlpha = mark.opacity * mark.strokeOpacity * (blur ? GLOW_FADE : 1);
            ctx.strokeStyle = mark.stroke;
            ctx.lineWidth = mark.width * scale + blur * 2;
            ctx.stroke();
        }

        ctx.restore();
    }
}

/** One outline: a point behind the camera breaks it there. */
function trace(ctx, ring, project) {
    let open = false;
    for (const point of ring) {
        const at = project(point);
        if (!at) {
            open = false;
        } else if (open) {
            ctx.lineTo(at[0], at[1]);
        } else {
            ctx.moveTo(at[0], at[1]);
            open = true;
        }
    }
}
