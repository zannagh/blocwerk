// The boulder's marked holds in the 3D magnifier. The photo overlay's outlines (read by scan-lens-hook.js, in photo
// pixels) are cast onto the scan mesh, so they tilt with it, and drawn over the 3D picture in the overlay's own colours
// and widths. No DOM and no three.js, so it runs in tests as it is.
import { chunksAlong, meshHit, photoRay } from './scan-lens-math.js';

/** The marks with a point within `reach` photo pixels of (px, py): the ones the magnifier can show. */
export function marksNear(marks, px, py, reach) {
    return (marks || []).filter(mark => mark.rings.some(ring =>
        ring.some(([x, y]) => Math.abs(x - px) <= reach && Math.abs(y - py) <= reach)));
}

/**
 * The marks with every outline point moved into the wall's world (mm): where its photo ray first meets the loaded
 * pieces, or, off them, as far along the ray as `spot` is from the camera, so an outline at the mesh's edge never
 * breaks. A mark mostly off the loaded pieces is left out: it would float where no wall is drawn.
 * `pieces`: [{ chunk, piece }], already loaded.
 */
export function placeMarks(marks, camera, pieces, spot) {
    const pieceOf = new Map(pieces.map(p => [p.chunk, p.piece]));
    const chunks = pieces.map(p => p.chunk);
    const eye = photoRay(camera, camera.cx, camera.cy).origin;
    const depth = Math.hypot(...spot.map((v, i) => v - eye[i]));
    const placed = new Map();

    function cast(x, y) {
        const ray = photoRay(camera, x, y);
        let best = null;
        for (const { chunk, distance } of chunksAlong(ray, chunks)) {
            if (best !== null && distance > best) {
                break;
            }

            const hit = meshHit(ray, pieceOf.get(chunk));
            if (hit !== null && (best === null || hit < best)) {
                best = hit;
            }
        }

        return { point: ray.origin.map((v, i) => v + ray.direction[i] * (best ?? depth)), onMesh: best !== null };
    }

    // The overlay draws one outline several times (glow, casing, colour, light line): each point is cast once.
    function place([x, y]) {
        const key = x.toFixed(1) + ',' + y.toFixed(1);
        if (!placed.has(key)) {
            placed.set(key, cast(x, y));
        }

        return placed.get(key);
    }

    return marks
        .map(mark => ({ ...mark, rings: mark.rings.map(ring => ring.map(place)) }))
        .filter(mark => {
            const points = mark.rings.flat();
            return points.filter(p => p.onMesh).length * 2 >= points.length;
        })
        .map(mark => ({ ...mark, rings: mark.rings.map(ring => ring.map(p => p.point)) }));
}

/**
 * Draws the placed marks in the order the overlay draws them. `project(point)` gives the lens pixel [x, y] of a world
 * point, or null; `unit` is the lens pixels of one overlay unit, for strokes that scale with the photo.
 */
export function drawMarks(ctx, marks, project, unit) {
    for (const mark of marks) {
        const scale = mark.scales ? unit : 1;
        ctx.save();
        ctx.lineJoin = 'round';
        ctx.lineCap = 'round';
        ctx.filter = mark.blur || 'none';
        ctx.setLineDash((mark.dash || []).map(v => v * scale));
        ctx.beginPath();
        mark.rings.forEach(ring => trace(ctx, ring, project));
        if (mark.fill) {
            ctx.globalAlpha = mark.opacity * mark.fillOpacity;
            ctx.fillStyle = mark.fill;
            ctx.fill('evenodd');
        }

        if (mark.stroke) {
            ctx.globalAlpha = mark.opacity * mark.strokeOpacity;
            ctx.strokeStyle = mark.stroke;
            ctx.lineWidth = mark.width * scale;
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
