/*
 * The zoom and pan of a gym's map, kept in the history entry of the page, so Back from a boulder's page shows the map as it was
 * left (as the open section already is, from the address). A link that leads here anew makes a new entry, which has none.
 */
const KEY = 'bwGymView';
const REST = 250; // ms without a change before it is written

export function keptView(floor, section) {
    const k = history.state?.[KEY];
    return k && k.floor === floor && (k.section ?? null) === (section ?? null) ? k : null;
}

/* Writes the view for this floor and section; `at` is the floor's point in the middle of the free part of the canvas. */
export function keepView(floor, section, view, [top, right, bottom, left]) {
    const at = view.toW([(left + view.w - right) / 2, (top + view.h - bottom) / 2]);
    const next = { floor, section: section ?? null, s: view.s, at };
    const now = history.state?.[KEY];
    if (now && now.floor === floor && now.section === next.section && Math.abs(now.s - next.s) < 1e-6
        && Math.abs(now.at[0] - at[0]) < 1e-6 && Math.abs(now.at[1] - at[1]) < 1e-6) {
        return;
    }
    history.replaceState(Object.assign({}, history.state, { [KEY]: next }), '');
}

/* Puts the view as it was kept; returns where it rests, to tell later whether the reader has moved it since. */
export function applyView(view, kept, [top, right, bottom, left]) {
    view.stop();
    view.s = Math.max(view.least ?? Math.min(4, view.home?.s ?? 4), Math.min(view.most ?? 90, kept.s));
    view.x = (left + view.w - right) / 2 - kept.at[0] * view.s;
    view.y = (top + view.h - bottom) / 2 - kept.at[1] * view.s;
    view.hold();
    return { s: view.s, x: view.x, y: view.y };
}

/* Notes a change of the view; written once it has rested. */
export class Keeper {
    constructor(write) {
        this.write = write;
    }

    note() {
        clearTimeout(this.timer);
        this.timer = setTimeout(() => this.flush(), REST);
    }

    flush() {
        clearTimeout(this.timer);
        this.write();
    }
}
