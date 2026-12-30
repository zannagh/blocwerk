/* A canvas with a floor on it: pan, wheel, pinch, tap and fitting a part of it. s is pixels per unit of the floor. */
import { twoFingers, wheelAndGestures } from './gym-map-wheel.js';

const MOST = 90;

export class View {
    constructor(canvas, hooks) {
        Object.assign(this, { canvas, hooks, g: canvas.getContext?.('2d'), s: 10, x: 0, y: 0, w: 0, h: 0, size: [1, 1], fingers: new Map() });
        this.abort = new AbortController();
        const on = (name, handler, passive = true) => canvas.addEventListener(name, handler, { signal: this.abort.signal, passive });
        // hooks.still: one pointer never moves the floor, one finger scrolls the page.
        if (hooks.still) {
            twoFingers(this, on);
        } else {
            on('pointerdown', e => this.down(e));
            on('pointermove', e => this.move(e));
            on('pointerup', e => this.up(e));
            on('pointercancel', e => this.lost(e));
            // hooks.late: the floor is drawn by a page whose links must stay taps, so a tap is the browser's own click.
            for (const name of hooks.late ? [] : ['contextmenu', 'dblclick']) {
                on(name, e => e.preventDefault(), false);
            }
        }
        wheelAndGestures(this, on);
        this.observer = new ResizeObserver(() => this.sized());
        this.observer.observe(canvas);
    }

    /* Sizing changes what the observer watches (the canvas, the drawing), which it must not do inside its own callback: the
       browser would report a loop that it could not deliver. So the next frame does it, before that frame is painted. */
    sized() {
        this.resizing ||= requestAnimationFrame(() => {
            this.resizing = 0;
            this.resize();
        });
    }

    at(e) {
        const r = this.canvas.getBoundingClientRect();
        return [e.clientX - r.left, e.clientY - r.top];
    }

    toS(p) { return [p[0] * this.s + this.x, p[1] * this.s + this.y]; }

    toW(p) { return [(p[0] - this.x) / this.s, (p[1] - this.y) / this.s]; }

    resize() {
        const r = this.canvas.getBoundingClientRect();
        if (!r.width || !r.height) {
            this.w = 0; // hidden: what is fitted meanwhile is fitted again when it shows, at whatever size
            return;
        }
        if (r.width === this.w && r.height === this.h) {
            return;
        }
        this.dpr = Math.min(3, devicePixelRatio || 1);
        [this.w, this.h] = [r.width, r.height];
        if (this.g) {
            this.canvas.width = Math.round(r.width * this.dpr);
            this.canvas.height = Math.round(r.height * this.dpr);
        }
        this.hooks.resized();
        this.draw();
    }

    /* Shows the box; insets is what lies over the canvas (top, right, bottom, left); part: not the whole floor. */
    fit([x, y, u, v], insets = [10, 10, 10, 10], move = false, most = 60, part = false) {
        if (!this.w) {
            return;
        }
        const [top, right, bottom, left] = insets;
        const w = this.w - left - right;
        const h = this.h - top - bottom;
        const s = Math.max(0.1, Math.min(w / (u - x), h / (v - y), most));
        this.home = { s, x: left + (w - (u - x) * s) / 2 - x * s, y: top + (h - (v - y) * s) / 2 - y * s, part };
        this.fly(this.home, move);
    }

    /* The scale at which fit() would show the box, without fitting it. */
    fitScale([x, y, u, v], insets = [10, 10, 10, 10], most = 60) {
        const [top, right, bottom, left] = insets;
        return Math.max(0.1, Math.min((this.w - left - right) / (u - x), (this.h - top - bottom) / (v - y), most));
    }

    fly(to, move) {
        this.stop();
        const from = { s: this.s, x: this.x, y: this.y };
        const set = k => {
            for (const n of ['s', 'x', 'y']) {
                this[n] = from[n] + (to[n] - from[n]) * k;
            }
        };
        if (!move || matchMedia('(prefers-reduced-motion: reduce)').matches) {
            set(1);
            this.paint();
            return;
        }
        const start = performance.now();
        const step = now => {
            const k = Math.max(0, Math.min(1, (now - start) / 240));
            set(1 - (1 - k) ** 3);
            this.stir();
            this.flying = k < 1 ? requestAnimationFrame(step) : 0;
            this.draw();
        };
        this.flying = requestAnimationFrame(step);
    }

    /* Moving until it has rested for 120 ms; then it is drawn once more. */
    stir() {
        this.moving = true;
        clearTimeout(this.rest);
        this.rest = setTimeout(() => {
            this.moving = false;
            this.paint();
        }, 120);
    }

    stop() {
        cancelAnimationFrame(this.flying);
        this.flying = 0;
    }

    zoomAt([px, py], factor) {
        const least = Math.min(4, this.home?.s ?? 4);
        const s = Math.max(this.least ?? least, Math.min(this.most ?? MOST, this.s * factor));
        const k = s / this.s;
        this.x = px - (px - this.x) * k;
        this.y = py - (py - this.y) * k;
        this.s = s;
        this.hold();
    }

