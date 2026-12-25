/* The builder's bars and where its cards go: the top bar, the row above the tools, the tools, the side or the dock. */
import { many } from './gym-map-draft.js';
import { CARDS } from './gym-map-build-cards.js';
import { PUBLISH_CARDS } from './gym-map-publish-cards.js';
import { button, el, fill, icon, iconButton } from './gym-map-build-dom.js';

const TOOLS = [['move', 'Move'], ['outline', 'Outline'], ['wall', 'Wall'], ['section', 'Section'], ['label', 'Label']];
const TAPS = { wall: 'Tap along the wall.', outline: 'Tap the corners of the floor.', section: 'Tap the corners of the section.' };
/* What the bar shows, and what more a screen reader and the title say. */
const STATES = { saved: ['Saved'], saving: ['Saving'], retry: ['Not saved', ', trying again'], stale: ['Not saved'], refused: ['Not saved'] };

/* These ask something: they also keep keys and taps off the map beside them. */
const QUESTIONS = ['name', 'delete', 'publish', 'discard', 'stale', 'leave'];
const ALL_CARDS = { ...CARDS, ...PUBLISH_CARDS };

export const WIDE = '(min-width: 900px), (orientation: landscape) and (min-width: 640px) and (max-height: 520px)';

export class BuildUi {
    /* build, saver, pub and trace are set once they are made. */
    constructor(root, draft, media) {
        const part = name => root.querySelector(`[data-part="${name}"]`);
        const parts = Object.fromEntries(['top', 'ctx', 'bar', 'rail', 'side', 'dock', 'toast', 'state'].map(n => [n, part(n)]));
        Object.assign(this, { root, draft, media, parts, sheet: null, build: null, saver: null, pub: null, trace: null, theirs: null, timer: 0 });
        media.addEventListener('change', () => this.render());
    }

    get wide() { return this.media.matches; }

    /* The map is not to be touched: it is being published, or a picture begins it on the server. */
    get locked() { return !!this.pub?.busy || !!this.trace?.begins; }

    /* A card that stays until it is answered. */
    get held() { return this.sheet?.is === 'stale' || this.sheet?.is === 'leave'; }

    get covered() { return this.locked || (!!this.sheet && (!this.wide || QUESTIONS.includes(this.sheet.is))); }

    /* After a call of the draft that was not made by the canvas. */
    act(answer) { this.build.after(answer); }

    open(sheet) {
        if (this.held && sheet.is !== 'leave') {
            return;
        }
        this.sheet = sheet;
        this.render();
        const input = sheet.node?.querySelector('input');
        input?.focus({ preventScroll: true });
        input?.select();
    }

    shut(answer) {
        if (!this.held) {
            this.sheet = null;
        }
        this.act(answer);
    }

    /* Escape and a tap on the map: true when there was a card. */
    escape() {
        if (this.locked) {
            return true;
        }
        if (!this.sheet) {
            return false;
        }
        if (this.sheet.is === 'leave') {
            this.sheet.answer(false);
        } else {
            this.shut();
        }
        return true;
    }

    answered(answer) {
        if (answer.asks) {
            this.open({ is: answer.asks, q: answer });
        } else {
            this.say(answer.said ?? answer.refused);
        }
    }

    say(text) {
        const toast = this.parts.toast;
        clearTimeout(this.timer);
        toast.textContent = text;
        toast.classList.add('on');
        this.timer = setTimeout(() => toast.classList.remove('on'), Math.max(2600, text.length * 60));
    }

    saveName(question, text) {
        const answer = this.draft.saveName(question, text);
        if (answer.refused) {
            this.say(answer.refused);
        } else {
            this.shut(answer);
        }
    }

    /* The saver's state: in the bar, spoken once; a card for what needs an answer. */
    saved(state, answer) {
        const [shown, more = ''] = STATES[state];
        this.parts.state.replaceChildren(shown, el('span', { class: 'visually-hidden' }, more));
        this.parts.state.title = shown + more;
        this.parts.state.dataset.state = state;
        if (state === 'stale') {
            if (this.sheet?.is === 'leave') {
                this.sheet.answer(false);
            }
            this.sheet = null;
            this.open({ is: 'stale', other: answer });
        } else if (state === 'refused') {
            this.open({ is: 'refused', text: answer.refused });
        }
    }

    async showTheirs() {
        let theirs;
        try {
            theirs = await this.theirs();
        } catch {
            this.say('Their map could not be fetched. Try again.');
            return;
        }
        this.draft.revert();
        this.draft.setSections(theirs.sections);
        this.pub.take(theirs);
        this.sheet = null;
        this.act(this.draft.replace(theirs.document, 'Their map shown'));
        this.saver.adopt(theirs.revision);
    }

    keepMine() {
        this.sheet = null;
        this.saver.keepMine();
        this.render();
    }

