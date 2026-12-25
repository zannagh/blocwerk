/*
 * What the builder asks the server for beyond saving: publishing, going back and the discarding of a draft. The cards are
 * in gym-map-publish-cards.js; ui has draft, build, saver and the sheet.
 */
import { many } from './gym-map-draft.js';
import { button } from './gym-map-build-dom.js';

const AWAY = 'The server could not be reached. Try again.';

/* What to know before going back to a version: its sections that were deleted or closed since; null when there are none. */
export function goneSince(names) {
    if (!names?.length) {
        return null;
    }
    const some = names.length > 3 ? [...names.slice(0, 2), `${names.length - 2} more sections`] : names;
    const list = some.length > 1 ? `${some.slice(0, -1).join(', ')} and ${some.at(-1)}` : some[0];
    return names.length > 1 ? `${list} were removed since and do not come back.` : `${list} was removed since and does not come back.`;
}

/* How long an answer may take; without one a call counts as failed, as when the connection broke after it was sent. */
const LIMITS = { Publish: 30000, PutPicture: 180000 };
const LIMIT = 15000;
const ASK_AGAIN = 3000;

const pause = wait => new Promise(done => { setTimeout(done, wait); });

export class Publishing {
    /* loaded: what the page handed over (GymMapLoaded). */
    constructor(ui, dotnet, loaded) {
        Object.assign(this, { ui, dotnet, busy: false, waiting: false, closed: false });
        this.take(loaded);
    }

    take({ changes, publishedNumber }) {
        this.changes = changes;
        this.published = publishedNumber;
    }

    /* A call made while the connection is down is not answered: that is known at once. */
    async call(name, ...args) {
        if (globalThis.blocwerkConnection?.isUp() === false) {
            throw new Error('offline');
        }
        let late;
        const tooLate = new Promise((_, fail) => { late = setTimeout(() => fail(new Error('no answer')), LIMITS[name] ?? LIMIT); });
        try {
            return await Promise.race([this.dotnet.invokeMethodAsync(name, ...args), tooLate]);
        } finally {
            clearTimeout(late);
        }
    }

    /* A save was stored, and this is what publishing would change now. */
    stored(changes) {
        this.changes = changes;
        this.ui.top();
        if (this.ui.sheet?.is === 'publish') {
            this.ui.cards();
        }
    }

    button() {
        const count = this.changes.length;
        const off = this.published ? 'Published' : 'Publish';
        return button('publish', {
            class: 'gb-b gb-main gb-publish', disabled: !count || this.ui.locked, tap: () => this.open(),
        }, count ? `Publish ${count}` : off);
    }

    get label() { return `Publish ${many(this.changes.length, 'change')}`; }

    /* What the card lists is asked for anew: something may be unsaved, or a boulder was added to a section that goes. */
    async open() {
        const { ui } = this;
        const sheet = { is: 'publish', asking: true };
        ui.open(sheet);
        try {
            if (await ui.saver.flush()) {
                this.changes = await this.call('Changes');
            } else {
                sheet.refused = 'Your last changes are not saved yet. Try again.';
            }
        } catch {
            sheet.refused = AWAY;
        }
        sheet.asking = false;
        ui.render();
    }

    /* While it runs the map is not to be touched: what it publishes is what is stored, and what the card lists. */
    async publish() {
        const { ui } = this;
        const sheet = ui.sheet;
        const listed = JSON.stringify(this.changes);
        this.busy = true;
        sheet.refused = null;
        ui.render();
        try {
            if (!await ui.saver.flush()) {
                if (ui.saver.state === 'retry') {
                    ui.say(AWAY);
                }
            } else if (JSON.stringify(this.changes) !== listed) {
                sheet.refused = 'Something changed in between. Look at the list again.';
            } else {
                await this.send(sheet);
            }
        } finally {
            Object.assign(this, { busy: false, waiting: false });
            ui.render();
        }
    }

    async send(sheet) {
        const { ui } = this;
        const answer = await this.call('Publish', ui.saver.revision).catch(() => null);
        if (answer?.refused) {
            sheet.refused = answer.refused;
            return;
        }
        if (answer && !answer.stored) {
            ui.saver.behind(answer);
            return;
        }
        // Also without an answer it may have arrived, and new sections have other ids then: nothing goes on until that is known.
        const latest = await this.latest(!answer);
        if (!latest) {
            return;
        }
        if (!answer && (latest.publishedNumber === this.published || latest.changes.length)) {
            ui.say('It was not published. Try again.');
            return;
        }
        ui.sheet = null;
        this.adopt(latest);
        ui.say('Published. Climbers see it now.');
    }

    /* What the server has now, asked for until it answers; null when the page is left. unsure: a publish had no answer. */
    async latest(unsure) {
        while (!this.closed) {
            try {
                return await this.call('Latest');
            } catch {
                this.waiting = unsure;
                this.ui.render();
                await pause(ASK_AGAIN);
            }
        }
        return null;
    }

    /* The server's draft in place of this one: sections that were new have their own ids now. */
    adopt(loaded) {
        const { draft, saver, build } = this.ui;
        draft.setSections(loaded.sections);
        draft.load(loaded.document);
        saver.adopt(loaded.revision);
        this.take(loaded);
        build.after();
    }

    dispose() { this.closed = true; }

    /* Puts a map in the draft's place, as one step that is saved like any other. */
    put(map, text) {
        this.ui.sheet = null;
        this.ui.act(this.ui.draft.replace(map, text));
    }

    /* What a map begins with, on the first floor there is: its picture stays with it. */
    empty() {
        const { id } = this.ui.draft.document.floors[0];
        return { floors: [{ id, name: 'Ground floor', width: 20, height: 20, walls: [], sections: [], labels: [] }] };
    }

    async discard() {
        try {
            const map = this.published ? (await this.call('Version', this.published))?.document : this.empty();
            if (map) {
                this.put(map, 'Changes discarded');
                return;
            }
        } catch {
            // Said below.
        }
        this.ui.say(AWAY);
    }

    /* The list of versions, into the card that asked for it. */
    async history(sheet) {
        try {
            sheet.rows = await this.call('Versions');
            sheet.maps = {};
        } catch {
            sheet.refused = AWAY;
        }
        if (this.ui.sheet === sheet) {
            this.ui.render();
        }
    }

    /* A version's map, read once: its picture and Go back ask for the same. */
    version(sheet, number) {
        sheet.maps[number] ??= this.call('Version', number).catch(() => {
            delete sheet.maps[number];
            return null;
        });
        return sheet.maps[number];
    }

    async goBack(sheet, number) {
        const old = await this.version(sheet, number);
        if (old) {
            this.put(old.document, `Back to version ${number}`);
            const gone = goneSince(old.gone);
            if (gone) {
                this.ui.say(`Back to version ${number}. ${gone}`);
            }
        } else {
            this.ui.say(AWAY);
        }
    }
}
