/* Draws a floor. A section's name stands upright in a pill with the number of its boulders under it; words never lie over
   each other or over a dot that can be tapped. The longest version that fits is used, in its section if it can be, else
   sticking out over its edge. Their places are searched only while the map rests; meanwhile they stay where they were. */
import { box, edges, heart, inside } from './gym-map-shapes.js';
import { drawDot, shownDots } from './gym-map-dots.js';
import { drawClimbing, drawMats, drawStairs, wallPoints, wallWidth } from './gym-map-layers.js';

const fontOf = t => `${t.weight} ${t.px}px 'Manrope', ui-sans-serif, system-ui, sans-serif`;
const FADE_FROM = 12; // pixels per unit of the floor: from here the names fade, and are gone at FADE_TO
const FADE_TO = 20;
const clash = (a, b) => a[0] < b[2] && a[2] > b[0] && a[1] < b[3] && a[3] > b[1];

function path(g, view, points, closed) {
    g.beginPath();
    points.map(p => view.toS(p)).forEach(([x, y], i) => (i ? g.lineTo(x, y) : g.moveTo(x, y)));
    if (closed) {
        g.closePath();
    }
}

function stroke(g, view, points, closed, colour, width) {
    path(g, view, points, closed);
    g.strokeStyle = colour;
    g.lineWidth = width;
    g.stroke();
}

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
    versions.push(...names.map(n => n.map(big)), ...names.map(n => n.map(small)));
    if (count) {
        versions.push([number(count)]);
    }
    return versions;
}

/* The box a word covers on the screen: w and h are its halves. */
function boxAt(view, { spot, w, h }) {
    const [x, y] = view.toS(spot);
    return [x - w, y - h, x + w, y + h];
}

/* Whether a box lies inside a section's ring of screen points. */
function within(ring, b) {
    const [cx, cy] = [(b[0] + b[2]) / 2, (b[1] + b[3]) / 2];
    const rim = [[b[0], b[1]], [b[2], b[1]], [b[0], b[3]], [b[2], b[3]], [b[0], cy], [b[2], cy], [cx, b[1]], [cx, b[3]]];
    return rim.every(c => inside(ring, c)) && !ring.some(q => q[0] > b[0] && q[0] < b[2] && q[1] > b[1] && q[1] < b[3]);
}

/* The place of the first version that fits over nothing in taken, inside the shape if it can be, else sticking out of it;
   null when none does. */
export function place(g, view, points, versions, taken) {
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
    for (const lines of versions) {
        const sized = layout(g, lines);
        const [w, h] = [sized.width / 2 + 1, sized.height / 2 + 1];
        for (const loose of [false, true]) {
            for (const spot of spots) {
                const word = { lines, layout: sized, spot, w, h, points: loose ? null : points, loose, fade: true };
                const b = boxAt(view, word);
                if ((loose || within(ring, b)) && !taken.some(t => clash(t, b))) {
                    taken.push(b);
                    return word;
                }
            }
        }
    }
    return null;
}

/* Whether the outline or a wall runs through this box. */
function crossed(view, floor, b) {
    const lines = [...(floor.outline ? edges(floor.outline, true) : []), ...floor.walls.flatMap(w => edges(wallPoints(w), false))];
    return lines.some(([p, q]) => {
        const [x, y] = view.toS(p);
        const [u, v] = view.toS(q);
        const steps = Math.ceil(Math.hypot(u - x, v - y) / 5);
        return Array.from({ length: steps + 1 }, (_, i) => [x + (u - x) * i / steps, y + (v - y) * i / steps])
            .some(c => c[0] > b[0] && c[0] < b[2] && c[1] > b[1] && c[1] < b[3]);
    });
}

/* A place for the sections' words, then for the floor's labels where they are still free. */
function search(g, view, floor, colours, taken, named) {
    const found = named ? floor.sections.filter(s => s.name || s.count).map(s => place(g, view, s.points, nameVersions(s.name, s.count, colours), taken)).filter(Boolean) : [];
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
export function nameAlpha(s = 0) {
    return Math.max(0, Math.min(1, (FADE_TO - s) / (FADE_TO - FADE_FROM)));
}

/* Writes the words. While the view moves those of the last search go with it, and one that no longer fits is left out. */
export function drawWords(g, view, floor, colours, { dots = [], memory = {} } = {}) {
    const taken = dots.filter(d => d.tap !== false).map(d => [d.x - d.r, d.y - d.r, d.x + d.r, d.y + d.r]);
    const alpha = nameAlpha(view.s);
    const again = !view.moving || memory.floor !== floor || memory.named !== alpha > 0;
    if (again) {
        Object.assign(memory, { floor, named: alpha > 0, words: search(g, view, floor, colours, [...taken], alpha > 0) });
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

/* The picture to trace: in the middle of the floor's area, keeping its proportions. */
function trace(g, view, { width, height, under: { image, strength } }) {
    const k = Math.min(width / image.width, height / image.height);
    const [x, y] = view.toS([(width - image.width * k) / 2, (height - image.height * k) / 2]);
    g.globalAlpha = strength;
    g.drawImage(image, x, y, image.width * k * view.s, image.height * k * view.s);
    g.globalAlpha = 1;
}

export function drawFloor(g, view, floor, colours, chosen, memory) {
    g.lineJoin = g.lineCap = 'round';
    if (floor.outline) {
        path(g, view, floor.outline, true);
        g.fillStyle = colours.floor;
        g.fill();
    }
    if (floor.under) {
        trace(g, view, floor);
    }
    drawMats(g, view, floor, colours);
    for (const s of floor.sections) {
        path(g, view, s.points, true);
        // Over a picture the sections let it through.
        g.globalAlpha = (s.pale ? 0.4 : 1) * (floor.under ? 0.45 : 1);
        g.fillStyle = s.pale ? colours.older : colours[s.age] ?? colours.older;
        g.fill();
        g.globalAlpha = 1;
        stroke(g, view, s.points, true, colours.line, 1.4);
    }
    drawClimbing(g, view, floor, colours);
    drawStairs(g, view, floor, colours);
    if (floor.outline) {
        stroke(g, view, floor.outline, true, colours.head, 2.6);
    }
    for (const wall of floor.walls) {
        stroke(g, view, wallPoints(wall), false, colours.head, wallWidth(view, wall));
    }
    const open = floor.sections.find(s => s.id === chosen);
    if (open) {
        stroke(g, view, open.points, true, colours.accent, 3.4);
    }
    const dots = shownDots(view, floor, chosen);
    dots.forEach(d => drawDot(g, d, colours));
    drawWords(g, view, floor, colours, { dots, memory });
}
