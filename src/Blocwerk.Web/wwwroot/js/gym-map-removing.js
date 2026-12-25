/*
 * The part of a draft that takes things away or puts another map in its place. A section of the gym that is deleted is
 * listed in `removed` until publishing closes it; its boulders go to `moveTo`, or without one to the archive.
 */
import { fromServer } from './gym-map-form.js';
import { Naming } from './gym-map-naming.js';

/* The server's sentence (GymMapRules.cs). */
export const TARGET_TAKEN = 'Boulders can\'t move to a section that is removed as well.';

export class Removing extends Naming {
    /* Whether boulders of a removed section are to go to this one. */
    targeted(id) { return this.document.removed.some(r => r.moveTo === id); }

    /* Where a section's boulders can go: every other one, on the map or not. */
    targets(id) {
        return this.everySection().filter(s => s.id !== id).map(s => ({
            id: s.id,
            name: this.nameOf(s),
            floor: (s.points && this.document.floors.find(f => f.sections.includes(s))?.name) || 'Not on the map',
        }));
    }

    takeOffMap(id) {
        const section = this.sections.find(s => s.id === id);
        this.letGo();
        return this.commit(`${this.nameOf(section)} taken off the map`, () => { section.points = null; });
    }

    /* Deletes a section of the gym for good; nothing happens to it before publishing. */
    removeSection(id, moveTo = null) {
        const name = this.nameOf(this.everySection().find(s => s.id === id));
        this.letGo();
        return this.commit(`${name} deleted`, () => {
            for (const floor of this.document.floors) {
                floor.sections = floor.sections.filter(s => s.id !== id);
            }
            this.document.removed.push({ sectionId: id, moveTo });
        });
    }

    /* Puts another of the server's documents in place of the draft, as one step. */
    replace(document, text) {
        this.letGo();
        const next = fromServer(document);
        // A name that is the section's own of now is none of the draft's.
        for (const section of next.floors.flatMap(f => f.sections)) {
            section.name = this.open.get(section.id)?.name === section.name ? null : section.name;
        }
        return this.commit(text, () => { this.document = next; });
    }

    /* The server's draft anew, as after publishing: nothing is left to undo. */
    load(document) {
        this.letGo();
        Object.assign(this, { document: fromServer(document), undos: [], redos: [], before: null });
    }
}
