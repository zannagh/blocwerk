/* Draws a floor. Words never lie over each other or outside their section: the longest version that fits is used. */
import { box, edges, heart, inside } from './gym-map-shapes.js';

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
    return [Math.max(...lines.map(width)), lines.reduce((h, t) => h + t.px * 1.28, 0)];
}

function write(g, lines, [x, y], turn) {
    g.save();
    g.translate(x, y);
    if (turn) {
        g.rotate(-Math.PI / 2);
    }
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    let at = -measure(g, lines)[1] / 2;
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

/* Writes the first version that fits inside the shape and over nothing in taken; false when none does. */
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
                const [cx, cy] = view.toS(spot);
                const b = [cx - w, cy - h, cx + w, cy + h];
                const rim = [[b[0], b[1]], [b[2], b[1]], [b[0], b[3]], [b[2], b[3]], [b[0], cy], [b[2], cy], [cx, b[1]], [cx, b[3]]];
                if (rim.every(c => inside(ring, c)) && !ring.some(q => q[0] > b[0] && q[0] < b[2] && q[1] > b[1] && q[1] < b[3]) && !taken.some(t => clash(t, b))) {
                    taken.push(b);
                    write(g, lines, [cx, cy], turn);
                    return true;
                }
            }
        }
    }
    return false;
}

/* Whether the outline or a wall runs through this box. */
function crossed(view, floor, b) {
    const lines = [...(floor.outline ? edges(floor.outline, true) : []), ...floor.walls.flatMap(w => edges(w, false))];
    return lines.some(([p, q]) => {
        const [x, y] = view.toS(p);
        const [u, v] = view.toS(q);
        const steps = Math.ceil(Math.hypot(u - x, v - y) / 5);
        return Array.from({ length: steps + 1 }, (_, i) => [x + (u - x) * i / steps, y + (v - y) * i / steps])
            .some(c => c[0] > b[0] && c[0] < b[2] && c[1] > b[1] && c[1] < b[3]);
    });
}

/* The sections' words, then the floor's labels where they are still free. */
export function drawWords(g, view, floor, colours) {
    const taken = [];
    for (const s of floor.sections) {
        place(g, view, s.points, nameVersions(s.name, s.lines, colours), taken);
    }
    for (const label of floor.labels) {
        const [x, y] = view.toS(label.at);
        const line = [{ text: label.text, px: 12.5, weight: 600, colour: colours.soft }];
        const [w, h] = measure(g, line);
        const b = [x - w / 2 - 3, y - h / 2 - 1, x + w / 2 + 3, y + h / 2 + 1];
        if (!taken.some(t => clash(t, b)) && !crossed(view, floor, b)) {
            taken.push(b);
            write(g, line, [x, y]);
        }
    }
}

export function drawFloor(g, view, floor, colours, chosen) {
    g.lineJoin = g.lineCap = 'round';
    if (floor.outline) {
        path(g, view, floor.outline, true);
        g.fillStyle = colours.floor;
        g.fill();
    }
    for (const s of floor.sections) {
        path(g, view, s.points, true);
        g.fillStyle = colours[s.age] ?? colours.older;
        g.fill();
        stroke(g, view, s.points, true, colours.line, 1.4);
    }
    if (floor.outline) {
        stroke(g, view, floor.outline, true, colours.head, 2.6);
    }
    for (const wall of floor.walls) {
        stroke(g, view, wall, false, colours.head, Math.max(3.5, view.s * 0.34));
    }
    const open = floor.sections.find(s => s.id === chosen);
    if (open) {
        stroke(g, view, open.points, true, colours.accent, 3.4);
    }
    drawWords(g, view, floor, colours);
}
