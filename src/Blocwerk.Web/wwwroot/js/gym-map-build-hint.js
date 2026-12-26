/* The row above the tools: what to do now, or what is chosen. It has one height, so the map never moves. */
import { many } from './gym-map-naming.js';
import { button, el, fill } from './gym-map-build-dom.js';

const TAPS = {
    wall: 'Tap along the wall.', outline: 'Tap the corners of the floor.', section: 'Tap the corners of the section.',
    climbing: 'Tap the corners of the climbing wall, from its back to its front edge.', mats: 'Tap the corners of the mats.',
};
const PLACES = { label: 'Tap where the word stands.', stairs: 'Tap where the stairs are.' };
const THICKNESS = [['thin', 'Thin', 'thin'], ['normal', 'Normal', null], ['thick', 'Thick', 'thick']];

const words = text => el('span', { class: 'gb-hint' }, text);
const space = () => el('span', { class: 'gb-space' });
const act = (ui, key, label, answer, props) => button(key, { class: 'gb-b gb-line', tap: () => ui.act(answer()), ...props }, label);

function drawing(ui) {
    const { draft } = ui;
    const set = draft.drawing?.points.length ?? 0;
    if (!set) {
        // The climbing wall's own words fill the row of a small phone on its side.
        return [words(draft.tool === 'climbing' ? TAPS.climbing : `${TAPS[draft.tool]} Two fingers move the map.`)];
    }
    const least = draft.tool === 'wall' ? 2 : 3;
    const text = set < least ? `${many(set, 'point')} set` : draft.tool === 'wall' ? `${set} points` : 'Tap the first point to close it';
    return [words(text), space(), act(ui, 'drop', 'Cancel', () => draft.letGo()),
        act(ui, 'done', 'Done', () => draft.finish(), { class: 'gb-b gb-main', disabled: set < least })];
}

function thickness(ui) {
    const { draft } = ui;
    const now = draft.floor.walls.find(w => w.id === draft.chosen.id)?.thickness ?? null;
    return el('span', { class: 'gb-seg', role: 'group', 'aria-label': 'Thickness' }, ...THICKNESS.map(([key, label, value]) =>
        act(ui, key, label, () => draft.setThickness(value), { class: 'gb-b', 'aria-pressed': String(now === value) })));
}

function chosen(ui, shape) {
    const { draft } = ui;
    const { kind } = draft.chosen;
    return [
        el('b', { class: kind === 'wall' ? 'gb-which gb-of-wall' : 'gb-which' }, shape.name),
        space(),
        kind === 'wall' && thickness(ui),
        (kind === 'section' || kind === 'label') && act(ui, 'rename', 'Rename', () => draft.rename()),
        act(ui, 'remove', 'Delete', () => draft.remove(), { class: 'gb-b gb-line gb-danger' }),
    ];
}

function row(ui) {
    const { draft } = ui;
    const set = draft.drawing?.points.length ?? 0;
    const shape = draft.shape;
    if (ui.locked) {
        return [words(ui.pub.waiting ? 'No answer yet. Waiting to hear whether it was published.' : ui.pub.busy ? 'Publishing' : 'Loading')];
    }
    if (draft.drawsNow) {
        return drawing(ui);
    }
    if (PLACES[draft.tool] && !set) {
        return [words(PLACES[draft.tool])];
    }
    if (draft.point !== null && shape?.points) {
        const least = shape.closed ? 3 : 2;
        return [words(`Point ${draft.point + 1} of ${shape.points.length}`), space(),
            act(ui, 'unpoint', 'Remove point', () => draft.removePoint(), { class: 'gb-b gb-line gb-danger', disabled: shape.points.length <= least })];
    }
    if (draft.tool === 'outline') {
        return [words('Drag a point, tap a line to add one.'), space(), act(ui, 'again', 'Draw again', () => draft.redrawOutline())];
    }
    return shape ? chosen(ui, shape) : [words('Tap something to change it.')];
}

export const renderHint = ui => fill(ui.parts.ctx, ...row(ui));
