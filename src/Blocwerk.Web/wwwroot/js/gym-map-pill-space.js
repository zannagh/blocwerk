import { edges, inside, segment } from './gym-map-shapes.js';

/*
 * The pills of a visitor's drawing do not cover each other (docs/gym-map-density.md, the same rule as the signed-in map's
 * words): the pill of the larger section keeps its place; the pill of a smaller one tries, in this order, the number under the
 * name, the number beside the name, and then the same one step up or down (up to three), until it is clear of the others.
 * A pill stays in or right next to its own section (its centre within the section's shape, half a pill's height more; the box where the shape is not known), so
 * its number is never read as another section's. When nothing is clear, its number goes first (the name alone is tried at the
 * same places), and last the name stays where it is.
 */
const STEPS = [0, 1, -1, 2, -2, 3, -3]; // in 0.8 pill heights: where a pill may move to
const GAP = 3; // pixels kept free around a pill
const BESIDE = 4; // pixels between a name and its number beside it
const PARTS = '.gym-plan-count, .gym-plan-count-bg';
const STEP_FAR = 0.5; // how far from its shape a pill's middle may stand, in pill heights

const rectOf = node => {
    const r = node.getBoundingClientRect();
    return { left: r.left, right: r.right, top: r.top, bottom: r.bottom };
};
const meets = (a, b) => a.left - GAP < b.right && a.right + GAP > b.left && a.top - GAP < b.bottom && a.bottom + GAP > b.top;
const shifted = (b, dx, dy) => ({ left: b.left + dx, right: b.right + dx, top: b.top + dy, bottom: b.bottom + dy });

/* How far a point is from a shape: 0 in it. */
const away = (ring, p) => (inside(ring, p) ? 0 : Math.min(...edges(ring, true).map(([a, b]) => segment(a, b, p))));

/* The section's box on the screen, from its data-box in floor units. */
function sectionOnScreen(svg, node) {
    const [x, y, u, v] = (node.dataset.box ?? '').split(' ').map(Number);
    if (![x, y, u, v].every(Number.isFinite)) {
        return null;
    }
    const [r, box] = [svg.getBoundingClientRect(), svg.viewBox.baseVal];
    const [kx, ky] = [r.width / box.width, r.height / box.height];
    const ring = (node.dataset.shape ?? '').split(' ').map(q => q.split(',').map(Number)).filter(q => q.length === 2 && q.every(Number.isFinite))
        .map(([a, b]) => [r.left + (a - box.x) * kx, r.top + (b - box.y) * ky]);
    return { left: r.left + (x - box.x) * kx, right: r.left + (u - box.x) * kx, top: r.top + (y - box.y) * ky, bottom: r.top + (v - box.y) * ky, ring: ring.length > 2 ? ring : null };
}

/* The ways a pill may stand: each is the boxes it takes, and what it moves of its number (dx, dy in pixels, or null for none). */
function layouts(name, count) {
    const stacked = { boxes: count ? [name, count] : [name], count: count ? [0, 0] : null };
    if (!count) {
        return [stacked];
    }
    const [dx, dy] = [name.right + BESIDE - count.left, (name.top + name.bottom) / 2 - (count.top + count.bottom) / 2];
    return [stacked, { boxes: [name, shifted(count, dx, dy)], count: [dx, dy] }, { boxes: [name], count: null }];
}

/* What to write for one pill, from what was read of it: where it goes (dy), and how its number stands. */
export function decide({ name, count, section }, placed, floor = null) {
    const height = name.bottom - name.top;
    const middle = (name.top + name.bottom) / 2;
    const across = (name.left + name.right) / 2;
    // In the section's box, half a pill's height more; where its shape is known, in the shape or half a pill's height from it
    // (a winding section's box covers much that is not the section). Where the server put the pill (dy 0) is always allowed: for a
    // narrow or winding section that is the middle of its box, which may lie off the shape.
    const near = dy => !section || dy === 0 || (section.ring
        ? away(section.ring, [across, middle + dy]) <= height * STEP_FAR
        : middle + dy >= section.top - height / 2 && middle + dy <= section.bottom + height / 2);
    const options = layouts(name, count);
    // A section too thin for the name with its number under it (the pill's height, within a few pixels) gets the number beside the name first.
    if (count && section && section.bottom - section.top < count.bottom - name.top + 2 * GAP) {
        options.unshift(options.splice(1, 1)[0]);
    }
    const nameOnly = ({ layout }) => (layout.count === null && count ? 1 : 0);
    // Sideways a pill only gives way to the floor's edge.
    const inward = layout => {
        const [left, right] = [Math.min(...layout.boxes.map(b => b.left)), Math.max(...layout.boxes.map(b => b.right))];
        return !floor || right - left > floor.right - floor.left ? 0 : Math.max(floor.left - left, Math.min(0, floor.right - right));
    };
    // Up and down it takes a place that lies on the floor; a hair over the outline, which is drawn wide, is on it.
    const onFloor = b => !floor || (b.top >= floor.top - GAP && b.bottom <= floor.bottom + GAP);
    const choice = options.flatMap(layout => STEPS.map(k => ({ layout, dx: inward(layout), dy: k * height * 0.8 })))
        .sort((a, b) => nameOnly(a) - nameOnly(b) || Math.abs(a.dy) - Math.abs(b.dy) || options.indexOf(a.layout) - options.indexOf(b.layout))
        .find(({ layout, dx, dy }) => near(dy) && layout.boxes.map(b => shifted(b, dx, dy)).every(b => onFloor(b) && !placed.some(p => meets(b, p))));
    return choice ?? { layout: options.at(-1), dx: inward(options.at(-1)), dy: 0 };
}

/*
 * pills: the g.gym-plan-pill nodes, already sized for the zoom; s: pixels per floor unit (a shift is in floor units).
 * Called on every frame of a glide: all the reads come together after the reset, then the decisions, then all the writes,
 * so the page lays out once and not once for each pill.
 */
export function spreadPills(svg, pills, s) {
    const items = pills.map(node => ({ node, area: Number(node.dataset.area) || 0 })).sort((a, b) => b.area - a.area);
    for (const { node } of items) {
        node.style.translate = '';
        node.removeAttribute('data-no-count');
        for (const part of node.querySelectorAll(PARTS)) {
            part.style.translate = '';
        }
    }
    const reads = items.map(({ node }) => {
        const countNode = node.querySelector('.gym-plan-count-bg');
        return {
            node,
            visible: node.getBoundingClientRect().width > 0,
            name: rectOf(node.querySelector('.gym-plan-pill-bg')),
            count: countNode ? rectOf(countNode) : null,
            section: sectionOnScreen(svg, node),
            unit: node.getScreenCTM()?.a || s,
        };
    });
    const outline = svg.querySelector('.gym-plan-outline');
    const floor = outline ? rectOf(outline) : null;
    const placed = [];
    const writes = reads.filter(read => read.visible).map(read => {
        const { layout, dx, dy } = decide(read, placed, floor);
        placed.push(...layout.boxes.map(b => shifted(b, dx, dy)));
        return { read, layout, dx, dy };
    });
    for (const { read: { node, unit }, layout, dx, dy } of writes) {
        node.style.translate = dx || dy ? `${dx / s}px ${dy / s}px` : '';
        node.toggleAttribute('data-no-count', !layout.count);
        if (layout.count?.some(Boolean)) {
            // The number moves in the pill's own units: its pixels per unit is the pill's (the zoom and its size).
            for (const part of node.querySelectorAll(PARTS)) {
                part.style.translate = `${layout.count[0] / unit}px ${layout.count[1] / unit}px`;
            }
        }
    }
}
