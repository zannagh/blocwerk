/* The part of a draft that takes a name: what is answered to { asks: 'name' }, with the server's limits and sentences. */
import { Steps } from './gym-map-steps.js';

const NAMES = {
    floor: [40, 'A floor needs a name of at most 40 characters.'],
    label: [40, 'A label needs a text of at most 40 characters.'],
    section: [64, 'A section needs a name of at most 64 characters.'],
};

export const SECTIONS_FULL = 'The map can have at most 200 sections.';

const same = (a, b) => a.toLowerCase() === b.toLowerCase();

export const many = (n, one) => `${n} ${n === 1 ? one : `${one}s`}`;

export const floorNamed = name => ({ id: crypto.randomUUID(), name, width: 26, height: 30, outline: null, walls: [], sections: [], labels: [], climbing: [], mats: [], stairs: [] });

export class Naming extends Steps {
    /* Whether the map has no room for another section; one that is in it already takes none. */
    sectionsFull(id) { return this.sections.length >= 200 && !this.sections.some(s => s.id === id); }

    /* The sections of the map and the open ones of the gym that are not in it, without those that are deleted. */
    everySection() {
        const gone = new Set(this.document.removed.map(r => r.sectionId));
        const all = new Map([...this.open.keys()].filter(id => !gone.has(id)).map(id => [id, { id, name: null, points: null }]));
        for (const section of this.sections) {
            all.set(section.id, section);
        }
        return [...all.values()];
    }

    /* `question` is what was answered. */
    saveName(question, text) {
        const name = text.trim();
        const [most, message] = NAMES[question.of];
        if (!name || name.length > most) {
            return { refused: message };
        }
        const save = { section: this.nameSection, label: this.nameLabel, floor: this.nameFloor }[question.of];
        return save.call(this, question, name);
    }

    nameSection({ id, points }, name) {
        if (this.everySection().some(s => s.id !== id && same(this.nameOf(s), name))) {
            return { refused: `There is a section “${name}” already` };
        }
        if (points) {
            if (this.sectionsFull()) {
                return { refused: SECTIONS_FULL };
            }
            this.drawing = null;
            return this.commit(`${name} added`, () => this.floor.sections.push({ id: crypto.randomUUID(), name, points }));
        }
        // Renamed back to the name of now, the draft holds no name.
        return this.commit(`Renamed to ${name}`, () => {
            this.floor.sections.find(s => s.id === id).name = this.open.get(id)?.name === name ? null : name;
        });
    }

    nameLabel({ id, at }, text) {
        const label = id && this.floor.labels.find(l => l.id === id);
        return this.commit(label ? 'Label changed' : 'Label added', () => {
            if (label) {
                label.text = text;
            } else {
                this.floor.labels.push({ id: crypto.randomUUID(), text, at });
            }
        });
    }

    nameFloor({ id }, name) {
        if (this.document.floors.some(f => f.id !== id && same(f.name, name))) {
            return { refused: 'Two floors can\'t have the same name.' };
        }
        if (id) {
            return this.commit('Floor renamed', () => { this.document.floors.find(f => f.id === id).name = name; });
        }
        const floor = floorNamed(name);
        this.letGo();
        this.tool = 'outline';
        this.floorId = floor.id;
        return this.commit(`${name} added`, () => this.document.floors.push(floor));
    }
}
