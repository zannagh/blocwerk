/*
 * What the builder asks the server for beyond saving: publishing, going back and the discarding of a draft. The cards are
 * in gym-map-publish-cards.js; ui has draft, build, saver and the sheet.
 */
import { many } from './gym-map-draft.js';
import { button } from './gym-map-build-dom.js';

const AWAY = 'The server could not be reached. Try again.';

export class Publishing {
    /* loaded: what the page handed over (GymMapLoaded). */
    constructor(ui, dotnet, loaded) {
        Object.assign(this, { ui, dotnet, busy: false });
        this.take(loaded);
    }

    take({ changes, publishedNumber }) {
        this.changes = changes;
        this.published = publishedNumber;
    }

    /* A call made while the connection is down is not answered: that is known at once. */
    call(name, ...args) {
        return globalThis.blocwerkConnection?.isUp() === false
            ? Promise.reject(new Error('offline'))
            : this.dotnet.invokeMethodAsync(name, ...args);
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
            class: 'gb-b gb-main gb-publish', disabled: !count || this.busy, tap: () => this.ui.open({ is: 'publish' }),
        }, count ? `Publish ${count}` : off);
    }

    get label() { return `Publish ${many(this.changes.length, 'change')}`; }

    /* While it runs the map is not to be touched: what it publishes is what is stored. */
    async publish() {
        const { ui } = this;
        const sheet = ui.sheet;
        this.busy = true;
        sheet.refused = null;
        ui.render();
        let done = false;
        try {
            if (!await ui.saver.flush()) {
                if (ui.saver.state === 'retry') {
                    ui.say(AWAY);
                }
                return;
            }
            const answer = await this.call('Publish', ui.saver.revision);
            if (answer.refused) {
                sheet.refused = answer.refused;
            } else if (!answer.stored) {
                ui.saver.behind(answer);
            } else {
                done = true;
                ui.sheet = null;
                await this.reload();
                ui.say('Published. Climbers see it now.');
            }
        } catch {
            ui.say(done ? 'Published. Reload the page to go on.' : AWAY);
        } finally {
            this.busy = false;
            ui.render();
        }
    }

    /* The sections that were new have their own ids now. */
    async reload() {
        const { draft, saver, build } = this.ui;
        const loaded = await this.call('Latest');
        draft.setSections(loaded.sections);
        draft.load(loaded.document);
        saver.adopt(loaded.revision);
        this.take(loaded);
        build.after();
    }

    /* Puts a map in the draft's place, as one step that is saved like any other. */
    put(map, text) {
        this.ui.sheet = null;
        this.ui.act(this.ui.draft.replace(map, text));
    }

    async discard() {
        try {
            const map = this.published ? await this.call('Version', this.published) : { floors: [] };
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
        const map = await this.version(sheet, number);
        if (map) {
            this.put(map, `Back to version ${number}`);
        } else {
            this.ui.say(AWAY);
        }
    }
}
