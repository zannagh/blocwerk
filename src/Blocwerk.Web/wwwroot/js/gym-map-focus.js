/* Side by side the map's card stands in the place of the list, and hides it. The focus goes with what a key opened: from the
   list to the card's way back, and from there to where it came from (the list or the filter's button). A mouse moves no focus. */
export class CardFocus {
    constructor(root, beside, signal) {
        Object.assign(this, { root, beside, shown: false, from: null, last: null, place: null });
        // Where the focus was is noted while it is there: what is hidden or gone by the time the card shows cannot say it.
        root.addEventListener('focusin', e => this.note(e.target), { signal });
        // A press focuses what it hits, after pointerdown: that does not count until a key is used.
        root.addEventListener('pointerdown', () => Object.assign(this, { pressed: true, place: null }), { signal });
        root.addEventListener('keydown', e => {
            this.pressed = false;
            this.note(e.target);
        }, { signal, capture: true });
    }

    note(target) {
        this.last = target;
        this.place = this.pressed ? null : ['card', 'list', 'float'].find((_, i) => target.closest(['.gym-map-sheet', '.gym-list-page', '.gym-map-float'][i])) ?? null;
    }

    /* shows: whether the card stands there now. section: the one it showed or shows. */
    follow(shows, section) {
        if (this.shown === shows) {
            return;
        }
        this.shown = shows;
        if (!this.beside()) {
            return;
        }
        if (shows) {
            this.from = this.place === 'list' || this.place === 'float' ? this.last : null;
            if (this.place === 'list') {
                this.root.querySelector('.gym-map-close')?.focus({ preventScroll: true });
            }
        } else if (this.place === 'card') {
            const back = this.from?.isConnected ? this.from : this.root.querySelector(`.gym-list [data-section="${section}"]`);
            back?.focus();
            if (!back || document.activeElement !== back) {
                // The info shows in the list's place.
                this.root.querySelector('.carousel-beside [aria-current]')?.focus();
            }
        }
    }
}
