/* The boulders' dots on a floor: which show, how large, how they look and which one a tap means. */

const LARGE_FROM = 21; // pixels per unit of the floor
const DARK = '#14141f';

/* All of them once zoomed in, else the open section's; a filtered floor is given its matches only, and shows each. */
export function shownDots(view, floor, chosen) {
    const large = view.s >= LARGE_FROM;
    return (floor.dots ?? []).filter(d => large || floor.filtered || d.section === chosen).map(d => {
        const [x, y] = view.toS(d.at);
        return { ...d, x, y, r: large ? 13 : 7, large };
    });
}

/* The dot nearest to p, if one is within reach. */
export function nearest(dots, [x, y], reach) {
    const off = d => Math.hypot(d.x - x, d.y - y);
    return dots.filter(d => off(d) <= reach).sort((a, b) => off(a) - off(b))[0] ?? null;
}

/* White or dark, whichever stands out more from a #rrggbb. */
export function textOn(fill) {
    const [r, g, b] = [1, 3, 5].map(i => parseInt(fill.slice(i, i + 2), 16) / 255)
        .map(c => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
    const light = 0.2126 * r + 0.7152 * g + 0.0722 * b;
    return 1.05 / (light + 0.05) >= (light + 0.05) / 0.057 ? '#ffffff' : DARK;
}

/* A #rrggbb mixed with the floor's colour: what a dot that is done or pale looks like. share is how much of it stays. */
export function dimmed(fill, floor, share = 0.6) {
    const at = (c, i) => parseInt(c.slice(i, i + 2), 16);
    return `#${[1, 3, 5].map(i => Math.round(at(fill, i) * share + at(floor, i) * (1 - share)).toString(16).padStart(2, '0')).join('')}`;
}

/* One check mark for a send, two for a flash, around x. */
function checks(g, { x, y, r, fill, checks: count }) {
    const [w, step] = [r * 0.5, r * 0.44];
    const left = x - (w + (count - 1) * step) / 2;
    const path = () => {
        g.beginPath();
        for (let i = 0; i < count; i++) {
            g.moveTo(left + i * step, y);
            g.lineTo(left + i * step + w * 0.36, y + w * 0.36);
            g.lineTo(left + i * step + w, y - w * 0.4);
        }
    };
    path();
    if (fill.length > 1) {
        g.strokeStyle = DARK;
        g.lineWidth = 4;
        g.stroke();
    }
    g.strokeStyle = fill.length > 1 ? '#ffffff' : textOn(fill[0]);
    g.lineWidth = 1.8;
    g.stroke();
}

function grade(g, { x, y, fill, grade: text }) {
    g.font = `750 ${text.length > 2 ? 10 : 11.5}px 'Manrope', ui-sans-serif, system-ui, sans-serif`;
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    g.fillStyle = fill.length > 1 ? '#ffffff' : textOn(fill[0]);
    if (fill.length > 1) {
        // No one colour stands out on four: a dark edge round the letters.
        g.strokeStyle = DARK;
        g.lineWidth = 3;
        g.strokeText(text, x, y + 0.6);
    }
    g.fillText(text, x, y + 0.6);
}

/* checks: 1 for a boulder the reader sent, 2 for one they flashed. It is dimmed, but its words are not.
   pale: only climbers call it what the map is filtered to, not the gym. It is fainter still, and its rim is dashed. */
export function drawDot(g, dot, colours) {
    const { x, y, r } = dot;
    const share = dot.pale ? 0.4 : dot.checks ? 0.6 : 1;
    const fill = share < 1 ? dot.fill.map(colour => dimmed(colour, colours.floor, share)) : dot.fill;
    fill.forEach((colour, i) => {
        const [from, to] = [i, i + 1].map(n => n * 2 * Math.PI / fill.length - Math.PI / 2);
        g.beginPath();
        if (fill.length > 1) {
            g.moveTo(x, y);
        }
        g.arc(x, y, r, from, to);
        g.fillStyle = colour;
        g.fill();
    });
    g.beginPath();
    g.arc(x, y, r, 0, 2 * Math.PI);
    g.strokeStyle = colours.head;
    g.lineWidth = 1.6;
    if (dot.pale) {
        g.setLineDash([3, 3]);
    }
    g.stroke();
    if (dot.pale) {
        g.setLineDash([]);
    }
    const worded = dot.large && dot.grade;
    if (worded) {
        grade(g, { ...dot, fill, y: dot.checks ? y - 3 : y });
    }
    if (dot.checks) {
        checks(g, { ...dot, fill, y: worded ? y + 7 : y });
    }
}
