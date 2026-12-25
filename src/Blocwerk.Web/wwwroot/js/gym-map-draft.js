/*
 * The draft of a gym's map as it is edited: the document, what is shown and chosen, the unfinished drawing and one method
 * for each thing that can be done. No DOM. A method answers { said }, { asks } or { refused }, or {} for nothing to tell.
 * The limits are the server's (GymMapRules.cs), with its sentences.
 */
import { fromServer } from './gym-map-form.js';
import { crosses, shapeFault } from './gym-map-snap.js';
import { many, Naming, SECTIONS_FULL } from './gym-map-naming.js';

export { fromServer, toServer } from './gym-map-form.js';
export { many } from './gym-map-naming.js';

const MOST = { points: 200, floors: 20, lines: 100, total: 3000 };
const MAP_FULL = 'The map can have at most 3000 points.';
const SHAPE_FULL = 'A shape can have at most 200 points.';
const FLOORS_FULL = 'A map needs at least one floor and at most 20.';

export const nice = p => p.map(n => Math.round(n * 100) / 100);

export class Draft extends Naming {
    /* document: the server's; sections: all open ones of the gym, { id, name, boulders }. */
    constructor(document, { sections = [], changed = () => {} } = {}) {
        super(fromServer(document), changed);
        Object.assign(this, { tool: 'move', floorId: null, picked: null, point: null });
        this.setSections(sections);
    }

    setSections(sections) { this.open = new Map(sections.map(s => [s.id, s])); }

    get floor() { return this.document.floors.find(f => f.id === this.floorId) ?? this.document.floors[0]; }

    get sections() { return this.document.floors.flatMap(f => f.sections); }

    /* The points of all shapes, as the server counts them. */
    get pointCount() {
        return this.document.floors
            .flatMap(f => [f.outline, ...f.walls.map(w => w.points), ...f.sections.map(s => s.points)])
            .reduce((sum, points) => sum + (points?.length ?? 0), 0);
    }

    nameOf(section) { return section.name ?? this.open.get(section.id)?.name ?? ''; }

    boulders(id) { return this.open.get(id)?.boulders ?? 0; }

    /* The open sections that are drawn nowhere. */
    offMap() {
        return this.everySection().filter(s => !s.points)
            .map(s => ({ id: s.id, name: this.nameOf(s), boulders: this.boulders(s.id) }));
    }

    /* With the outline tool the outline is what is chosen. */
    get chosen() {
        if (this.tool === 'outline') {
            return this.floor.outline ? { kind: 'outline' } : null;
        }
        return this.shapeOf(this.picked) ? this.picked : null;
    }

    /* What is chosen: { points, closed, name }, or { label, name }. */
    get shape() { return this.shapeOf(this.chosen); }

    shapeOf(chosen) {
        const floor = this.floor;
        if (!chosen) {
            return null;
        }
        if (chosen.kind === 'outline') {
            return floor.outline && { points: floor.outline, closed: true, name: 'Outline' };
        }
        const found = floor[`${chosen.kind}s`].find(q => q.id === chosen.id);
        if (chosen.kind === 'label') {
            return found ? { label: found, name: found.text } : null;
        }
        const name = chosen.kind === 'wall' ? 'Wall line' : found && this.nameOf(found);
        return found?.points ? { points: found.points, closed: chosen.kind === 'section', name } : null;
    }

    get drawsNow() { return this.tool === 'section' || this.tool === 'wall' || (this.tool === 'outline' && !this.floor.outline); }

    clamp([x, y]) {
        const { width, height } = this.floor;
        return [Math.max(0, Math.min(width, x)), Math.max(0, Math.min(height, y))];
    }

    letGo() {
        Object.assign(this, { drawing: null, picked: null, point: null });
        return {};
    }

    setTool(tool) {
        const lost = !!this.drawing?.points.length && tool !== this.tool;
        if (tool !== this.tool) {
            this.drawing = null;
        }
        Object.assign(this, { tool, point: null, picked: tool === 'move' ? this.picked : null });
        return lost ? { said: 'The unfinished drawing is gone' } : {};
    }

    showFloor(id) {
        this.floorId = id;
        return this.letGo();
    }

    pick(kind, id) {
        this.letGo();
        Object.assign(this, { tool: 'move', picked: { kind, id } });
        return {};
    }

    /* A tap while drawing, as snapTo gives it: the first point again closes the shape. */
    addPoint({ p, kind }) {
        if (kind === 'start') {
            return this.finish();
        }
        const points = this.drawing?.points ?? [];
        const at = this.clamp(p);
        if (points.length && String(points.at(-1)) === String(at)) {
            return {};
        }
        if (this.tool === 'wall' && !points.length && this.floor.walls.length >= MOST.lines) {
            return { refused: 'A floor can have at most 100 wall lines.' };
        }
        if (points.length >= MOST.points) {
            return { refused: SHAPE_FULL };
        }
        if (this.pointCount + points.length >= MOST.total) {
            return { refused: MAP_FULL };
        }
        if (points.some(q => String(q) === String(at))) {
            return { refused: shapeFault([at, at], false) };
        }
        if (crosses([...points, at], false)) {
            return { refused: 'That line would cross another one' };
        }
        this.drawing = { points: [...points, at], gone: [] };
        return {};
    }

