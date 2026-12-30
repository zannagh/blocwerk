/* The card over the map: low, half or full, dragged at its head; a tap on its grip steps through. Without anything to show it is gone
   ('none'), and a drag down closes it. */

const STEPS = ['low', 'half', 'full'];

export const height = (at, stage) => (at === 'none' ? 0 : at === 'low' ? 74 : at === 'half' ? Math.round(Math.min(stage * 0.56, 420)) : stage - 8);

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

/* Whether a drag down closes the card: a section's once it is lower than its head, else (there is no lower step to see) at once. */
export const closes = (shows, ended, went) => (shows === 'section' ? ended < 52 : went < -40);

/* How long after a drag a click still belongs to it, in ms. */
const DRAG_CLICK = 250;

export class Sheet {
    constructor(element, changed, signal, closed) {
        Object.assign(this, { element, changed, closed, at: 'none', from: null });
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

    /* What a boulder's card or the filter shows at rest: of a boulder the buttons that log it. */
    get content() { return this.element.querySelector(this.element.dataset.shows === 'filter' ? '.gym-map-body > :last-child' : '.gym-map-log'); }

    /* Low is as high as the head, whose hint and long names take more than the usual room. A boulder and the filter have little to
       show: their half is as high as that. */
    height(at) {
        if (at === 'low') {
            return Math.max(height('low', this.stage), this.element.querySelector('.gym-map-sheet-head')?.offsetHeight ?? 0);
        }
        const last = at === 'half' && this.content;
        if (!last) {
            return height(at, this.stage);
        }
        const all = last.offsetTop + last.offsetHeight + 16;
        return Math.min(Math.max(all, this.height('low') + 1), height('full', this.stage));
    }

    /* Watches what the boulder's part holds: a line that comes later makes it higher. */
    watch() {
        const part = this.content;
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
        this.element.querySelector('.gym-map-grip')?.setAttribute('aria-expanded', at !== 'low');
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
            this.element.toggleAttribute('data-dragging', true);
            this.element.style.height = `${Math.max(30, Math.min(height('full', this.stage), from.height + from.went))}px`;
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
        this.element.removeAttribute('data-dragging');
        this.element.style.transition = '';
        if (Math.abs(from.went) >= 5) {
            this.dragged = performance.now();
            if (closes(this.element.dataset.shows, from.height + from.went, from.went)) {
                this.element.style.height = '0px';
                this.closed();
                return;
            }
            this.dragging = true;
            this.to(this.end(from));
            this.dragging = false;
        }
    }
}
