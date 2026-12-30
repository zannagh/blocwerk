/* Draws a floor: its ground, sections, layers and dots, and the words over them: the plain ones by default, or those of the
   `words` function it is given (gym-map-pills.js on a climber's map). */
import { drawDot, shownDots } from './gym-map-dots.js';
import { drawClimbing, drawMats, drawStairs, wallPoints, wallWidth } from './gym-map-layers.js';
import { drawWords as drawPlainWords } from './gym-map-words-plain.js';

export { drawPlainWords as drawWords };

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

/* The picture to trace: in the middle of the floor's area, keeping its proportions. */
function trace(g, view, { width, height, under: { image, strength } }) {
    const k = Math.min(width / image.width, height / image.height);
    const [x, y] = view.toS([(width - image.width * k) / 2, (height - image.height * k) / 2]);
    g.globalAlpha = strength;
    g.drawImage(image, x, y, image.width * k * view.s, image.height * k * view.s);
    g.globalAlpha = 1;
}

export function drawFloor(g, view, floor, colours, chosen, memory, words = drawPlainWords) {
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
    const tapped = floor.tapped && dots.find(d => d.id === floor.tapped);
    if (tapped) {
        g.beginPath();
        g.arc(tapped.x, tapped.y, tapped.r + 1, 0, 2 * Math.PI);
        g.strokeStyle = colours.accent;
        g.lineWidth = 4;
        g.stroke();
    }
    words(g, view, floor, colours, { dots, memory, open });
}
