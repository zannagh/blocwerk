/* A gym's map (GymMapPart.razor): the canvas, the sheet's height and the button back to the whole floor. */
import { box, inside } from './gym-map-shapes.js';
import { View } from './gym-map-view.js';
import { drawFloor } from './gym-map-draw.js';
import { drawPills } from './gym-map-pills.js';
import { LAYER_COLOURS } from './gym-map-layers.js';
import { nearest, shownDots } from './gym-map-dots.js';
import { Sheet } from './gym-map-sheet.js';
import { Keeper, applyView, fitted, keepView, keptView, snapshot } from './gym-map-keep.js';

const TURN_WAIT = 300; // ms after a turn of the device before the buttons' places are read again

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
        this.path = location.pathname;
        this.keeper = new Keeper(() => this.keep());
        this.button = root.querySelector('.gym-map-whole');
        this.view = new View(root.querySelector('canvas'), {
            scrolls: true,
            free: () => this.insets(),
            draw: g => {
                if (this.floor) {
                    drawFloor(g, this.view, this.floor, this.colours, this.chosen, this.memory, drawPills);
                    this.stage.dataset.scale = this.view.s.toFixed(2);
                    this.stage.dataset.free = this.insets().map(Math.round).join(' ');
                    this.keeper.note();
                }
            },
            resized: () => {
                this.sheet.to(this.sheet.at);
                if (!this.restore(false)) {
                    this.frame(false);
                }
            },
            away: on => this.stage.toggleAttribute('data-away', on),
            tap: (p, touch) => this.tap(p, touch),
        });
        this.sheet = new Sheet(root.querySelector('.gym-map-sheet'), () => {
            this.button.style.bottom = `${this.sheet.cover() + 10}px`;
            this.opened();
        }, this.abort.signal);
        this.button.addEventListener('click', () => this.whole(true), { signal: this.abort.signal });
        root.addEventListener('click', e => this.linkClicked(e), { signal: this.abort.signal });
        // After a turn of the device the floating buttons may stand elsewhere than when the map was fitted.
        addEventListener('orientationchange', () => this.refitSoon(), { signal: this.abort.signal });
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

    /* What lies over the canvas: the legend above, the sheet below, and at the sides the floating buttons (the floors at the
       left, the map/list switch and the filter at the right), so that nothing of the floor fitted lies under them. */
    insets() {
        const box = this.view.canvas.getBoundingClientRect();
        let [top, right, bottom, left] = [38, 10, this.sheet.cover() + 10, 10];
        for (const el of this.root.querySelectorAll('.gym-map-float .gym-map-floors, .gym-map-float .gym-map-seg, .gym-map-float .gym-map-filter')) {
            const r = el.getBoundingClientRect();
            if (r.width && box.width) {
                if (r.left + r.width / 2 < box.left + box.width / 2) {
                    left = Math.max(left, r.right - box.left + 8);
                } else {
                    right = Math.max(right, box.right - r.left + 8);
                }
            }
        }
        return [top, right, bottom, left];
    }

    whole(move) {
        this.fittedWith = this.insets().map(Math.round).join(' ');
        const { outline, width, height } = this.floor;
        this.view.wholeS = this.view.fitScale(outline ? box(outline) : [0, 0, width, height], this.insets());
        this.view.floorS = this.view.fitScale(outline ? box(outline) : [0, 0, width, height]);
        this.view.fit(outline ? box(outline) : [0, 0, width, height], this.insets(), move);
    }

    /* The chosen section where one is drawn here, else the whole floor. */
    frame(move) {
        const picked = this.floor?.sections.find(s => s.id === this.chosen);
        this.fittedWith = this.insets().map(Math.round).join(' ');
        if (this.floor) {
            const { outline, width, height } = this.floor;
            this.view.wholeS = this.view.fitScale(outline ? box(outline) : [0, 0, width, height], this.insets());
            this.view.floorS = this.view.fitScale(outline ? box(outline) : [0, 0, width, height]);
        }

        if (picked) {
            const [x, y, u, v] = box(picked.points);
            this.view.fit([x - 1.6, y - 1.6, u + 1.6, v + 1.6], this.insets(), move, 26, true);
        } else if (this.floor) {
            this.whole(move);
        }
    }

    /* A click on the name in the sheet's head, the link to the page of what it shows: the page is left, unless the click only opens it elsewhere (a new tab or
       window, a download) or something else has taken it. */
    linkClicked(e) {
        const link = e.target.closest('.gym-map-title a');
        if (!link || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey
            || (link.target && link.target !== '_self') || link.hasAttribute('download')) {
            return;
        }
        this.leave();
        // A navigation that is cancelled or fails says nothing to this page, and how long a slow one takes is not known. The map
        // is in use again when the reader touches it: that ends the wait, and the view is kept again.
        const touched = () => this.stayed();
        this.untouched?.();
        this.canvas = this.view.canvas;
        for (const name of ['pointerdown', 'wheel', 'keydown']) {
            this.canvas.addEventListener(name, touched, { once: true, signal: this.abort.signal });
        }
        this.untouched = () => ['pointerdown', 'wheel', 'keydown'].forEach(name => this.canvas.removeEventListener(name, touched));
    }

    /* Before the router leaves for a boulder's page: the view is written into this entry, the way back finds it there, and
       what this page still draws is not the view to keep. */
    leave() {
        this.keeper.flush();
        this.keeper.stop();
        this.left = snapshot(this.view);
    }

    /* The insets changed since the floor was fitted (the device was turned and the buttons moved after the first look): it is
       fitted again, unless the reader has moved the view meanwhile. */
    refitSoon() {
        clearTimeout(this.turned);
        this.turned = setTimeout(() => {
            const insets = this.insets().map(Math.round).join(' ');
            if (this.floor && this.view.w && insets !== this.fittedWith && fitted(this.view)) {
                this.sheet.to(this.sheet.at);
                this.frame(false);
            }
        }, TURN_WAIT);
    }

    /* Dragged to the top over a boulder (data-boulder, set by the page): its page opens. */
    opened() {
        const { at, element } = this.sheet;
        // Only a drag opens the page: a tap or Enter on the grip steps the sheet, it never leaves.
        if (at === 'full' && this.sheetWas !== 'full' && element.dataset.boulder && this.sheet.dragging) {
            this.leave();
            this.dotnet.invokeMethodAsync('OpenTapped');
        }
        this.sheetWas = at;
    }

    /* The zoom and pan the reader left (history entry), put back; until the reader moves it again it stays so through resizes. */
    restore(first) {
        if (first) {
            const kept = this.floor && keptView(this.floor.id);
            this.kept = kept ? { kept, rest: null } : null;
        }
        if (!this.kept || !this.view.w) {
            return false;
        }
        const { rest } = this.kept;
        const { s, x, y } = this.view;
        if (rest && (Math.abs(rest.s - s) > 1e-6 || Math.abs(rest.x - x) > 0.5 || Math.abs(rest.y - y) > 0.5)) {
            this.kept = null; // moved by the reader since
            return false;
        }
        this.kept.rest = applyView(this.view, this.kept.kept);
        return true;
    }

    keep() {
        // Not once the page has been left: the entry then is the destination's.
        if (this.floor && this.view.w && location.pathname === this.path) {
            keepView(this.floor.id, this.chosen, this.view);
        }
    }

    show(next, selected) {
        const moved = this.floor?.id !== next.id;
        const boulder = this.sheet.element.dataset.boulder || null;
        const reframe = moved || selected !== this.chosen || next.filtering !== this.floor.filtering;
        const changed = reframe || boulder !== this.boulder;
        Object.assign(this, { floor: next, chosen: selected, boulder });
        this.view.size = [next.width, next.height];
        this.sheet.to(changed ? (selected || next.filtering || boulder ? 'half' : 'low') : this.sheet.at);
        this.view.resize();
        if (reframe) {
            this.frame(!moved);
            if (moved) {
                this.restore(true);
            } else if (this.left) {
                // After a tap that left for a boulder, this page may be the one that comes back (the section it opens
                // is then fitted): it shows the map as it was left.
                applyView(this.view, this.left);
                this.left = null;
                this.keeper.resume();
            }
        }
    }

    /* The navigation did not happen: the view is kept again. */
    stayed() {
        this.untouched?.();
        this.untouched = null;
        this.left = null;
        this.keeper.resume();
    }

    dispose() {
        clearTimeout(this.turned);
        this.keeper.cancel();
        this.abort.abort();
        this.theme.disconnect();
        this.view.dispose();
    }
}

export const mount = (root, dotnet) => new GymMap(root, dotnet);
