// The suggested pull directions in the wall editor's Pull tool (HoldPullSuggestions.razor): the server says which hold has
// which suggestion, and this draws them among the outlines that are on the overlay already, by the rule of the live view
// (pull-arrow-fit.js): shorter where a neighbour is close, left out where there is no room, in full for the chosen hold.
// Placed anew when the photo's size on the screen comes to rest, so a zoom brings back what had no room.
// Tests: test/js/wall-pull-suggestions, test/browser/tests/wall-pull-suggestions.
import { arrowLines, fitArrow, unitOf } from './pull-arrow-fit.js';

const SVG = 'http://www.w3.org/2000/svg';
const REST = 150;       // milliseconds the size has to rest
const ROUND = 24;       // points of a hold drawn as a circle

const numbers = text => (text || '').trim().split(/[\s,]+/).map(Number);

/** The points of an outline on the overlay, in its 0..100 units: a polygon, a foot's square or a circle. Null for anything else. */
export function ringOf(name, attribute) {
    if (name === 'polygon') {
        const flat = numbers(attribute('points'));
        return flat.length < 6 ? null : Array.from({ length: flat.length >> 1 }, (_, i) => [flat[2 * i], flat[2 * i + 1]]);
    }

    if (name === 'rect') {
        const [x, y, w, h] = ['x', 'y', 'width', 'height'].map(a => Number(attribute(a)));
        return [[x, y], [x + w, y], [x + w, y + h], [x, y + h]];
    }

    if (name === 'circle') {
        const [x, y, r] = ['cx', 'cy', 'r'].map(a => Number(attribute(a)));
        return Array.from({ length: ROUND }, (_, i) => { const t = i / ROUND * Math.PI * 2; return [x + Math.cos(t) * r, y + Math.sin(t) * r]; });
    }

    return null;
}

const holds = (box, x, y) => box[0] < x && box[2] > x && box[1] < y && box[3] > y;

/**
 * The holds as pull-arrow-fit.js takes them. `rings`: [{ id, ring }] in 0..100 units; `suggested`: a map of id to { x, y, dx, dy, mark }
 * in shares of the photo. A larger hold under another one's centre is what that one sits on, and not in its way.
 */
export function shapesOf(rings, suggested, width, height) {
    const shapes = rings.map(({ id, ring }) => {
        const points = ring.map(([x, y]) => [x * width / 100, y * height / 100]);
        const xs = points.map(p => p[0]), ys = points.map(p => p[1]);
        const box = [Math.min(...xs), Math.min(...ys), Math.max(...xs), Math.max(...ys)], s = suggested.get(id);
        const dx = s ? s.dx * width : 0, dy = s ? s.dy * height : 0, long = Math.hypot(dx, dy);
        return {
            id, box, rings: [points], r: Math.max(box[2] - box[0], box[3] - box[1]) / 2,
            x: s ? s.x * width : (box[0] + box[2]) / 2, y: s ? s.y * height : (box[1] + box[3]) / 2,
            pull: long > 0 ? { x: dx / long, y: dy / long, mark: s.mark } : null,
        };
    });
    shapes.forEach(s => { s.volume = shapes.some(o => o !== s && o.r * 2 < s.r && holds(s.box, o.x, o.y)); });
    return shapes;
}

/** Where every suggestion with room for it stands, in pixels of a photo of this size on the screen: [{ id, chosen, …fitArrow }]. */
export function placesOf(shapes, chosen, width, height) {
    const unit = unitOf(shapes, 1), photo = { width, height };
    return shapes.filter(s => s.pull)
        .map(s => { const place = fitArrow(s, shapes, unit, photo, s.id === chosen); return place && { ...place, id: s.id, chosen: s.id === chosen }; })
        .filter(Boolean);
}

const n = v => v.toFixed(1);
const line = points => `M${points.map(([x, y]) => `${n(x)} ${n(y)}`).join('L')}`;

/** The arrows of one look as two path texts: the shafts, which are dashed for a guess, and the heads, which never are. */
export function pathsOf(places) {
    const lines = places.map(arrowLines);
    return { shafts: lines.map(l => line(l.shaft)).join(''), heads: lines.map(l => line(l.head)).join('') };
}

function add(parent, name, attributes, text) {
    const el = document.createElementNS(SVG, name);
    Object.entries(attributes).forEach(([key, value]) => el.setAttribute(key, value));
    el.textContent = text || '';
    parent.appendChild(el);
}

function drawArrows(layer, places, look) {
    if (places.length) {
        const { shafts, heads } = pathsOf(places);
        ['case', 'main'].forEach(pass => {
            add(layer, 'path', { class: `${pass} shaft ${look}`, d: shafts });
            add(layer, 'path', { class: `${pass} head ${look}`, d: heads });
        });
    }
}

function read(root) {
    const suggested = new Map([...root.querySelectorAll('[data-suggested]')].map(el => {
        const [x, y, dx, dy] = numbers(el.dataset.at);
        return [el.dataset.suggested, { x, y, dx, dy, mark: el.dataset.mark }];
    }));
    const rings = new Map();
    root.ownerSVGElement.querySelectorAll('polygon[data-hold], rect[data-hold], circle[data-hold]').forEach(el => {
        const ring = rings.has(el.dataset.hold) ? null : ringOf(el.localName, a => el.getAttribute(a));
        if (ring) {
            rings.set(el.dataset.hold, { id: el.dataset.hold, ring });
        }
    });
    return { suggested, rings: [...rings.values()] };
}

/** Draws the suggestions of `root` and keeps them right until `dispose`. */
export function attach(root) {
    const svg = root.ownerSVGElement, layer = root.querySelector('[data-pull-suggestion-layer]');
    let size = '', timer = 0;

    function draw() {
        const { width, height } = svg.getBoundingClientRect();
        if (!(width > 0 && height > 0)) {
            return;
        }

        size = `${Math.round(width)} ${Math.round(height)}`;
        const { suggested, rings } = read(root);
        const places = placesOf(shapesOf(rings, suggested, width, height), root.dataset.chosen || null, width, height);
        layer.replaceChildren();

        // The overlay is stretched to the photo's shape: in here one unit is one point of the screen, both ways.
        layer.setAttribute('transform', `scale(${100 / width} ${100 / height})`);
        for (const chosen of [false, true]) {
            const own = places.filter(p => p.chosen === chosen), look = chosen ? ' chosen' : '';
            ['sure', 'unsure'].forEach(mark => drawArrows(layer, own.filter(p => p.mark === mark), mark + look));
            own.filter(p => p.mark === 'none').forEach(({ x, y, r }) => {
                add(layer, 'circle', { class: `sign${look}`, cx: n(x), cy: n(y), r: n(r) });
                add(layer, 'text', { class: 'sign', x: n(x), y: n(y + r * .52), 'font-size': n(r * 1.45) }, '?');
            });
        }

        layer.dataset.shown = places.length;
    }

    const sized = new ResizeObserver(() => {
        clearTimeout(timer);
        const { width, height } = svg.getBoundingClientRect();
        if (size !== `${Math.round(width)} ${Math.round(height)}`) {
            timer = setTimeout(draw, REST);
        }
    });
    const told = new MutationObserver(draw);
    sized.observe(svg.parentElement);
    told.observe(root, { attributes: true, attributeFilter: ['data-chosen'] });
    told.observe(root.querySelector('[data-pull-suggestions-told]'), { attributes: true, childList: true, subtree: true });
    draw();
    return {
        dispose() {
            clearTimeout(timer);
            sized.disconnect();
            told.disconnect();
        },
    };
}
