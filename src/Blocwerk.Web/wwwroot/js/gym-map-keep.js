/*
 * The zoom and pan of a gym's map, kept in the history entry of the page, so Back from a boulder's page shows the map as it was
 * left (as the open section already is, from the address). A link that leads here anew makes a new entry, which has none.
 */
const KEY = 'bwGymView';
const REST = 250; // ms without a change before it is written

/* The view kept in this entry for the floor. Not matched by section: the tap that leaves for a boulder opens its section,
   and Back shows that section with the zoom and pan the reader left. */
export function keptView(floor) {
    const k = history.state?.[KEY];
    return k && k.floor === floor ? k : null;
}

const near = (a, b) => Math.abs(a - b) < 1e-6;

/* Whether the view is where fit() put it: the whole floor (or the open section) as it comes, nothing to keep. */
export function fitted(view) {
    const h = view.home;
    return !!h && near(view.s, h.s) && Math.abs(view.x - h.x) < 0.5 && Math.abs(view.y - h.y) < 0.5;
}

/* The view as it is kept: the scale, and the floor's point at the middle of the canvas. */
export const snapshot = view => ({ s: view.s, at: view.toW([view.w / 2, view.h / 2]) });

/* Writes the view for this floor and section; `at` is the floor's point at the middle of the canvas (not of what the sheet
   leaves free, which changes with the sheet). A view that is the fitted one is not kept, and clears what was kept; unless it is
   `passing`: fitted to a tapped boulder's section, which the address does not name. */
export function keepView(floor, section, view, passing = false) {
    const now = history.state?.[KEY];
    if (!passing && fitted(view)) {
        if (now) {
            const { [KEY]: gone, ...rest } = history.state;
            history.replaceState(rest, '');
        }
        return;
    }
    const { s, at } = snapshot(view);
    const next = { floor, section: section ?? null, s, at };
    if (now && now.floor === floor && now.section === next.section && near(now.s, next.s) && near(now.at[0], at[0]) && near(now.at[1], at[1])) {
        return;
    }
    history.replaceState(Object.assign({}, history.state, { [KEY]: next }), '');
}

/* Puts the view as it was kept; returns where it rests, to tell later whether the reader has moved it since. */
export function applyView(view, kept) {
    view.stop();
    view.s = Math.max(view.least ?? Math.min(4, view.home?.s ?? 4), Math.min(view.most ?? 90, kept.s));
    view.x = view.w / 2 - kept.at[0] * view.s;
    view.y = view.h / 2 - kept.at[1] * view.s;
    view.hold();
    return { s: view.s, x: view.x, y: view.y };
}

/* Notes a change of the view; written once it has rested. */
export class Keeper {
    constructor(write) {
        this.write = write;
    }

    note() {
        if (performance.now() < (this.until ?? 0)) {
            return;
        }
        clearTimeout(this.timer);
        this.timer = setTimeout(() => this.flush(), REST);
    }

    flush() {
        clearTimeout(this.timer);
        this.write();
    }

    /* A tap that leaves for a boulder: this page is done, and what it still draws (the section it opens, the way back's
       address) is not the view to keep, nor to be written into an entry that comes back to the map as a new page. */
    stop() {
        clearTimeout(this.timer);
        this.until = Infinity; // until the navigation settles: resume() on a failed or cancelled one
    }

    resume() {
        this.until = 0;
    }

    /* The page is left: what has not rested yet is not written, for the entry it would land in is no longer this one's. */
    cancel() {
        clearTimeout(this.timer);
    }
}
