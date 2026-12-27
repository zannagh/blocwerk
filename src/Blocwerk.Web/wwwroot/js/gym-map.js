/* A gym's map (GymMapPart.razor): the canvas, the sheet's height and the button back to the whole floor. */
import { box, inside } from './gym-map-shapes.js';
import { View } from './gym-map-view.js';
import { drawFloor } from './gym-map-draw.js';
import { drawPills } from './gym-map-pills.js';
import { LAYER_COLOURS } from './gym-map-layers.js';
import { nearest, shownDots } from './gym-map-dots.js';
import { Sheet } from './gym-map-sheet.js';

const COLOURS = {
    floor: '--map-floor', fresh: '--map-fresh', month: '--map-month', older: '--map-older', line: '--map-line',
    head: '--text-heading', text: '--text', soft: '--text-secondary', accent: '--accent',
    ...LAYER_COLOURS,
};

function readColours(root) {
    const style = getComputedStyle(root);
    return Object.fromEntries(Object.entries(COLOURS).map(([name, property]) => [name, style.getPropertyValue(property).trim()]));
}

class GymMap {
    constructor(root, dotnet) {
        Object.assign(this, { root, dotnet, floor: null, chosen: null, colours: readColours(root), memory: {}, abort: new AbortController() });
        this.stage = root.querySelector('.gym-map-stage');
        this.button = root.querySelector('.gym-map-whole');
        this.view = new View(root.querySelector('canvas'), {
            scrolls: true,
            free: () => this.insets(),
            draw: g => this.floor && drawFloor(g, this.view, this.floor, this.colours, this.chosen, this.memory, drawPills),
            resized: () => {
                this.sheet.to(this.sheet.at);
                this.frame(false);
            },
            away: on => this.stage.toggleAttribute('data-away', on),
            tap: (p, touch) => this.tap(p, touch),
        });
        this.sheet = new Sheet(root.querySelector('.gym-map-sheet'), () => {
            this.button.style.bottom = `${this.sheet.cover() + 10}px`;
        }, this.abort.signal);
        this.button.addEventListener('click', () => this.whole(true), { signal: this.abort.signal });
        this.watch();
    }

    /* Draws again when the colour scheme changes, and once the fonts are there. */
    watch() {
        const recolour = () => {
            this.colours = readColours(this.root);
            this.view.paint();
        };
        matchMedia('(prefers-color-scheme: dark)').addEventListener('change', recolour, { signal: this.abort.signal });
        this.theme = new MutationObserver(recolour);
        this.theme.observe(document.documentElement, { attributeFilter: ['data-theme'] });
        document.fonts.ready.then(() => this.view.paint());
    }

    tap(p, touch) {
        const dot = this.floor && nearest(shownDots(this.view, this.floor, this.chosen), p, touch ? 22 : 14);
        if (dot) {
            this.dotnet.invokeMethodAsync('BoulderTapped', dot.id);
            return;
        }
        const hit = this.floor?.sections.findLast(s => inside(s.points, this.view.toW(p)));
        if (hit || this.chosen) {
            this.dotnet.invokeMethodAsync('SectionTapped', hit?.id ?? null);
        }
    }

    /* What lies over the canvas: the legend above, the sheet below. */
    insets() { return [38, 10, this.sheet.cover() + 10, 10]; }

    whole(move) {
        const { outline, width, height } = this.floor;
        this.view.wholeS = this.view.fitScale(outline ? box(outline) : [0, 0, width, height], this.insets());
        this.view.fit(outline ? box(outline) : [0, 0, width, height], this.insets(), move);
    }

    /* The chosen section where one is drawn here, else the whole floor. */
    frame(move) {
        const picked = this.floor?.sections.find(s => s.id === this.chosen);
        if (this.floor) {
            const { outline, width, height } = this.floor;
            this.view.wholeS = this.view.fitScale(outline ? box(outline) : [0, 0, width, height], this.insets());
        }

        if (picked) {
            const [x, y, u, v] = box(picked.points);
            this.view.fit([x - 1.6, y - 1.6, u + 1.6, v + 1.6], this.insets(), move, 26, true);
        } else if (this.floor) {
            this.whole(move);
        }
    }

    show(next, selected) {
        const moved = this.floor?.id !== next.id;
        const changed = moved || selected !== this.chosen || next.filtering !== this.floor.filtering;
        Object.assign(this, { floor: next, chosen: selected });
        this.view.size = [next.width, next.height];
        this.sheet.to(changed ? (selected || next.filtering ? 'half' : 'low') : this.sheet.at);
        this.view.resize();
        if (changed) {
            this.frame(!moved);
        }
    }

    dispose() {
        this.abort.abort();
        this.theme.disconnect();
        this.view.dispose();
    }
}

export const mount = (root, dotnet) => new GymMap(root, dotnet);
