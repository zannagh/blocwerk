/* Side by side the map's card stands in the place of the list, and hides it. The focus goes with what a key opened: from the
   list to the card's way back, and from there to where it came from. */
export class CardFocus {
    constructor(root, beside, signal) {
        Object.assign(this, { root, beside, shown: false, from: null, last: null, place: null });
        // Where the focus was is noted while it is there: what is hidden or gone by the time the card shows cannot say it.
        root.addEventListener('focusin', e => {
            this.last = e.target;
            this.place = e.target.closest('.gym-map-sheet') ? 'card' : e.target.closest('.gym-list-page') ? 'list' : null;
        }, { signal });
        root.addEventListener('pointerdown', () => { this.place = null; }, { signal });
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
            this.from = this.place === 'list' ? this.last : null;
            if (this.from) {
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
