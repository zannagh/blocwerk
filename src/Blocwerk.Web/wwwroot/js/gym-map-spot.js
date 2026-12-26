/* A boulder's place on its gym's map (SectionBoulderSpot.razor): the floor around one section, and a tap that sets a dot. */
import { box, inside } from './gym-map-shapes.js';
import { View } from './gym-map-view.js';
import { drawFloor } from './gym-map-draw.js';

const COLOURS = {
    floor: '--map-floor', older: '--map-older', line: '--map-line',
    head: '--text-heading', text: '--text', soft: '--text-secondary', accent: '--accent',
};
const MARGIN = 1.6; // floor units around the section
const RADIUS = 9;

function readColours(element) {
    const style = getComputedStyle(element);
    return Object.fromEntries(Object.entries(COLOURS).map(([name, property]) => [name, style.getPropertyValue(property).trim()]));
}

/* The fills in equal parts of the circle, a dark rim, and a light one so that it stands on a dark floor too. */
function drawDot(g, [x, y], fills) {
    const circle = (radius, colour, width) => {
        g.beginPath();
        g.arc(x, y, radius, 0, 2 * Math.PI);
        g.strokeStyle = colour;
        g.lineWidth = width;
        g.stroke();
    };
    fills.forEach((fill, i) => {
        const from = -Math.PI / 2 + (i * 2 * Math.PI) / fills.length;
        g.beginPath();
        g.moveTo(x, y);
        g.arc(x, y, RADIUS, from, from + (2 * Math.PI) / fills.length);
        g.closePath();
        g.fillStyle = fill;
        g.fill();
    });
    circle(RADIUS, '#14141c', 2);
    circle(RADIUS + 2, '#ffffff', 1.5);
}

/* The part of a shape inside the box [left, top, right, bottom]. */
function cut(points, [x, y, u, v]) {
    for (const [axis, limit, sign] of [[0, x, 1], [1, y, 1], [0, u, -1], [1, v, -1]]) {
        points = points.flatMap((p, i) => {
            const q = points[(i + 1) % points.length];
            const [a, b] = [sign * (p[axis] - limit), sign * (q[axis] - limit)];
            const at = a * b < 0 ? [[p[0] + (q[0] - p[0]) * a / (a - b), p[1] + (q[1] - p[1]) * a / (a - b)]] : [];
            return a >= 0 ? [p, ...at] : at;
        });
    }
    return points;
}

class Spot {
    constructor(canvas, dotnet, floor) {
        Object.assign(this, { canvas, dotnet, floor, fills: [], place: null, colours: readColours(canvas), abort: new AbortController() });
        this.section = floor.sections.find(s => s.id === floor.sectionId);
        // One finger scrolls the page here (still); the wheel and a touchpad's pinch work as on the gym's page.
        this.view = new View(canvas, {
            still: true,
            scrolls: true,
            draw: g => this.draw(g),
            resized: () => this.fit(),
            away() {},
            tap() {},
        });
        this.view.size = [floor.width, floor.height];
        canvas.addEventListener('click', e => this.tap(e), { signal: this.abort.signal });
        this.watch();
        this.view.resize();
    }

    /* Draws again when the colour scheme changes, and once the fonts are there. */
    watch() {
        const recolour = () => {
            this.colours = readColours(this.canvas);
            this.view.paint();
        };
        matchMedia('(prefers-color-scheme: dark)').addEventListener('change', recolour, { signal: this.abort.signal });
        this.theme = new MutationObserver(recolour);
        this.theme.observe(document.documentElement, { attributeFilter: ['data-theme'] });
        document.fonts.ready.then(() => this.view.paint());
    }

    fit() {
        const [x, y, u, v] = box(this.section.points);
        this.view.fit([x - MARGIN, y - MARGIN, u + MARGIN, v + MARGIN], [8, 8, 8, 8], false, 40);
    }

    /* A section's words are placed inside its shape: cut to what the canvas shows, none is written half outside it. */
    shown() {
        const shown = [...this.view.toW([-2, -2]), ...this.view.toW([this.view.w + 2, this.view.h + 2])];
        const sections = this.floor.sections.map(s => ({ ...s, points: cut(s.points, shown) })).filter(s => s.points.length > 2);
        return { ...this.floor, sections };
    }

    draw(g) {
        drawFloor(g, this.view, this.shown(), this.colours, this.floor.sectionId);
        if (this.place) {
            drawDot(g, this.view.toS(this.place), this.fills);
        }
    }

    tap(e) {
        const at = this.view.toW(this.view.at(e));
        if (inside(this.section.points, at)) {
            this.dotnet.invokeMethodAsync('SpotTapped', at[0], at[1]);
        }
    }

    show(fills, place) {
        Object.assign(this, { fills, place });
        this.view.paint();
    }

    dispose() {
        this.abort.abort();
        this.theme.disconnect();
        this.view.dispose();
    }
}

export const mount = (canvas, dotnet, floor) => new Spot(canvas, dotnet, floor);
