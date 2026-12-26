/* The floor around one section (SectionCanvas.razor) with boulders' dots: a tap sets a boulder's place, or opens a dot. */
import { box, inside } from './gym-map-shapes.js';
import { View } from './gym-map-view.js';
import { drawFloor } from './gym-map-draw.js';
import { LAYER_COLOURS } from './gym-map-layers.js';
import { drawDot, nearest } from './gym-map-dots.js';

const COLOURS = {
    floor: '--map-floor', older: '--map-older', line: '--map-line',
    head: '--text-heading', text: '--text', soft: '--text-secondary', accent: '--accent',
    ...LAYER_COLOURS,
};
const MARGIN = 1.6; // floor units around the section
const RADIUS = 9;
const AMONG_DOTS = 15; // the mark, where other dots are around

function readColours(element) {
    const style = getComputedStyle(element);
    return Object.fromEntries(Object.entries(COLOURS).map(([name, property]) => [name, style.getPropertyValue(property).trim()]));
}

/* The mark: the fills in equal parts of the circle, a dark rim, and a light one so that it stands on a dark floor too. */
function drawMark(g, [x, y], fills, size) {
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
        g.arc(x, y, size, from, from + (2 * Math.PI) / fills.length);
        g.closePath();
        g.fillStyle = fill;
        g.fill();
    });
    circle(size, '#14141c', 2);
    circle(size + 2, '#ffffff', 1.5);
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
        Object.assign(this, { canvas, dotnet, floor, fills: [], place: null, dots: [], colours: readColours(canvas), abort: new AbortController() });
        this.section = floor.sections.find(s => s.id === floor.sectionId);
        // One finger scrolls the page here (still); two, the wheel and a touchpad's pinch work as on the gym's page.
        this.view = new View(canvas, {
            still: true,
            scrolls: true,
            draw: g => this.draw(g),
            resized: () => this.fit(),
            away: on => canvas.parentElement?.toggleAttribute('data-away', on),
            tap() {},
        });
        this.view.size = [floor.width, floor.height];
        canvas.addEventListener('click', e => this.tap(e), { signal: this.abort.signal });
        canvas.parentElement?.querySelector('button')?.addEventListener('click', () => this.fit(true), { signal: this.abort.signal });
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

    fit(move = false) {
        const [x, y, u, v] = box(this.section.points);
        this.view.fit([x - MARGIN, y - MARGIN, u + MARGIN, v + MARGIN], [8, 8, 8, 8], move, 40);
    }

    /* A section's words are placed inside its shape: cut to what the canvas shows, none is written half outside it. */
    shown() {
        const shown = [...this.view.toW([-2, -2]), ...this.view.toW([this.view.w + 2, this.view.h + 2])];
        const sections = this.floor.sections.map(s => ({ ...s, points: cut(s.points, shown) })).filter(s => s.points.length > 2);
        return { ...this.floor, sections };
    }

    draw(g) {
        drawFloor(g, this.view, this.shown(), this.colours, this.floor.sectionId);
        // While a place is set the others are only there to go by, and paler.
        g.globalAlpha = this.floor.opens ? 1 : 0.6;
        this.placedDots().forEach(d => drawDot(g, d, this.colours.head));
        g.globalAlpha = 1;
        if (this.place) {
            drawMark(g, this.view.toS(this.place), this.fills, this.dots.length ? AMONG_DOTS : RADIUS);
        }
    }

    placedDots() {
        return this.dots.map(d => {
            const [x, y] = this.view.toS(d.at);
            return { ...d, x, y, r: 13, large: true };
        });
    }

    tap(e) {
        if (this.floor.opens) {
            // The reach of the gym's map (gym-map.js).
            const dot = nearest(this.placedDots(), this.view.at(e), e.pointerType === 'mouse' ? 14 : 22);
            if (dot) {
                this.dotnet.invokeMethodAsync('DotTapped', dot.id);
            }
            return;
        }
        const at = this.view.toW(this.view.at(e));
        if (inside(this.section.points, at)) {
            this.dotnet.invokeMethodAsync('SpotTapped', at[0], at[1]);
        }
    }

    /* dots: null or left out keeps the ones there. */
    show(fills, place, dots) {
        Object.assign(this, { fills, place, dots: dots ?? this.dots });
        this.view.paint();
    }

    dispose() {
        this.abort.abort();
        this.theme.disconnect();
        this.view.dispose();
    }
}

export const mount = (canvas, dotnet, floor) => new Spot(canvas, dotnet, floor);
