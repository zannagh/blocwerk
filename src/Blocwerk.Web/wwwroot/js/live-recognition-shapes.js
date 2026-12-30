// The shapes of the live view of a hold search (live-recognition.js): from the server's shares of the photo to photo
// pixels, and the ring of points that lets a box turn into the hold's outline. No DOM; test/js/live-recognition-shapes.

/** Points on the box and on the outline while one turns into the other. */
export const POINTS = 48;

export const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
export const mix = (a, b, p) => a + (b - a) * p;
export const easeOut = p => 1 - Math.pow(1 - p, 4);
export const easeInOut = p => p < .5 ? 4 * p * p * p : 1 - Math.pow(-2 * p + 2, 3) / 2;

/** POINTS points along a closed ring, evenly spaced, starting at its first point. */
export function evenly(ring, count = POINTS) {
    const sides = ring.map((a, i) => { const b = ring[(i + 1) % ring.length]; return Math.hypot(b[0] - a[0], b[1] - a[1]); });
    const step = sides.reduce((sum, d) => sum + d, 0) / count, out = [];
    let side = 0, before = 0;
    for (let i = 0; i < count; i++) {
        const at = i * step;
        while (side < ring.length - 1 && before + sides[side] <= at) {
            before += sides[side++];
        }

        const a = ring[side], b = ring[(side + 1) % ring.length], p = sides[side] > 0 ? clamp((at - before) / sides[side], 0, 1) : 0;
        out.push([mix(a[0], b[0], p), mix(a[1], b[1], p)]);
    }

    return out;
}

const area = ring => ring.reduce((sum, a, i) => { const b = ring[(i + 1) % ring.length]; return sum + a[0] * b[1] - b[0] * a[1]; }, 0);

/**
 * The outline's points in the order of the box's: the same way round, and started where the points have the least way to go.
 * Real outlines have bays, so a ray from the centre would not do.
 */
export function matchRing(box, outline) {
    const ring = evenly(area(outline) * area(box) < 0 ? [...outline].reverse() : outline, box.length);
    let best = 0, least = Infinity;
    for (let start = 0; start < ring.length; start++) {
        let way = 0;
        for (let i = 0; i < box.length && way < least; i++) {
            const o = ring[(start + i) % ring.length];
            way += (o[0] - box[i][0]) ** 2 + (o[1] - box[i][1]) ** 2;
        }

        if (way < least) {
            [best, least] = [start, way];
        }
    }

    return box.map((_, i) => ring[(best + i) % ring.length]);
}

/** The ring between box and outline at p (0..1): the change runs round the hold. */
export function meltRing(box, outline, p) {
    return box.map((b, i) => {
        const q = easeInOut(clamp(p * 1.65 - i / box.length * .65, 0, 1)), o = outline[i];
        return [mix(b[0], o[0], q), mix(b[1], o[1], q)];
    });
}

function circle(x, y, r) {
    return Array.from({ length: POINTS }, (_, i) => { const t = i / POINTS * Math.PI * 2; return [x + Math.cos(t) * r, y + Math.sin(t) * r]; });
}

/** Offsets from the centre as the server sends them ([dx, dy, dx, dy, …], shares of the photo) as points of the photo. */
function pointsOf(flat, x, y, width, height) {
    const out = [];
    for (let i = 0; i + 1 < flat.length; i += 2) {
        out.push([x + flat[i] * width, y + flat[i + 1] * height]);
    }

    return out;
}

function pullOf(sent, width, height) {
    const [x, y] = sent.p ? [sent.p[0] * width, sent.p[1] * height] : [0, 0], length = Math.hypot(x, y);
    return length > 0 ? { x: x / length, y: y / length, mark: sent.m } : null;
}

/**
 * One hold of an update, in pixels of a photo of this size. A hold without an outline has the circle it is stored as.
 * `rings` is what is drawn at the end, inner rings too; `from` and `to` are the two ends of the change. `pull` is the
 * suggested direction on the photo and how it is shown (pull-arrow-fit.js), null while there is none.
 */
export function holdOf(sent, width, height) {
    const x = sent.x * width, y = sent.y * height, w = sent.w * width, h = sent.h * height, r = Math.max(w, h) / 2;
    const box = [x - w / 2, y - h / 2, x + w / 2, y + h / 2];
    const outline = sent.s && sent.s.length >= 6 ? pointsOf(sent.s, x, y, width, height) : circle(x, y, r);
    const inner = sent.s ? (sent.i || []).map(ring => pointsOf(ring, x, y, width, height)) : [];
    const from = evenly([[box[0], box[1]], [box[2], box[1]], [box[2], box[3]], [box[0], box[3]]]);
    return {
        id: sent.id, volume: !!sent.v, traced: !!sent.t, colour: sent.c || null, x, y, r, box, rings: [outline, ...inner],
        from, to: matchRing(from, outline), pull: pullOf(sent, width, height),
    };
}
