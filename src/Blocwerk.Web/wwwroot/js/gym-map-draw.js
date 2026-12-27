/* Draws a floor. Words never lie over each other, over a dot or outside their section: the longest version that fits is
   used. Their places are searched only while the map rests; meanwhile they stay where they were. */
import { box, edges, heart, inside } from './gym-map-shapes.js';
import { drawDot, shownDots } from './gym-map-dots.js';
import { drawClimbing, drawMats, drawStairs, wallPoints, wallWidth } from './gym-map-layers.js';

const fontOf = t => `${t.weight} ${t.px}px 'Manrope', ui-sans-serif, system-ui, sans-serif`;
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

function measure(g, lines) {
    const width = t => {
        g.font = fontOf(t);
        return g.measureText(t.text).width;
    };
    return [Math.max(...lines.map(width)), tall(lines)];
}

const tall = lines => lines.reduce((h, t) => h + t.px * 1.28, 0);

function write(g, lines, [x, y], turn) {
    g.save();
    g.translate(x, y);
    if (turn) {
        g.rotate(-Math.PI / 2);
    }
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    let at = -tall(lines) / 2;
    for (const t of lines) {
        g.font = fontOf(t);
        g.fillStyle = t.colour;
        g.fillText(t.text, 0, at + t.px * 0.66);
        at += t.px * 1.28;
    }
    g.restore();
}

/* The name on one line, on two, then alone, then small, each with what may stand under it; last a number alone. */
export function nameVersions(name, more, colours) {
    const words = name.split(' ');
    const half = Math.ceil(words.length / 2);
    const names = [[name]];
    if (words.length > 1) {
        names.push([words.slice(0, half).join(' '), words.slice(half).join(' ')]);
    }
    const line = (px, weight, colour) => text => ({ text, px, weight, colour });
    const big = line(14, 700, colours.head);
    const under = line(12, 600, colours.text);
    const versions = more.flatMap(m => names.map(n => [...n.map(big), ...m.map(under)]));
    versions.push(...names.map(n => n.map(big)), ...names.map(n => n.map(line(11, 700, colours.head))));
    if (more.length) {
        versions.push([line(12, 700, colours.head)(more.at(-1)[0])]);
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

/* The place of the first version that fits inside the shape and over nothing in taken; null when none does. */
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
        const [width, height] = measure(g, lines);
        for (const turn of [false, true]) {
            const w = (turn ? height : width) / 2 + 3;
            const h = (turn ? width : height) / 2 + 2;
            for (const spot of spots) {
                const word = { lines, spot, turn, w, h, points };
                const b = boxAt(view, word);
                if (within(ring, b) && !taken.some(t => clash(t, b))) {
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
function search(g, view, floor, colours, taken) {
    const found = floor.sections.map(s => place(g, view, s.points, nameVersions(s.name, s.lines, colours), taken)).filter(Boolean);
    for (const label of floor.labels) {
        const lines = [{ text: label.text, px: 12.5, weight: 600, colour: colours.soft }];
        const [width, height] = measure(g, lines);
        const word = { lines, spot: label.at, turn: false, w: width / 2 + 3, h: height / 2 + 1 };
        const b = boxAt(view, word);
        if (!taken.some(t => clash(t, b)) && !crossed(view, floor, b)) {
            taken.push(b);
            found.push(word);
        }
    }
    return found;
}

/* Writes the words. While the view moves those of the last search go with it, and one that no longer fits is left out. */
export function drawWords(g, view, floor, colours, { dots = [], memory = {} } = {}) {
    const taken = dots.filter(d => d.tap !== false).map(d => [d.x - d.r, d.y - d.r, d.x + d.r, d.y + d.r]);
    const again = !view.moving || memory.floor !== floor;
    if (again) {
        Object.assign(memory, { floor, words: search(g, view, floor, colours, [...taken]) });
    }
    for (const word of memory.words) {
        const b = boxAt(view, word);
        const fits = again || (!taken.some(t => clash(t, b))
            && (word.points ? within(word.points.map(p => view.toS(p)), b) : !crossed(view, floor, b)));
        if (fits) {
            taken.push(b);
            write(g, word.lines, view.toS(word.spot), word.turn);
        }
    }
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