    /* The middle of the canvas stays on the floor, so the map cannot get lost. A floor smaller than the free part of the canvas
       (hooks.free: what is not under the legend or the sheet) stays in the middle of it. */
    hold() {
        const [w, h] = this.size;
        if (this.hooks.free) {
            const [top, right, bottom, left] = this.hooks.free();
            this.x = this.kept(this.x, w * this.s, left, this.w - right);
            this.y = this.kept(this.y, h * this.s, top, this.h - bottom);
        } else {
            this.x = Math.min(this.w / 2, Math.max(this.w / 2 - w * this.s, this.x));
            this.y = Math.min(this.h / 2, Math.max(this.h / 2 - h * this.s, this.y));
        }

        this.stir();
        this.paint();
    }

    /* One axis: the floor's start, its length, and where the free part of the canvas begins and ends. */
    kept(start, length, from, to) {
        if (length <= to - from) {
            return from + (to - from - length) / 2;
        }
        const middle = (from + to) / 2;
        return Math.min(middle, Math.max(middle - length, start));
    }

    paint() {
        this.due ||= requestAnimationFrame(() => this.draw());
    }

    draw() {
        cancelAnimationFrame(this.due);
        this.due = 0;
        if (!this.w) {
            return;
        }
        this.g?.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
        this.g?.clearRect(0, 0, this.w, this.h);
        this.hooks.draw(this.g);
        const o = this.home;
        this.hooks.away(!!o && !this.flying && (o.part || this.shifted()));
    }

    /* Moved or zoomed away from where it was last fitted. */
    shifted() {
        const o = this.home;
        return Math.hypot(this.x - o.x, this.y - o.y) + Math.abs(this.s - o.s) * 20 > 6;
    }

    /* The whole floor lies there as it was fitted. */
    whole() { return !!this.home && !this.home.part && !this.flying && !this.shifted(); }

    /* Wheel or gesture moved the floor under a pointer that is down: that is no tap, and what it holds follows. */
    slid() {
        if (this.fingers.size) {
            this.moved = true;
            const [p] = this.fingers.values();
            this.drag?.move(p);
        }
    }

    down(e) {
        if (e.button > 1) {
            return;
        }
        this.stop();
        if (!this.hooks.late) {
            this.canvas.setPointerCapture(e.pointerId);
        }
        const p = this.at(e);
        this.fingers.set(e.pointerId, p);
        if (this.fingers.size === 1) {
            // A finger from the screen's edge is the swipe back's (edge-swipe.js): it may tap, and moves nothing.
            const edge = e.pointerType === 'touch' && !!globalThis.bwEdgeSwipe?.edgeOf(e.clientX, innerWidth);
            Object.assign(this, { start: p, moved: false, two: false, edge, slop: e.pointerType === 'mouse' ? 4 : 8 });
            this.rests = e.pointerType === 'touch' && !!this.hooks.pages?.() && this.whole();
            this.drag = edge || e.button ? null : this.hooks.grab?.(p, e.pointerType !== 'mouse');
        } else {
            this.drop();
            Object.assign(this, { two: true, edge: false, pinch: null });
            this.capture();
        }
    }

    /* A late View takes its pointers only once they move the floor: before that they may still click what is under them. */
    capture() {
        if (this.hooks.late) {
            for (const id of this.fingers.keys()) {
                this.canvas.setPointerCapture(id);
            }
        }
    }

    move(e) {
        const was = this.fingers.get(e.pointerId);
        if (!was) {
            return;
        }
        const p = this.at(e);
        this.fingers.set(e.pointerId, p);
        const [a, b] = this.fingers.values();
        if (b) {
            const now = { c: [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], d: Math.hypot(a[0] - b[0], a[1] - b[1]) };
            if (this.pinch) {
                this.x += now.c[0] - this.pinch.c[0];
                this.y += now.c[1] - this.pinch.c[1];
                this.zoomAt(now.c, now.d / (this.pinch.d || 1));
            }
            this.pinch = now;
            return;
        }
        if (!this.moved && Math.hypot(p[0] - this.start[0], p[1] - this.start[1]) >= this.slop) {
            this.moved = true;
            this.capture();
        }
        if (this.drag) {
            if (this.moved || this.drag.live) {
                this.drag.move(p);
            }
        } else if (this.moved && !this.edge && !this.rests) {
            this.x += p[0] - was[0];
            this.y += p[1] - was[1];
            this.hold();
        }
    }

    up(e) {
        if (!this.fingers.delete(e.pointerId)) {
            return;
        }
        this.pinch = null;
        if (!this.fingers.size && !this.two) {
            if (this.drag && (this.moved || this.drag.live)) {
                this.drag.end();
                this.drag = null;
            } else {
                this.drop();
                if (!this.moved) {
                    this.hooks.tap(this.at(e), e.pointerType !== 'mouse');
                }
            }
        }
    }

    lost(e) {
        this.fingers.delete(e.pointerId);
        this.pinch = null;
        this.two = true;
        this.drop();
    }

    /* Gives up what hooks.grab returned: { move(p), end(), cancel(), live: moves before the finger has gone anywhere }. */
    drop() {
        this.drag?.cancel();
        this.drag = null;
    }

    dispose() {
        this.abort.abort();
        this.observer.disconnect();
        cancelAnimationFrame(this.resizing);
        this.stop();
        cancelAnimationFrame(this.due);
        clearTimeout(this.rest);
    }
}