    /* For leave-guard.js: what is unsaved is saved first; if it can't be, the card asks. */
    async mayLeave(limit = 5000) {
        const tooLong = new Promise(done => setTimeout(done, limit, false));
        if (await Promise.race([this.saver.flush(), tooLong])) {
            return true;
        }
        const before = this.sheet;
        return new Promise(done => this.open({
            is: 'leave',
            answer: leave => {
                this.sheet = before;
                this.render();
                done(leave);
            },
        }));
    }

    render() {
        this.top();
        this.hint();
        this.tools();
        this.cards();
        this.build.view.paint();
    }

    top() {
        const { draft } = this;
        fill(this.parts.top,
            button('floor', { class: 'gb-b gb-title', disabled: this.locked, 'aria-label': `Floor: ${draft.floor.name}`, tap: () => this.open({ is: 'floors' }) },
                el('span', {}, draft.floor.name), icon('down', 16)),
            el('span', { class: 'gb-space' }),
            iconButton('undo', 'undo', 'Undo', { disabled: !draft.canUndo || this.locked, tap: () => this.act(draft.undo()) }),
            iconButton('redo', 'redo', 'Redo', { disabled: !draft.canRedo || this.locked, tap: () => this.act(draft.redo()) }),
            iconButton('menu', 'dots', 'More', { disabled: this.locked, tap: () => this.open({ is: 'menu' }) }),
            this.pub.button());
    }

    /* The row above the tools; it has one height, so the map never moves. */
    hint() {
        const { draft } = this;
        const words = text => el('span', { class: 'gb-hint' }, text);
        const act = (key, label, answer, props) => button(key, { class: 'gb-b gb-line', tap: () => this.act(answer()), ...props }, label);
        const space = () => el('span', { class: 'gb-space' });
        const set = draft.drawing?.points.length ?? 0;
        const shape = draft.shape;
        let row;
        if (this.locked) {
            row = [words(this.pub.waiting ? 'No answer yet. Waiting to hear whether it was published.' : this.pub.busy ? 'Publishing' : 'Loading')];
        } else if (draft.drawsNow && !set) {
            row = [words(`${TAPS[draft.tool]} Two fingers move the map.`)];
        } else if (draft.drawsNow) {
            const least = draft.tool === 'wall' ? 2 : 3;
            const text = set < least ? `${many(set, 'point')} set` : draft.tool === 'wall' ? `${set} points` : 'Tap the first point to close it';
            row = [words(text), space(), act('drop', 'Cancel', () => draft.letGo()),
                act('done', 'Done', () => draft.finish(), { class: 'gb-b gb-main', disabled: set < least })];
        } else if (draft.tool === 'label') {
            row = [words('Tap where the word stands.')];
        } else if (draft.point !== null && shape?.points) {
            const least = shape.closed ? 3 : 2;
            row = [words(`Point ${draft.point + 1} of ${shape.points.length}`), space(),
                act('unpoint', 'Remove point', () => draft.removePoint(), { class: 'gb-b gb-line gb-danger', disabled: shape.points.length <= least })];
        } else if (draft.tool === 'outline') {
            row = [words('Drag a point, tap a line to add one.'), space(), act('again', 'Draw again', () => draft.redrawOutline())];
        } else if (shape) {
            row = [el('b', { class: 'gb-which' }, shape.name), space(),
                draft.chosen.kind !== 'wall' && act('rename', 'Rename', () => draft.rename()),
                act('remove', 'Delete', () => draft.remove(), { class: 'gb-b gb-line gb-danger' })];
        } else {
            row = [words('Tap something to change it.')];
        }
        fill(this.parts.ctx, ...row);
    }

    tools() {
        const { draft } = this;
        const tools = () => TOOLS.map(([tool, label], i) => button(tool, {
            class: 'gb-tool', disabled: this.locked, 'aria-pressed': String(draft.tool === tool), title: `${label} (${i + 1})`, tap: () => {
                if (!this.held) {
                    this.sheet = null;
                }
                this.act(draft.setTool(tool));
            },
        }, icon(tool, 24), label));
        fill(this.parts.bar, ...tools());
        fill(this.parts.rail, ...tools());
    }

    cards() {
        const { side, dock } = this.parts;
        const sheet = this.sheet;
        const host = this.wide ? side : dock;
        fill(this.wide ? dock : side);
        dock.classList.toggle('high', sheet?.is === 'name');
        // Made once: what is typed stays, and the versions' pictures.
        if (sheet?.is === 'name' || sheet?.rows) {
            sheet.node ??= el('div', { class: 'gb-card' }, ...ALL_CARDS[sheet.is](this, sheet).filter(Boolean));
            if (sheet.node.parentNode !== host) {
                host.replaceChildren(sheet.node);
            }
        } else if (sheet || this.wide) {
            const content = ALL_CARDS[sheet?.is ?? 'items'](this, sheet);
            fill(host, el('div', { class: 'gb-card' }, ...content.filter(Boolean)));
        } else {
            fill(host);
        }
    }
}
