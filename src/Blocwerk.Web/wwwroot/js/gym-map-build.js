/*
 * The builder's canvas: puts a Draft on it, with the taps, drags and keys. The page around it has the bars and cards; it
 * calls the draft's methods and hands each answer to after().
 */
import { View } from './gym-map-view.js';
import { inside, edges } from './gym-map-shapes.js';
import { nice } from './gym-map-draft.js';
import { snapTo } from './gym-map-snap.js';
import { drawLens, Pace } from './gym-map-lens.js';
import { drawScene } from './gym-map-build-draw.js';
import { grab, labelAt, nearLine, nearPoint } from './gym-map-drag.js';

const TOOLS = ['move', 'outline', 'wall', 'section', 'label'];
const COLOURS = {
    ground: '--map-ground', floor: '--map-floor', fresh: '--map-fresh', month: '--map-month', older: '--map-older', line: '--map-line',
    grid: '--map-grid', surface: '--bg-surface', head: '--text-heading', text: '--text', soft: '--text-secondary', accent: '--accent',
};

const area = points => Math.abs(edges(points, true).reduce((sum, [a, b]) => sum + a[0] * b[1] - b[0] * a[1], 0) / 2);

export class Build {
    /*
     * root carries the colours. hooks, all optional: answered(answer), render() after anything that may change the bars,
     * away(on), covered() (a card lies over the map), shut() (close it), escape() (true when it closed something),
     * under(floorId) (the picture that lies under the drawing).
     */
    constructor({ root, canvas, lens }, draft, hooks = {}, keys = globalThis) {
        Object.assign(this, { root, lens, draft, hooks, snapping: true, finger: null, touch: false, pace: new Pace(), abort: new AbortController() });
        this.shown = draft.floor.id;
        this.readColours();
        this.view = new View(canvas, {
            draw: g => this.draw(g),
            resized: () => this.resized(),
            away: on => hooks.away?.(on),
            tap: p => this.tap(p),
            grab: (p, touch) => {
                this.touch = touch;
                return hooks.covered?.() ? null : grab(this, p, touch);
            },
        });
        this.view.size = [draft.floor.width, draft.floor.height];
        keys.addEventListener('keydown', e => this.key(e), { signal: this.abort.signal });
        this.watch();
    }

    readColours() {
        const style = getComputedStyle(this.root);
        this.colours = Object.fromEntries(Object.entries(COLOURS).map(([name, property]) => [name, style.getPropertyValue(property).trim()]));
    }

    /* Draws again when the colour scheme changes, and once the fonts are there. */
    watch() {
        const recolour = () => {
            this.readColours();
            this.view.paint();
        };
        matchMedia('(prefers-color-scheme: dark)').addEventListener('change', recolour, { signal: this.abort.signal });
        this.theme = new MutationObserver(recolour);
        this.theme.observe(document.documentElement, { attributeFilter: ['data-theme'] });
        document.fonts.ready.then(() => this.view.paint());
    }

    fit(move = true) {
        const { id, width, height } = this.draft.floor;
        this.shown = id;
        this.view.size = [width, height];
        this.view.fit([0, 0, width, height], [12, 12, 12, 12], move);
    }

    /* The canvas changed its size: what is shown stays, the same middle and scale, unless that was the whole floor. */
    resized() {
        const { view, size } = this;
        const { s, x, y, home } = view;
        const whole = !size || !home || Math.hypot(x - home.x, y - home.y) + Math.abs(s - home.s) * 20 <= 6;
        this.size = [view.w, view.h];
        this.fit(false);
        if (!whole) {
            Object.assign(view, { s, x: x + (view.w - size[0]) / 2, y: y + (view.h - size[1]) / 2 });
            view.hold();
        }
    }

    /* After any call of the draft: tells the answer, fits another floor, draws again. */
    after(answer = {}) {
        if (answer.said || answer.asks || answer.refused) {
            this.hooks.answered?.(answer);
        }
        if (this.draft.floor.id !== this.shown) {
            this.fit(false);
        }
        this.hooks.render?.();
        this.view.paint();
    }

    snap(at, options = {}) { return snapTo(this.view, this.draft.floor, at, { ...options, on: this.snapping }); }

    /* The spot for a new point of the drawing. */
    snapNew(at) {
        const points = this.draft.drawing?.points ?? [];
        const near = points.length ? [points.at(-1), points[0]] : [];
        const first = points.length > 2 ? points[0] : null;
        const held = this.snap(at, { near, first });
        held.p = this.draft.clamp(held.p);
        return held;
    }

