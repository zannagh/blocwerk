/*
 * The builder's cards: each makes the content of one, from the page (gym-map-build-ui.js) and the sheet that asks for it.
 * ui has draft, build, saver, pub, trace, wide and act(answer), open(sheet), shut().
 */
import { many } from './gym-map-draft.js';
import { button, el, icon, iconButton } from './gym-map-build-dom.js';
import { toolRows } from './gym-map-tools.js';
import { TITLES } from './gym-map-kinds.js';

export function head(title, ui, back) {
    const way = back === 'menu' && !ui.wide
        ? iconButton('back', 'back', 'Back', { class: 'gb-b gb-sq gb-back', tap: () => ui.open({ is: 'menu' }) })
        : back !== 'none' && iconButton('shut', 'x', 'Close', { tap: () => ui.shut() });
    return el('div', { class: 'gb-head' }, el('h2', {}, title), way);
}

const row = (key, symbol, title, more, props) => button(key, { class: 'gb-row', ...props },
    symbol && icon(symbol), el('span', { class: 'gb-text' }, el('b', {}, title), el('small', {}, more)));

export const plain = (key, label, tap, look = 'gb-line') => button(key, { class: `gb-b ${look}`, tap }, label);

function name(ui, { q }) {
    const title = { label: 'What does the label say?', floor: 'Name of the floor' }[q.of]
        ?? (q.points ? 'Which section is this?' : 'Name of the section');
    const free = q.points ? q.offMap : [];
    const input = el('input', {
        type: 'text', class: 'form-input', maxlength: q.of === 'section' ? 64 : 40, autocomplete: 'off', enterkeyhint: 'done', value: q.value ?? '',
        'aria-label': title, placeholder: free.length ? 'or a new section' : 'Name',
    });
    const form = el('form', { class: 'gb-name' }, input, el('button', { class: 'gb-b gb-main' }, 'Save'));
    form.addEventListener('submit', event => {
        event.preventDefault();
        ui.saveName(q, input.value);
    });
    return [
        head(title, ui),
        free.length > 0 && el('p', { class: 'gb-tiny' }, 'Not on the map yet:'),
        free.length > 0 && el('div', { class: 'gb-free' },
            ...free.map(s => plain(s.id, s.name, () => ui.shut(ui.draft.place(s.id, q.points))))),
        form,
    ];
}

function menu(ui) {
    const floors = ui.draft.document.floors.length;
    return [
        head('Map', ui),
        row('floors', 'floors', 'Floors', `${many(floors, 'floor')}: add, rename, put in order`, { tap: () => ui.open({ is: 'floors' }) }),
        row('trace', 'image', 'Picture to trace', ui.trace.floor(ui.draft.floor.id).image ? 'Lies under the drawing now'
            : 'Lay a floor plan under the drawing', { tap: () => ui.open({ is: 'trace' }) }),
        row('items', 'list', 'Everything on this floor', 'Pick a section or a label by its name', { tap: () => ui.open({ is: 'items' }) }),
        row('history', 'clock', 'Earlier versions', ui.pub.published ? 'Look at them, or go back to one' : 'None yet', {
            tap: () => {
                const sheet = { is: 'history' };
                ui.open(sheet);
                ui.pub.history(sheet);
            },
        }),
        button('snap', {
            class: 'gb-row', role: 'switch', 'aria-checked': String(ui.build.snapping), tap: () => {
                ui.build.snapping = !ui.build.snapping;
                ui.render();
            },
        }, icon('magnet'), el('span', { class: 'gb-text' }, el('b', {}, 'Hold on to points and lines'),
            el('small', {}, 'Neighbours then share a border')), el('i', { class: 'gb-switch' })),
    ];
}

function floorRow(ui, floor, index) {
    const { draft } = ui;
    const drawn = floor.sections.filter(s => s.points).length;
    const more = many(drawn, 'section') + (floor.outline || drawn ? '' : ', not drawn');
    const act = (key, symbol, label, answer, off) => iconButton(`${key}-${floor.id}`, symbol, label, { disabled: off, tap: () => ui.act(answer()) });
    return el('div', { class: 'gb-floor' },
        row(floor.id, null, floor.name, more, { 'aria-pressed': String(floor === draft.floor), tap: () => ui.shut(draft.showFloor(floor.id)) }),
        act('up', 'up', `Move ${floor.name} up`, () => draft.moveFloorUp(floor.id), !index),
        act('rename', 'pen', `Rename ${floor.name}`, () => draft.renameFloor(floor.id)),
        act('delete', 'bin', `Delete ${floor.name}`, () => draft.removeFloor(floor.id), draft.document.floors.length < 2));
}

