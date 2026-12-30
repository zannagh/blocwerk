// The suggested pull directions in the live view of a hold search (live-recognition-draw.js): a plain arrow, a dashed one
// where the model is not sure, a "?" where it does not know. Where they stand, and which are left out: pull-arrow-fit.js.
import { easeOut } from './live-recognition-shapes.js';
import { arrowLines, fitArrow } from './pull-arrow-fit.js';

const DARK = [.72, .6], PLAIN = '#fff', GUESS = 'rgba(255,232,184,.9)', ASK = '#ffe2a6';
const ink = a => `rgba(12,12,24,${a})`;

/** `fine` makes photo pixels of screen points, for the photo's present size; call `forget` when that changes. `photo`: { width, height }. */
export function createArrows(fine, photo) {
    const places = new Map();

    // Placed once per size, not with every frame.
    function placeOf(shape, shapes) {
        if (!places.has(shape.id)) {
            places.set(shape.id, fitArrow(shape, shapes, fine(1), photo));
        }

        return places.get(shape.id);
    }

    function lines(c, points) {
        c.beginPath();
        points.forEach(([x, y], i) => i ? c.lineTo(x, y) : c.moveTo(x, y));
        c.stroke();
    }

    function drawArrow(c, place, p) {
        const length = place.length * easeOut(p), unsure = place.mark === 'unsure';
        const { shaft, head } = arrowLines({ ...place, length, head: Math.min(place.head, length * .6) });
        const pass = (colour, width, dash, offset) => {
            [c.strokeStyle, c.lineWidth, c.lineDashOffset] = [colour, fine(width), fine(offset)];
            c.setLineDash(unsure ? dash.map(fine) : []);
            lines(c, shaft);
            c.setLineDash([]);
            lines(c, head);
        };
        c.lineCap = unsure ? 'butt' : 'round';
        pass(ink(DARK[unsure ? 1 : 0]), 4.9, [5.6, 2.4], 0);
        pass(unsure ? GUESS : PLAIN, 2.2, [3.2, 4.8], unsure ? -1.2 : 0);
        [c.lineDashOffset, c.lineCap] = [0, 'round'];
    }

    function drawSign(c, place, p) {
        const r = place.r * easeOut(p);
        if (!(r > 0)) {
            return;
        }

        c.beginPath(); c.arc(place.x, place.y, r, 0, 7);
        c.fillStyle = ink(.78); c.fill();
        c.strokeStyle = ASK; c.lineWidth = fine(1.2); c.stroke();
        c.fillStyle = ASK; c.font = `700 ${r * 1.45}px system-ui,sans-serif`; c.textAlign = 'center'; c.textBaseline = 'middle';
        c.fillText('?', place.x, place.y + r * .08);
    }

    /** The hold's suggestion at p (0..1) of its way in; nothing without one, or without room for it. */
    function draw(c, shape, shapes, p) {
        const place = placeOf(shape, shapes);
        if (place) {
            (place.mark === 'none' ? drawSign : drawArrow)(c, place, p);
        }
    }

    /** How many are drawn as a guess, and how many as a "?": what is left out for want of room is not counted. */
    function marks(shapes) {
        const drawn = shapes.map(shape => placeOf(shape, shapes)?.mark);
        return { unsure: drawn.filter(m => m === 'unsure').length, none: drawn.filter(m => m === 'none').length };
    }

    return { draw, marks, forget: () => places.clear() };
}
