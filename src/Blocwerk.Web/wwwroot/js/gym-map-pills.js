/* A section's name stands upright in a pill with a number under it; words never lie over each other or over a dot that can
   be tapped. The longest version that fits is used, in its section if it can be, else sticking out over its edge. Their places
   are searched only while the map rests; meanwhile they stay where they were. */
import { box, heart, inside, meetsBox } from './gym-map-shapes.js';
import { boxAt, clash, crossed, fontOf, within } from './gym-map-word-space.js';

const FADE_FROM = 12; // pixels per unit of the floor: from here the names fade, and are gone at FADE_TO
const FADE_TO = 20;
const LOW = 260; // pixels: a canvas lower than this has names without numbers

const PAD = { x: 7, y: 3, gap: 2 };
const LINE_HEIGHT = 1.28;

/* Lines of one group stand in one pill; lines without a group stand bare. */
function layout(g, lines) {
    const groups = [];
    for (const t of lines) {
        if (t.group && groups.at(-1)?.group === t.group) {
            groups.at(-1).lines.push(t);
        } else {
            groups.push({ group: t.group, lines: [t] });
        }
    }
    for (const group of groups) {
        const [px, py] = group.group ? [PAD.x, PAD.y] : [0, 0];
        group.width = Math.max(...group.lines.map(t => {
            g.font = fontOf(t);
            return g.measureText(t.text).width;
        })) + px * 2;
        group.height = group.lines.reduce((h, t) => h + t.px * LINE_HEIGHT, 0) + py * 2;
    }
    const height = groups.reduce((h, e) => h + e.height, 0) + PAD.gap * (groups.length - 1);
    return { groups, width: Math.max(...groups.map(e => e.width)), height };
}

function pill(g, x, y, w, h, colours) {
    const r = Math.min(h / 2, 12);
    g.beginPath();
    g.moveTo(x + r, y);
    g.arcTo(x + w, y, x + w, y + h, r);
    g.arcTo(x + w, y + h, x, y + h, r);
    g.arcTo(x, y + h, x, y, r);
    g.arcTo(x, y, x + w, y, r);
    g.closePath();
    g.fillStyle = colours.floor;
    g.fill();
    g.strokeStyle = colours.line;
    g.lineWidth = 1;
    g.stroke();
}

/* The words as layout() measured them when they were placed: writing them measures nothing. */
function write(g, { layout: { groups, height } }, [x, y], colours) {
    g.save();
    g.translate(x, y);
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    let at = -height / 2;
    for (const group of groups) {
        if (group.group) {
            pill(g, -group.width / 2, at, group.width, group.height, colours);
        }
        let line = at + (group.group ? PAD.y : 0);
        for (const t of group.lines) {
            g.font = fontOf(t);
            g.fillStyle = t.colour;
            g.fillText(t.text, 0, line + t.px * 0.66);
            line += t.px * LINE_HEIGHT;
        }
        at += group.height + PAD.gap;
    }
    g.restore();
}

/* The name on one line or on two, each with the number under it, then alone, then small; last the number alone. */
export function nameVersions(name, count, colours) {
    const words = name.split(' ');
    const half = Math.ceil(words.length / 2);
    const names = [[name]];
    if (words.length > 1) {
        names.push([words.slice(0, half).join(' '), words.slice(half).join(' ')]);
    }
    const line = (px, weight, colour, group) => text => ({ text, px, weight, colour, group });
    const [big, small, number] = [line(14, 700, colours.head, 'name'), line(11, 700, colours.head, 'name'), line(12, 600, colours.text, 'count')];
    const versions = count ? names.map(n => [...n.map(big), number(count)]) : [];
    // The number beside the name, for a section too thin to hold both stacked: then it stays inside its own band.
    if (count) {
        versions.push([big(`${name} \u00b7 ${count}`)]);
        // These are the versions with the number (place() tries them before any without it).
        versions.forEach(lines => { lines.counted = true; });
    }
    versions.push(...names.map(n => n.map(big)), ...names.map(n => n.map(small)));
    if (count) {
        versions.push([number(count)]);
    }
    return versions;
}

/* Whether a box enters the shape of another section (a ring of screen points): a corner or the middle of the box is in the
   shape, or a point of the shape is in the box, or an edge of the shape crosses the box (a thin band wider than the box). */
export function enters(rings, b) {
    const [cx, cy] = [(b[0] + b[2]) / 2, (b[1] + b[3]) / 2];
    const rim = [[b[0], b[1]], [b[2], b[1]], [b[0], b[3]], [b[2], b[3]], [cx, cy]];
    return rings.some(ring => rim.some(c => inside(ring, c)) || meetsBox(ring, b));
}

/* The place of the first version that fits over nothing in taken (the order of the visitors' drawing, docs/gym-map-density.md):
   with its number inside the shape; with its number sticking out, but only where it enters no other section (others: their
   rings of screen points); the name alone inside, then sticking out; last the number alone. Null when none does.
   frame: the box on the screen that no word leaves; one that may stick out moves in from its edge. */