const floors = ui => [
    head('Floors', ui, 'menu'),
    ...ui.draft.document.floors.map((floor, index) => floorRow(ui, floor, index)),
    button('add', { class: 'gb-b gb-line', tap: () => ui.act(ui.draft.addFloor()) }, icon('plus', 18), 'Add a floor'),
];

function items(ui, sheet) {
    const { draft } = ui;
    const floor = draft.floor;
    const thing = (kind, id, title, more) => row(id, null, title, more,
        { 'aria-pressed': String(draft.chosen?.id === id), tap: () => ui.shut(draft.pick(kind, id)) });
    const draw = () => {
        draft.setTool('section');
        ui.shut({ said: 'Draw it, then pick its name' });
    };
    const all = [
        ...floor.sections.filter(s => s.points).map(s => thing('section', s.id, draft.nameOf(s), many(draft.boulders(s.id), 'boulder'))),
        ...draft.offMap().map(s => row(s.id, null, s.name, 'Not on the map yet: draw it', { tap: draw })),
        ...['climbing', 'mats'].flatMap(kind => floor[kind].map((a, i) => thing(kind, a.id, `${TITLES[kind]} ${i + 1}`, many(a.points.length, 'point')))),
        ...floor.stairs.map((s, i) => thing('stairs', s.id, `Stairs ${i + 1}`, 'Pick it to move, size or turn it')),
        ...floor.walls.map((w, i) => thing('wall', w.id, `Wall line ${i + 1}`, many(w.points.length, 'point'))),
        ...floor.labels.map(l => thing('label', l.id, l.text, 'Label')),
    ];
    return [head(floor.name, ui, sheet ? 'menu' : 'none'), ...(all.length ? all : [el('p', { class: 'gb-tiny' }, 'Nothing here yet.')])];
}

function moveTo(ui, q) {
    return [
        head('Where do they go?', ui),
        el('p', { class: 'gb-tiny' }, `${many(q.boulders, 'boulder')} of “${q.name}”`),
        ...ui.draft.targets(q.id).map(to => row(to.id, null, to.name, to.floor, { tap: () => ui.shut(ui.draft.removeSection(q.id, to.id)) })),
    ];
}

function remove(ui, sheet) {
    const { q, move } = sheet;
    if (move) {
        return moveTo(ui, q);
    }
    const hang = q.boulders === 1 ? 'One boulder hangs' : `${q.boulders} boulders hang`;
    return [
        head(`Delete “${q.name}”?`, ui),
        el('p', {}, `${hang} there. What people logged and wrote stays in every case.`),
        el('p', { class: 'gb-tiny' }, 'Nothing happens to it before you publish.'),
        ui.draft.targets(q.id).length > 0 && row('move', 'section', 'Move them to another section', 'They keep hanging, somewhere else',
            { tap: () => ui.open({ ...sheet, move: true }) }),
        row('archive', 'bin', 'Archive them', 'They are off the wall', { tap: () => ui.shut(ui.draft.removeSection(q.id)) }),
        row('off', 'map', 'Only take it off the map', 'The section stays in the list', { tap: () => ui.shut(ui.draft.takeOffMap(q.id)) }),
    ];
}

/* "14:05", with the date when it was not today, as everywhere on the site (localtime.js). */
export function when(at, now = new Date()) {
    const today = new Date(at).toDateString() === now.toDateString();
    return window.bwTime.formatUtc(at, today ? 'time' : 'datetime');
}

const stale = (ui, { other }) => [
    head(`${other.changedBy ?? 'Somebody'} changed the map at ${when(other.changedAt)}.`, ui, 'none'),
    el('div', { class: 'gb-two' },
        plain('theirs', 'Show their map', () => ui.showTheirs()),
        plain('mine', 'Keep mine', () => ui.keepMine(), 'gb-main')),
];

const refused = (ui, { text }) => [head('Not saved', ui), el('p', {}, text)];

const leave = (ui, { answer }) => [
    head('Leave without saving?', ui, 'none'),
    el('p', {}, 'Your last changes are not saved.'),
    el('div', { class: 'gb-two' }, plain('stay', 'Stay', () => answer(false), 'gb-main'), plain('leave', 'Leave', () => answer(true))),
];

const tools = ui => [head('More tools', ui), ...toolRows(ui)];

export const CARDS = { name, menu, floors, items, tools, delete: remove, stale, refused, leave };
