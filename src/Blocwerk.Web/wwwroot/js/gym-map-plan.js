/* A visitor's map (PublicGymMap.razor): the server's drawing moves by its viewBox, with the same View as the signed-in map. */
import { View } from './gym-map-view.js';
import { radiusAt } from './gym-map-dots.js';
import { capAt, largeAt, marksAt, spacingOf } from './gym-map-density.js';
import { spreadPills } from './gym-map-pill-space.js';
import { nameAlpha } from './gym-map-pills.js';

const NONE = [0, 0, 0, 0];
const plans = new WeakMap();

/* "x y width height" as the corners [x, y, u, v]. */
function corners(text) {
    const [x, y, w, h] = text.trim().split(/\s+/).map(Number);
    return [x, y, x + w, y + h];
}

const round = n => Math.round(n * 1e4) / 1e4;

class Plan {
    constructor(svg) {
        const [x, y, u, v] = corners(svg.dataset.view);
        Object.assign(this, { svg, base: [x, y, u, v], whole: corners(svg.dataset.whole ?? svg.dataset.view), away: false });
        this.cropped = this.whole.some((n, i) => Math.abs(n - this.base[i]) > 1e-6);
        this.button = svg.closest('.gym-plan')?.querySelector('.gym-plan-whole');
        const marked = selector => [...svg.querySelectorAll(selector)].map(node => ({ node, at: node.dataset.at.split(' ').map(Number), k: 1 }));
        this.words = marked('[data-at]:not([data-fluid])');
        // Dots, as the signed-in map sizes them: a few pixels zoomed out, growing into the large ones.
        this.dots = marked('[data-fluid]');
        this.pills = svg.querySelector('.gym-plan-pills');
        // How closely the dots in the drawing stand (gym-map-density.js).
        this.spacing = spacingOf(this.dots.map(dot => dot.at));
        this.abort = new AbortController();
        // The height stays where the page put it, whatever the viewBox becomes.
        svg.style.aspectRatio = `${u - x} / ${v - y}`;
        // As a page of a gym (PublicGymPages.razor) the whole drawing leaves a swipe to the carousel too.
        const track = svg.closest('.gym-pages')?.querySelector('.wall-carousel');
        this.still = track ? 'pan-x pan-y' : 'pan-y';
        svg.style.touchAction = this.still;
        this.view = new View(svg, {
            pages: track && (() => !globalThis.wallCarousel?.beside(track)),
            late: true,
            scrolls: true,
            draw: () => this.draw(),
            resized: () => this.resized(),
            away: on => this.leave(on),
            tap: () => {},
        });
        this.view.size = [this.whole[2], this.whole[3]];
        this.listen();
        // A sign that the drawing listens: before it, a wheel or a drag goes to the page.
        svg.dataset.live = 'true';
    }

    listen() {
        const { signal } = this.abort;
        // A link is dragged as a picture otherwise, and the floor with it.
        this.svg.addEventListener('dragstart', e => e.preventDefault(), { signal });
        this.svg.addEventListener('focusin', e => this.focused(e.target), { signal });
        if (this.button) {
            this.button.hidden = !this.cropped;
            this.button.addEventListener('click', () => this.view.fly(this.fitted(this.whole), true), { signal });
        }
    }

    /* Where the box lies, centred, as large as the stage holds it. */
    fitted([x, y, u, v]) {
        const { w, h } = this.view;
        const s = Math.max(0.1, Math.min(w / (u - x), h / (v - y)));
        return { s, x: (w - (u - x) * s) / 2 - x * s, y: (h - (v - y) * s) / 2 - y * s };
    }

    resized() {
        const { view } = this;
        if (!view.home || !this.away) {
            view.fit(this.base, NONE, false, Infinity);
            view.most = Math.max(90, view.home.s * 6);
        }
        view.least = Math.min(4, this.fitted(this.whole).s, view.home?.s ?? 4);
    }

    /* Touch scrolls the page while the whole drawing shows, and moves the drawing once it is zoomed. */
    leave(on) {
        if (on === this.away) {
            return;
        }
        this.away = on;
        this.svg.style.touchAction = on ? 'none' : this.still;
        if (this.button) {
            this.button.hidden = !on && !this.cropped;
        }
    }

    draw() {
        const { s, x, y, w, h, home } = this.view;
        this.svg.setAttribute('viewBox', [-x / s, -y / s, w / s, h / s].map(round).join(' '));
        const whole = this.fitted(this.whole).s;
        if (this.svg.querySelector('.gym-plan-beyond')) {
            this.svg.toggleAttribute('data-wide', s < Math.sqrt(home.s * whole));
        }
        this.svg.toggleAttribute('data-large', largeAt(s, this.spacing, whole));
        this.svg.toggleAttribute('data-overall', !this.cropped && !largeAt(s, this.spacing, whole) && !marksAt(s, whole));
        // The names fade as the dots take over, as on the signed-in map.
        if (this.pills) {
            this.pills.style.opacity = nameAlpha(s, whole);
        }
        for (const word of this.words) {
            this.scale(word, Math.min(1, (word.node.dataset.ref === 'whole' ? whole : home.s) / s));
        }
        for (const dot of this.dots) {
            this.scale(dot, Math.min(radiusAt(s), capAt(s, this.spacing, whole)) / (s * Number(dot.node.dataset.fluid)));
        }
        // The pills last: they have their size now, and the larger section's keeps its place (gym-map-pill-space.js).
        if (this.pills && Number(this.pills.style.opacity) > 0) {
            spreadPills(this.svg, [...this.pills.querySelectorAll('.gym-plan-pill')], s);
        }
    }

    /* Draws a node k times its size around its own place. */
    scale(item, factor) {
        const k = round(factor);
        if (k === item.k || !Number.isFinite(k)) {
            return;
        }
        item.k = k;
        const [ax, ay] = item.at;
        if (k === 1) {
            item.node.removeAttribute('transform');
        } else {
            item.node.setAttribute('transform', `translate(${ax} ${ay}) scale(${k}) translate(${-ax} ${-ay})`);
        }
    }

    /* Tabbing to a link that is out of sight brings the whole drawing back, where it is. */
    focused(target) {
        const link = target.closest?.('a');
        if (!link || !this.away) {
            return;
        }
        const [a, b] = [link.getBoundingClientRect(), this.svg.getBoundingClientRect()];
        if (a.right < b.left || a.left > b.right || a.bottom < b.top || a.top > b.bottom) {
            this.view.fly(this.view.home, true);
        }
    }

    dispose() {
        delete this.svg.dataset.live;
        this.abort.abort();
        this.view.dispose();
    }
}

export function mount(svg) {
    plans.get(svg)?.dispose();
    const plan = new Plan(svg);
    plans.set(svg, plan);
    return plan;
}

export function dispose(svg) {
    plans.get(svg)?.dispose();
    plans.delete(svg);
}