export function place(g, view, points, versions, taken, others = [], frame = null) {
    const [x, y, u, v] = box(points);
    const first = heart(points);
    const far = p => Math.hypot(p[0] - first[0], p[1] - first[1]);
    const spots = [first];
    for (let i = 1; i < 12; i++) {
        for (let j = 1; j < 12; j++) {
            spots.push([x + (u - x) * i / 12, y + (v - y) * j / 12]);
        }
    }
    spots.sort((a, b) => far(a) - far(b));
    const ring = points.map(p => view.toS(p));
    const bare = lines => lines.length === 1 && lines[0].group === 'count';
    const passes = [
        { of: l => l.counted, loose: false },
        { of: l => l.counted, loose: true, clear: true },
        { of: l => !l.counted && !bare(l), loose: false },
        { of: l => !l.counted && !bare(l), loose: true },
        { of: bare, loose: false },
        { of: bare, loose: true },
    ];
    for (const { of, loose, clear } of passes) {
        for (const lines of versions.filter(of)) {
            const sized = layout(g, lines);
            const [w, h] = [sized.width / 2 + 1, sized.height / 2 + 1];
            for (const at of spots) {
                const spot = loose ? movedIn(view, frame, at, w, h) : at;
                const word = { lines, layout: sized, spot, w, h, points: loose ? null : points, loose, fade: true };
                const b = boxAt(view, word);
                if (!(frame && leaves(frame, b)) && (loose || within(ring, b)) && !(clear && enters(others, b)) && !taken.some(t => clash(t, b))) {
                    taken.push(b);
                    return word;
                }
            }
        }
    }
    return null;
}

const HAIR = 0.01; // pixels: what the way to the floor's units and back may lose
const leaves = (frame, b) => b[0] < frame[0] - HAIR || b[1] < frame[1] - HAIR || b[2] > frame[2] + HAIR || b[3] > frame[3] + HAIR;

/* The spot, moved so far that a word on it stays in the frame. Only a spot that is in the frame itself: a section off the
   screen pulls no name in. */
function movedIn(view, frame, spot, w, h) {
    const [x, y] = view.toS(spot);
    if (!frame || leaves(frame, [x, y, x, y]) || 2 * w > frame[2] - frame[0] || 2 * h > frame[3] - frame[1]) {
        return spot;
    }
    const to = [Math.min(Math.max(x, frame[0] + w), frame[2] - w), Math.min(Math.max(y, frame[1] + h), frame[3] - h)];
    return to[0] === x && to[1] === y ? spot : view.toW(to);
}

/* Where words may stand: on the floor, and clear of what lies over the canvas. */
function frameOf(view, floor) {
    const ground = floor.outline ?? (floor.width ? [[0, 0], [floor.width, floor.height]] : null);
    if (!ground) {
        return null;
    }
    const [x, y, u, v] = box(ground.map(p => view.toS(p)));
    const [top, right, bottom, left] = view.hooks?.free?.() ?? [0, 0, 0, 0];
    return [Math.max(x, left) - 3, Math.max(y, top) - 3, Math.min(u, (view.w || Infinity) - right) + 3, Math.min(v, (view.h || Infinity) - bottom) + 3];
}

/* The size of a section's shape: its box. */
function area(points) {
    const [x, y, u, v] = box(points);
    return (u - x) * (v - y);
}

/* A place for the words of the sections in named, then for the floor's labels where they are still free. */
function search(g, view, floor, colours, taken, named, open) {
    // The larger section is placed first: a smaller one that finds no room beside it gives up its number first (versions).
    const larger = (a, b) => area(b.points) - area(a.points);
    const shapes = floor.sections.filter(s => s.points).map(s => ({ section: s, ring: s.points.map(p => view.toS(p)) }));
    const others = s => shapes.filter(o => o.section !== s).map(o => o.ring);
    const frame = frameOf(view, floor);
    // A phone on its side has room for the names alone, but for the one of an open section.
    const count = s => (view.h < LOW && !open ? null : s.count);
    const found = named.filter(s => s.name || s.count).sort(larger).map(s => place(g, view, s.points, nameVersions(s.name, count(s), colours), taken, others(s), frame)).filter(Boolean);
    for (const label of floor.labels) {
        const lines = [{ text: label.text, px: 12.5, weight: 600, colour: colours.soft }];
        const sized = layout(g, lines);
        const word = { lines, layout: sized, spot: label.at, w: sized.width / 2 + 3, h: sized.height / 2 + 1 };
        const b = boxAt(view, word);
        if (!taken.some(t => clash(t, b)) && !crossed(view, floor, b)) {
            taken.push(b);
            found.push(word);
        }
    }
    return found;
}

/* How much of the sections' names shows: all of it zoomed out, fading away as the dots take over. */
export function nameAlpha(s = 0, whole = 0) {
    // Relative to the whole floor's view of this screen: that view always shows the names in full.
    const [from, to] = [Math.max(FADE_FROM, whole * 1.15), Math.max(FADE_TO, whole * 1.8)];
    return Math.max(0, Math.min(1, (to - s) / (to - from)));
}

/* Writes the words. While the view moves those of the last search go with it, and one that no longer fits is left out.
   open: the open section. Its name shows in full at any zoom, and no other section's does. */
export function drawPills(g, view, floor, colours, { dots = [], memory = {}, open = null } = {}) {
    const taken = dots.filter(d => d.tap !== false).map(d => [d.x - d.r, d.y - d.r, d.x + d.r, d.y + d.r]);
    const alpha = open ? 1 : nameAlpha(view.s, view.wholeS);
    const names = open?.id ?? alpha > 0;
    const again = !view.moving || memory.floor !== floor || memory.names !== names;
    if (again) {
        const named = open ? [open] : alpha > 0 ? floor.sections : [];
        Object.assign(memory, { floor, names, words: search(g, view, floor, colours, [...taken], named, open) });
    }
    for (const word of memory.words) {
        const b = boxAt(view, word);
        const fits = again || (!taken.some(t => clash(t, b))
            && (word.points ? within(word.points.map(p => view.toS(p)), b) : word.loose || !crossed(view, floor, b)));
        if (fits) {
            taken.push(b);
            g.globalAlpha = word.fade ? alpha : 1;
            write(g, word, view.toS(word.spot), colours);
        }
    }
    g.globalAlpha = 1;
}
