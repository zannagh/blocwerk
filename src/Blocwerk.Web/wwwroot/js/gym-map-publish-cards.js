/* The cards of publishing: what changes, giving it up, earlier versions and the picture to trace. */
import { button, el } from './gym-map-build-dom.js';
import { head, plain } from './gym-map-build-cards.js';
import { drawFloor } from './gym-map-draw.js';
import { fromServer } from './gym-map-form.js';
import { goneSince } from './gym-map-publish.js';

const SIGNS = { Added: ['+', 'New'], Removed: ['−', 'Gone'], Renamed: ['Aa', 'Renamed'], Moved: ['↔', 'Changed'] };

const tiny = text => el('p', { class: 'gb-tiny' }, text);
const refused = sheet => sheet.refused && el('p', { class: 'gb-refused', role: 'alert' }, sheet.refused);

function change({ kind, what, more }) {
    const [sign, word] = SIGNS[kind];
    return el('li', { 'data-kind': kind }, el('i', { 'aria-hidden': 'true' }, sign),
        el('span', { class: 'gb-text' }, el('b', {}, what), el('small', {}, more ? `${word}: ${more}` : word)));
}

function publish(ui, sheet) {
    const { pub } = ui;
    const act = (key, label, tap, look, off) => button(key, { class: `gb-b ${look}`, disabled: off || pub.busy, tap }, label);
    return [
        head('Publish', ui),
        tiny('Climbers see none of this until you publish.'),
        el('ul', { class: 'gb-diff' }, ...pub.changes.map(change)),
        !sheet.asking && !pub.changes.length && !sheet.refused && tiny('Climbers see this map already.'),
        refused(sheet),
        el('div', { class: 'gb-two gb-foot' },
            act('discard', 'Discard all', () => ui.open({ is: 'discard' }), 'gb-line'),
            act('go', pub.label, () => pub.publish(), 'gb-main', sheet.asking || !pub.changes.length)),
    ];
}

const discard = ui => [
    head('Discard all changes?', ui),
    el('p', {}, 'The draft becomes what climbers see now. You can still undo it.'),
    el('div', { class: 'gb-two' }, plain('keep', 'Keep them', () => ui.shut()), plain('discard', 'Discard', () => ui.pub.discard(), 'gb-main')),
];

/* A version's floor, small and without words. */
function thumb(canvas, map, floorId, colours) {
    const floors = fromServer(map).floors;
    const floor = floors.find(f => f.id === floorId) ?? floors[0];
    const [width, height] = [62, 76];
    const dpr = globalThis.devicePixelRatio || 1;
    Object.assign(canvas, { width: width * dpr, height: height * dpr });
    const g = canvas.getContext('2d');
    g.scale(dpr, dpr);
    const s = Math.min((width - 6) / floor.width, (height - 6) / floor.height);
    const view = { s, toS: ([x, y]) => [x * s + (width - floor.width * s) / 2, y * s + (height - floor.height * s) / 2] };
    drawFloor(g, view, {
        ...floor,
        walls: floor.walls.map(w => ({ points: w.points, thickness: w.thickness })),
        sections: floor.sections.filter(p => p.points).map(p => ({ id: p.id, name: '', points: p.points, age: 'month', lines: [] })),
        labels: [],
    }, colours);
}

function version(ui, sheet, row, seen) {
    const canvas = el('canvas', { 'aria-hidden': 'true', 'data-number': row.number });
    seen.observe(canvas);
    const at = window.bwTime?.formatUtc(row.publishedAt, 'datetime') ?? new Date(row.publishedAt).toLocaleDateString();
    return el('div', { class: 'gb-ver' }, canvas,
        el('span', { class: 'gb-text' }, el('b', {}, `Version ${row.number}`), el('small', {}, row.by ? `${at}, by ${row.by}` : at),
            el('small', {}, row.summary), el('small', { class: 'gb-gone' })),
        row.current
            ? el('span', { class: 'gb-now' }, 'Shown now')
            : button(`back-${row.number}`, {
                class: 'gb-b gb-line', 'aria-label': `Go back to version ${row.number}`, tap: () => ui.pub.goBack(sheet, row.number),
            }, 'Go back'));
}

function history(ui, sheet) {
    const top = head('Earlier versions', ui, 'menu');
    if (!sheet.rows) {
        return [top, refused(sheet) || tiny('Loading')];
    }
    // The maps are read only for rows that are on the screen.
    const seen = new IntersectionObserver(entries => entries.filter(e => e.isIntersecting).forEach(async ({ target }) => {
        seen.unobserve(target);
        const old = await ui.pub.version(sheet, Number(target.dataset.number));
        if (old) {
            thumb(target, old.shown, ui.draft.floor.id, ui.build.colours);
            target.parentElement.querySelector('.gb-gone').textContent = goneSince(old.gone) ?? '';
        }
    }));
    return [
        top,
        ...sheet.rows.map(row => version(ui, sheet, row, seen)),
        !sheet.rows.length && tiny('Nothing was published yet.'),
        sheet.rows.length > 1 && tiny('Going back only changes your draft. Climbers see it after Publish.'),
    ];
}

function chooser(ui, sheet, floor) {
    const input = el('input', { type: 'file', accept: 'image/png,image/jpeg,image/webp,image/heic', 'data-key': 'file' });
    input.addEventListener('change', () => input.files[0] && ui.trace.put(sheet, floor.id, input.files[0]));
    return el('label', { class: 'gb-b gb-main gb-file' }, 'Choose a picture', input);
}

function strength(ui, floor) {
    const at = ui.trace.floor(floor.id);
    const input = el('input', { type: 'range', min: 10, max: 100, value: at.strength, 'data-key': 'strength' });
    input.addEventListener('input', () => {
        at.strength = Number(input.value);
        ui.build.view.paint();
    });
    return el('label', { class: 'gb-strength' }, el('span', {}, 'Strength'), input);
}

function trace(ui, sheet) {
    const floor = ui.draft.floor;
    const has = !!ui.trace.floor(floor.id).image;
    return [
        head('Picture to trace', ui, 'menu'),
        tiny(`It lies under ${floor.name} while you draw. Climbers never see it.`),
        sheet.loading && el('p', { role: 'status' }, 'Loading'),
        refused(sheet),
        ...(has ? [
            strength(ui, floor),
            button('unimg', { class: 'gb-b gb-line gb-danger', tap: () => ui.trace.remove(sheet, floor.id) }, 'Take the picture away'),
        ] : [!sheet.loading && chooser(ui, sheet, floor)]),
    ];
}

export const PUBLISH_CARDS = { publish, discard, history, trace };
