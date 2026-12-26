// The builder's canvas with climbing walls, mats and stairs: picking by tap, the stairs' drags and the bar's "More".
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { built, rect } from './gym-map-canvas.mjs';
import { renderTools, TOOLS } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-tools.js';
import { toServer } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draft.js';

const layered = () => built({}, {
    sections: [{ id: 'a', points: rect(2, 2, 12, 8) }],
    climbing: [{ id: 'c', points: rect(3, 3, 7, 7) }],
    mats: [{ id: 'm', points: rect(1, 1, 16, 9) }],
    stairs: [{ id: 's', x: 10, y: 5, width: 2, height: 4, turn: 0 }],
});

test('gym-map-layers-build: stairs first, then the smallest, the section under a chosen climbing wall, mats last', () => {
    const { draft, tap } = layered();
    const chosen = () => draft.chosen && `${draft.chosen.kind} ${draft.chosen.id}`;
    tap(100, 50);
    assert.equal(chosen(), 'stairs s');
    tap(50, 50);
    assert.equal(chosen(), 'climbing c');
    tap(50, 50);
    assert.equal(chosen(), 'section a');
    tap(140, 85);
    assert.equal(chosen(), 'mats m');
});

test('gym-map-layers-build: a tap with the stairs tool puts them there', () => {
    const { draft, tap, key } = built();
    key('5');
    assert.equal(draft.tool, 'stairs');
    tap(100, 50);
    assert.deepEqual([draft.tool, draft.chosen.kind, draft.floor.stairs.length], ['move', 'stairs', 1]);
});

test('gym-map-layers-build: stairs are moved, sized and turned, each one step, and a cancel takes it back', () => {
    const { draft, tap, drag, finger } = layered();
    const now = () => draft.floor.stairs[0];
    const last = () => draft.undos.at(-1)[0];
    tap(100, 50);
    drag([100, 50], [120, 50]);
    assert.deepEqual([now().x, now().y, last()], [12, 5, 'Stairs moved']);
    drag([130, 70], [150, 80]);
    assert.deepEqual([now().width, now().height, now().x, now().y, last()], [4, 5, 13, 5.5, 'Size changed']);
    // Beyond the top edge the handle would be off the canvas, so it is below the middle at (130, 55).
    drag([130, 114], [71, 55]);
    assert.deepEqual([now().turn, last(), draft.undos.length], [90, 'Stairs turned', 3]);
    const before = JSON.stringify(toServer(draft));
    finger('pointerdown', 1, 130, 55);
    finger('pointermove', 1, 100, 40);
    finger('pointercancel', 1, 100, 40);
    assert.deepEqual([JSON.stringify(toServer(draft)), draft.undos.length], [before, 3]);
});

/* Enough of an element for el() and fill(). */
function node(tag) {
    return {
        tag, attributes: {}, children: [], dataset: {},
        setAttribute(name, value) { this.attributes[name] = value; },
        addEventListener(_, tap) { this.tap = tap; },
        append(...children) { this.children.push(...children); },
        replaceChildren(...children) { this.children = children; },
        contains: () => false,
    };
}

test('gym-map-layers-build: the bar has five tools and More, which shows the tool behind it; the rail has all', () => {
    Object.assign(globalThis.document, { createElement: node, createElementNS: (_, tag) => node(tag), activeElement: null });
    const opened = [];
    const ui = { locked: false, sheet: null, parts: { bar: node('div'), rail: node('div') }, draft: { tool: 'wall' }, open: s => opened.push(s.is) };
    const sixth = () => {
        renderTools(ui);
        const more = ui.parts.bar.children.at(-1);
        return [more.attributes['aria-pressed'], more.attributes['aria-label'], more.children.at(-1)];
    };
    assert.deepEqual(sixth(), ['true', 'More tools, Wall', 'Wall']);
    assert.deepEqual([ui.parts.bar.children.length, ui.parts.rail.children.length, TOOLS.length], [6, 8, 8]);
    ui.parts.bar.children.at(-1).tap();
    assert.deepEqual(opened, ['tools']);
    ui.draft.tool = 'mats';
    assert.deepEqual(sixth(), ['false', 'More tools', 'More']);
});