    finish() {
        const points = this.drawing?.points;
        const wall = this.tool === 'wall';
        if (!points || points.length < (wall ? 2 : 3)) {
            return {};
        }
        if (!wall && crosses(points, true)) {
            return { refused: 'The last line would cross another one' };
        }
        const fault = shapeFault(points, !wall);
        if (fault) {
            return { refused: fault };
        }
        if (this.tool === 'section') {
            return { asks: 'name', of: 'section', points, offMap: this.offMap() };
        }
        this.drawing = null;
        return wall
            ? this.commit('Wall line drawn', () => this.floor.walls.push({ id: crypto.randomUUID(), points }))
            : this.commit('Outline drawn', () => { this.floor.outline = points; });
    }

    askLabel(at) {
        return this.floor.labels.length >= MOST.lines
            ? { refused: 'A floor can have at most 100 labels.' }
            : { asks: 'name', of: 'label', at: this.clamp(at) };
    }

    rename() {
        const { kind, id } = this.chosen;
        return { asks: 'name', of: kind, id, value: this.shape.name };
    }

    addFloor() {
        return this.document.floors.length >= MOST.floors ? { refused: FLOORS_FULL } : { asks: 'name', of: 'floor' };
    }

    renameFloor(id) {
        return { asks: 'name', of: 'floor', id, value: this.document.floors.find(f => f.id === id).name };
    }

    /* A section that was off the map gets the shape that was just drawn, on the floor shown. */
    place(id, points) {
        if (this.sectionsFull(id)) {
            return { refused: SECTIONS_FULL };
        }
        this.drawing = null;
        const section = this.sections.find(s => s.id === id) ?? { id, name: null };
        return this.commit(`${this.nameOf(section)} is on the map`, () => {
            for (const floor of this.document.floors) {
                floor.sections = floor.sections.filter(s => s.id !== id);
            }
            this.floor.sections.push({ ...section, points });
        });
    }

    takeOffMap(id) {
        const section = this.sections.find(s => s.id === id);
        this.letGo();
        return this.commit(`${this.nameOf(section)} taken off the map`, () => { section.points = null; });
    }

    /* Deletes what is chosen; a section with boulders asks first. */
    remove() {
        const chosen = this.chosen;
        if (!chosen) {
            return {};
        }
        if (chosen.kind === 'outline') {
            return this.redrawOutline();
        }
        if (chosen.kind === 'section' && this.boulders(chosen.id)) {
            return { asks: 'delete', id: chosen.id, name: this.shape.name, boulders: this.boulders(chosen.id) };
        }
        // A section the gym has stays one of it: only its shape goes.
        if (chosen.kind === 'section' && this.open.has(chosen.id)) {
            return this.takeOffMap(chosen.id);
        }
        const name = this.shape.name;
        const list = `${chosen.kind}s`;
        this.letGo();
        return this.commit(`${name} deleted`, () => { this.floor[list] = this.floor[list].filter(q => q.id !== chosen.id); });
    }

    redrawOutline() { return this.commit('Outline taken away', () => { this.floor.outline = null; }); }

    /* A new point after point `index - 1` of what is chosen. */
    insertPoint(index, p) {
        const { points } = this.shape;
        const at = this.clamp(p);
        const refused = points.length >= MOST.points ? SHAPE_FULL : this.pointCount >= MOST.total ? MAP_FULL
            : points.some(q => String(q) === String(at)) ? shapeFault([at, at], false) : null;
        if (refused) {
            return { refused };
        }
        this.point = index;
        return this.commit('Point added', () => points.splice(index, 0, at));
    }

    removePoint() {
        const { points, closed } = this.shape ?? {};
        const index = this.point;
        if (index === null || !points || points.length <= (closed ? 3 : 2)) {
            return {};
        }
        const left = points.filter((_, i) => i !== index);
        const refused = crosses(left, closed) ? 'Without it the lines would cross' : shapeFault(left, closed);
        if (refused) {
            return { refused };
        }
        this.point = null;
        return this.commit('Point removed', () => points.splice(index, 1));
    }

    moveFloorUp(id) {
        const floors = this.document.floors;
        const at = floors.findIndex(f => f.id === id);
        return at > 0 ? this.commit('Order changed', () => floors.splice(at - 1, 0, ...floors.splice(at, 1))) : {};
    }

    removeFloor(id) {
        const floor = this.document.floors.find(f => f.id === id);
        if (this.document.floors.length < 2) {
            return { refused: FLOORS_FULL };
        }
        // Those taken off the map go with the floor: offMap() lists them anyway.
        const drawn = floor.sections.filter(s => s.points).length;
        if (drawn) {
            return { refused: `Delete or move its ${many(drawn, 'section')} first` };
        }
        this.letGo();
        return this.commit(`${floor.name} deleted`, () => { this.document.floors = this.document.floors.filter(f => f !== floor); });
    }

    /* Puts another of the server's documents in place of the draft, as one step. */
    replace(document, text) {
        this.letGo();
        return this.commit(text, () => { this.document = fromServer(document); });
    }

    /* The floor shown as drawFloor takes it. */
    drawn() {
        const floor = this.floor;
        return {
            ...floor,
            walls: floor.walls.map(w => w.points),
            sections: floor.sections.filter(s => s.points).map(s => ({
                id: s.id, name: this.nameOf(s), points: s.points, age: 'month', lines: [[many(this.boulders(s.id), 'boulder')]],
            })),
        };
    }
}
