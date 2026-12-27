/* The words of a floor as the map builder and the spot page have them: names turned where that fits, the longest version that
   fits inside its section, at every zoom. Their places are searched only while the map rests; meanwhile they stay where they were. */
import { box, heart } from './gym-map-shapes.js';
import { boxAt, clash, crossed, fontOf, within } from './gym-map-word-space.js';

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

/* A place for the sections' words, then for the floor's labels where they are still free. */
function search(g, view, floor, colours, taken) {
    const found = floor.sections.map(s => place(g, view, s.points, nameVersions(s.name, s.lines ?? [], colours), taken)).filter(Boolean);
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
    const taken = dots.map(d => [d.x - d.r, d.y - d.r, d.x + d.r, d.y + d.r]);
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
