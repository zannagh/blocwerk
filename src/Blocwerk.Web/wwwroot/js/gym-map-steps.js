/*
 * Undo and redo of a map's draft: a step is the whole document before it, with a text. A drawing that is not finished
 * goes back and forth point by point. `changed` is called after each change of the document, and of nothing else.
 */
const MOST = 100;

export class Steps {
    constructor(document, changed) {
        Object.assign(this, { document, changed, undos: [], redos: [], before: null, drawing: null });
    }

    get canUndo() { return !!(this.undos.length || this.drawing?.points.length); }

    get canRedo() { return !!(this.drawing ? this.drawing.gone.length : this.redos.length); }

    /* The document without what a drag has moved so far. */
    get stored() { return this.before ? JSON.parse(this.before) : this.document; }

    /* Not while a drag is on: it would be lost in the step, and the step after it. */
    commit(text, change) {
        if (this.before) {
            return {};
        }
        const was = JSON.stringify(this.document);
        change();
        return this.step(text, was);
    }

    /* A drag changes the document as it goes, and ends in keep or revert. */
    begin() { this.before = JSON.stringify(this.document); }

    keep(text) {
        const was = this.before;
        this.before = null;
        return was ? this.step(text, was) : {};
    }

    revert() {
        if (this.before) {
            this.document = JSON.parse(this.before);
            this.before = null;
        }
    }

    step(text, was) {
        if (JSON.stringify(this.document) === was) {
            return {};
        }
        this.undos = [...this.undos, [text, was]].slice(-MOST);
        this.redos = [];
        this.changed();
        return { said: text };
    }

    undo() { return this.travel(true); }

    redo() { return this.travel(false); }

    travel(back) {
        if (this.before) {
            return {};
        }
        const drawing = this.drawing;
        if (drawing && (back ? drawing.points : drawing.gone).length) {
            const [from, to] = back ? [drawing.points, drawing.gone] : [drawing.gone, drawing.points];
            to.push(from.pop());
            return {};
        }
        if (drawing && !back) {
            return {};
        }
        this.drawing = null;
        const [from, to] = back ? [this.undos, this.redos] : [this.redos, this.undos];
        const step = from.pop();
        if (!step) {
            return {};
        }
        to.push([step[0], JSON.stringify(this.document)]);
        this.document = JSON.parse(step[1]);
        this.point = null;
        this.changed();
        return { said: `${back ? 'Undone' : 'Again'}: ${step[0]}` };
    }
}
