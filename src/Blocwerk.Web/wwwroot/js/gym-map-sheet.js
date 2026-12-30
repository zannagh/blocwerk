/* The sheet over the map: low, half or full, dragged at its head; a tap on its grip steps through. */

const STEPS = ['low', 'half', 'full'];

export const height = (at, stage) => (at === 'low' ? 74 : at === 'half' ? Math.round(Math.min(stage * 0.56, 420)) : stage - 8);

export const next = at => STEPS[(STEPS.indexOf(at) + 1) % STEPS.length];

/* Where a drag ends: the step nearest to its height; one further when a drag of some length would fall back. */
export function snap(at, ended, went, stage, high = step => height(step, stage)) {
    const off = step => Math.abs(high(step) - ended);
    const nearest = [...STEPS].sort((a, b) => off(a) - off(b))[0];
    if (nearest !== at || Math.abs(went) <= 40) {
        return nearest;
    }
    return STEPS[Math.max(0, Math.min(2, STEPS.indexOf(at) + Math.sign(went)))];
}

/* How long after a drag a click still belongs to it, in ms. */
const DRAG_CLICK = 250;

export class Sheet {
    constructor(element, changed, signal) {
        Object.assign(this, { element, changed, at: 'low', from: null });
        // What a drag started on, such as the name's link, is not tapped by its end.
        element.addEventListener('click', e => this.wasDragged() && e.preventDefault(), { signal, capture: true });
        this.grown = new ResizeObserver(() => !this.from && this.to(this.at));
        signal.addEventListener('abort', () => this.grown.disconnect());
        element.addEventListener('pointerdown', e => this.down(e), { signal });
        addEventListener('pointermove', e => this.move(e), { signal });
        addEventListener('pointerup', () => this.up(), { signal });
        addEventListener('pointercancel', () => this.up(), { signal });
        element.addEventListener('click', e => {
            // A drag ends in a click too, which is not a tap on the grip.
            if (e.target.closest('.gym-map-grip') && !this.wasDragged()) {
                this.to(next(this.at));
            }
        }, { signal });
    }

    get stage() { return this.element.parentElement.clientHeight; }

    wasDragged() { return performance.now() - (this.dragged ?? -1000) <= DRAG_CLICK; }

    /* Low is as high as the head, whose hint and long names take more than the usual room. A boulder has little to show: its half
       is as high as that. */
    height(at) {
        if (at === 'low') {
            return Math.max(height('low', this.stage), this.element.querySelector('.gym-map-sheet-head').offsetHeight);
        }
        const last = at === 'half' && this.element.querySelector('.gym-map-boulder > :last-child');
        if (!last) {
            return height(at, this.stage);
        }
        const all = last.offsetTop + last.offsetHeight + (parseFloat(getComputedStyle(last.parentElement).paddingBottom) || 0);
        return Math.min(Math.max(all, this.height('low') + 1), height('full', this.stage));
    }

    /* Watches what the boulder's part holds: a line that comes later makes it higher. */
    watch() {
        const part = this.element.querySelector('.gym-map-boulder > :last-child');
        if (part !== this.watched) {
            this.grown.disconnect();
            this.watched = part;
            if (part) {
                this.grown.observe(part);
            }
        }
    }

    to(at) {
        this.at = at;
        this.watch();
        this.element.style.height = `${this.height(at)}px`;
        this.element.dataset.at = at;
        this.element.querySelector('.gym-map-grip').setAttribute('aria-expanded', at !== 'low');
        this.changed();
    }

    /* How much of the map it covers, at most half; none where it stands beside the map or in the list. */
    cover() {
        return getComputedStyle(this.element).position === 'absolute' ? Math.min(this.height(this.at), this.height('half')) : 0;
    }

    down(e) {
        if (e.target.closest('.gym-map-sheet-head') && !e.target.closest('button:not(.gym-map-grip)') && this.cover()) {
            this.from = { y: e.clientY, height: this.element.offsetHeight, went: 0 };
        }
    }

    move(e) {
        const from = this.from;
        if (!from) {
            return;
        }
        from.went = from.y - e.clientY;
        if (Math.abs(from.went) >= 5) {
            this.element.style.transition = 'none';
            this.element.style.height = `${Math.max(60, Math.min(height('full', this.stage), from.height + from.went))}px`;
            // Let go here, it goes to its top: over a boulder that opens the page (gym-map.js).
            this.element.toggleAttribute('data-ready', this.at !== 'full' && this.end(from) === 'full');
        }
    }

    /* The step a drag goes to when it is let go now. */
    end(from) { return snap(this.at, from.height + from.went, from.went, this.stage, at => this.height(at)); }

    up() {
        const from = this.from;
        this.from = null;
        if (!from) {
            return;
        }
        this.element.removeAttribute('data-ready');
        this.element.style.transition = '';
        if (Math.abs(from.went) >= 5) {
            this.dragged = performance.now();
            this.dragging = true;
            this.to(this.end(from));
            this.dragging = false;
        }
    }
}
