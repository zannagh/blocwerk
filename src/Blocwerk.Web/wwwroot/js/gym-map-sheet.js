/* The sheet over the map: low, half or full, dragged at its head; a tap on its grip steps through. */

const STEPS = ['low', 'half', 'full'];

export const height = (at, stage) => (at === 'low' ? 74 : at === 'half' ? Math.round(Math.min(stage * 0.56, 420)) : stage - 8);

export const next = at => STEPS[(STEPS.indexOf(at) + 1) % STEPS.length];

/* Where a drag ends: the step nearest to its height; one further when a drag of some length would fall back. */
export function snap(at, ended, went, stage) {
    const off = step => Math.abs(height(step, stage) - ended);
    const nearest = [...STEPS].sort((a, b) => off(a) - off(b))[0];
    if (nearest !== at || Math.abs(went) <= 40) {
        return nearest;
    }
    return STEPS[Math.max(0, Math.min(2, STEPS.indexOf(at) + Math.sign(went)))];
}

export class Sheet {
    constructor(element, changed, signal) {
        Object.assign(this, { element, changed, at: 'low', from: null });
        element.addEventListener('pointerdown', e => this.down(e), { signal });
        addEventListener('pointermove', e => this.move(e), { signal });
        addEventListener('pointerup', () => this.up(), { signal });
        addEventListener('pointercancel', () => this.up(), { signal });
        element.addEventListener('click', e => {
            // A drag ends in a click too, which is not a tap on the grip.
            if (e.target.closest('.gym-map-grip') && performance.now() - (this.dragged ?? -1000) > 250) {
                this.to(next(this.at));
            }
        }, { signal });
    }

    get stage() { return this.element.parentElement.clientHeight; }

    to(at) {
        this.at = at;
        this.element.style.height = `${height(at, this.stage)}px`;
        this.element.dataset.at = at;
        this.element.querySelector('.gym-map-grip').setAttribute('aria-expanded', at !== 'low');
        this.changed();
    }

    /* How much of the map it covers, at most half; none where it stands beside the map or in the list. */
    cover() {
        return getComputedStyle(this.element).position === 'absolute' ? Math.min(height(this.at, this.stage), height('half', this.stage)) : 0;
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
        }
    }

    up() {
        const from = this.from;
        this.from = null;
        if (!from) {
            return;
        }
        this.element.style.transition = '';
        if (Math.abs(from.went) >= 5) {
            this.dragged = performance.now();
            this.dragging = true;
            this.to(snap(this.at, this.element.offsetHeight, from.went, this.stage));
            this.dragging = false;
        }
    }
}
