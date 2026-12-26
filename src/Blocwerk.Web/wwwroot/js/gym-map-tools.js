/* The builder's tools: the bar below, the rail at the side, and the card with those the bar has no room for. */
import { button, el, fill, icon } from './gym-map-build-dom.js';

/* In the order of their keys, 1 to 8. */
export const TOOLS = [
    ['move', 'Move'], ['section', 'Section'], ['climbing', 'Climbing', 'Climbing wall'], ['mats', 'Mats'], ['stairs', 'Stairs'],
    ['outline', 'Outline'], ['wall', 'Wall'], ['label', 'Label'],
];

/* The bar shows as many, the others stand behind "More". */
const IN_BAR = 5;

function pick(ui, tool) {
    if (!ui.held) {
        ui.sheet = null;
    }
    ui.act(ui.draft.setTool(tool));
}

function toolButton(ui, [tool, label, full = label]) {
    return button(tool, {
        class: 'gb-tool', disabled: ui.locked, 'aria-pressed': String(ui.draft.tool === tool), 'aria-label': full !== label && full,
        title: `${full} (${TOOLS.findIndex(t => t[0] === tool) + 1})`, tap: () => pick(ui, tool),
    }, icon(tool, 24), label);
}

/* Pressed while one of its tools is the tool, and then it shows that one. */
function more(ui) {
    const [tool, label] = TOOLS.slice(IN_BAR).find(t => t[0] === ui.draft.tool) ?? [];
    const open = ui.sheet?.is === 'tools';
    return button('more', {
        class: 'gb-tool', disabled: ui.locked, 'aria-pressed': String(!!tool), 'aria-expanded': String(open),
        'aria-label': tool ? `More tools, ${label}` : 'More tools', title: 'More tools',
        tap: () => (open ? ui.shut() : ui.open({ is: 'tools' })),
    }, icon(tool ?? 'dots', 24), label ?? 'More');
}

export function renderTools(ui) {
    fill(ui.parts.bar, ...TOOLS.slice(0, IN_BAR).map(t => toolButton(ui, t)), more(ui));
    fill(ui.parts.rail, ...TOOLS.map(t => toolButton(ui, t)));
}

/* The rows of the card "More tools"; head is the card's own (gym-map-build-cards.js). */
export const toolRows = ui => TOOLS.slice(IN_BAR).map(([tool, label]) => button(tool, {
    class: 'gb-row', 'aria-pressed': String(ui.draft.tool === tool), tap: () => pick(ui, tool),
}, icon(tool), el('span', { class: 'gb-text' }, el('b', {}, label))));