    /* The finger works at `at`, its point is `held`: the magnifier's clock runs until release. */
    hold(at, held) {
        const began = !this.finger;
        this.finger = { at, held };
        if (began) {
            this.pace.began(at, performance.now());
            const tick = () => {
                if (this.finger) {
                    this.pace.moved(this.finger.at, performance.now());
                    this.view.paint();
                    requestAnimationFrame(tick);
                }
            };
            requestAnimationFrame(tick);
        }
        this.view.paint();
    }

    release() {
        this.finger = null;
        this.view.paint();
    }

    draw(g) {
        const held = this.finger?.held ?? null;
        const under = this.hooks.under?.(this.draft.floor.id);
        drawScene(g, this.view, this.draft, held, this.colours, { under });
        const on = !!held && this.pace.shown;
        this.lens.classList.toggle('on', on);
        if (on) {
            drawLens(this.lens, this.view, { at: this.finger.at, spot: held.p }, this.colours,
                (into, view) => drawScene(into, view, this.draft, held, this.colours, { inLens: true, under }));
        }
    }

    tap(p) {
        const { draft, view, touch } = this;
        if (this.hooks.covered?.()) {
            this.hooks.shut?.();
        } else if (draft.tool === 'label') {
            this.after(draft.askLabel(nice(view.toW(p))));
        } else if (draft.drawsNow) {
            this.after(draft.addPoint(this.snapNew(p)));
        } else {
            const point = nearPoint(this, p, touch ? 24 : 12);
            const shape = draft.shape;
            const on = shape?.points && nearLine(view, shape.points, shape.closed, p, touch ? 18 : 9);
            if (point >= 0) {
                draft.point = point === draft.point ? null : point;
                this.after();
            } else if (on) {
                this.after(draft.insertPoint(on.index, on.p));
            } else {
                this.choose(p);
            }
        }
    }

    /* A label first, then a wall line, then the smallest section under the finger. */
    choose(p) {
        const { draft, view, touch } = this;
        draft.point = null;
        if (draft.tool === 'move') {
            const floor = draft.floor;
            const label = labelAt(this, p);
            const wall = floor.walls.find(w => nearLine(view, w.points, false, p, touch ? 18 : 9));
            const section = floor.sections.filter(s => s.points && inside(s.points, view.toW(p)))
                .sort((a, b) => area(a.points) - area(b.points))[0];
            const [kind, found] = label ? ['label', label] : wall ? ['wall', wall] : ['section', section];
            draft.picked = found ? { kind, id: found.id } : null;
        }
        this.after();
    }

    key(e) {
        const typing = e.target.closest?.('input,select,textarea');
        if (typing && e.key !== 'Escape') {
            return;
        }
        // Under a card only Escape works; a held Delete would take the shape after the point.
        const removes = e.key === 'Delete' || e.key === 'Backspace';
        if (this.finger || this.draft.before || (removes && e.repeat) || (e.key !== 'Escape' && this.hooks.covered?.())) {
            return;
        }
        const command = e.metaKey || e.ctrlKey;
        const answer = command ? this.commandKey(e) : this.plainKey(e);
        if (answer) {
            e.preventDefault();
            this.after(answer);
        }
    }

    commandKey(e) {
        if (e.key.toLowerCase() !== 'z') {
            return null;
        }
        return e.shiftKey ? this.draft.redo() : this.draft.undo();
    }

    plainKey(e) {
        const draft = this.draft;
        if (e.key === 'Escape') {
            return this.hooks.escape?.() ? {} : draft.letGo();
        }
        if (TOOLS[e.key - 1]) {
            return draft.setTool(TOOLS[e.key - 1]);
        }
        // On a button Enter presses that button.
        if (e.key === 'Enter' && draft.drawing && !e.target.closest?.('button')) {
            return draft.finish();
        }
        if ((e.key === 'Backspace' || e.key === 'Delete') && draft.chosen) {
            if (draft.point !== null) {
                return draft.removePoint();
            }
            return draft.chosen.kind === 'outline' ? null : draft.remove();
        }
        return null;
    }

    dispose() {
        this.view.drop();
        this.abort.abort();
        this.theme.disconnect();
        this.view.dispose();
        this.finger = null;
    }
}
