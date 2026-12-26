// gym-map-build.js with gym-map-drag.js and -build-draw.js on a fake canvas of 200x100 at 10 px per unit of the floor.
import { Build } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-build.js';
import { Draft } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draft.js';

export const frames = [];
Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: step => frames.push(step),
    cancelAnimationFrame() {},
    matchMedia: () => Object.assign(new EventTarget(), { matches: true }),
    ResizeObserver: class { observe() {} disconnect() {} },
    MutationObserver: class { observe() {} disconnect() {} },
    getComputedStyle: () => ({ getPropertyValue: () => '' }),
    document: { documentElement: {}, fonts: { ready: Promise.resolve() } },
});

const context = new Proxy({ measureText: text => ({ width: text.length * 7 }) }, { get: (on, name) => on[name] ?? (() => {}) });
export const rect = (x, y, u, v) => [[x, y], [u, y], [u, v], [x, v]].map(([a, b]) => ({ x: a, y: b }));

/* more: further parts of the floor, in the server's form. */
export function built(hooks, more = {}) {
    const canvas = Object.assign(new EventTarget(), {
        getContext: () => context,
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 200, height: 100 }),
        setPointerCapture() {},
    });
    const changes = [];
    const draft = new Draft({
        floors: [{
            id: 'g', name: 'Ground', width: 20, height: 10, walls: [], labels: [{ id: 'l', text: 'Bar', x: 17, y: 8 }],
            sections: [{ id: 'a', points: rect(2, 2, 6, 6) }, { id: 'b', points: rect(6, 2, 10, 6) }],
            ...more,
        }],
    }, { sections: [{ id: 'a', name: 'A', boulders: 0 }, { id: 'b', name: 'B', boulders: 0 }], changed: () => changes.push(1) });
    const keys = new EventTarget();
    const lens = { classList: { toggle() {} }, style: {}, getContext: () => context };
    const build = new Build({ root: {}, canvas, lens }, draft, hooks, keys);
    Object.assign(build.view, { w: 200, h: 100, dpr: 1, s: 10, x: 0, y: 0 });
    const finger = (type, id, x, y) =>
        canvas.dispatchEvent(Object.assign(new Event(type), { pointerId: id, pointerType: 'mouse', clientX: x, clientY: y }));
    const tap = (x, y) => {
        finger('pointerdown', 1, x, y);
        finger('pointerup', 1, x, y);
    };
    const drag = (from, to) => {
        finger('pointerdown', 1, ...from);
        finger('pointermove', 1, ...to);
        finger('pointerup', 1, ...to);
    };
    const key = (name, { target, ...rest } = {}) => {
        const event = Object.assign(new Event('keydown'), { key: name, ...rest });
        if (target) {
            Object.defineProperty(event, 'target', { value: target });
        }
        keys.dispatchEvent(event);
    };
    return { build, draft, changes, finger, tap, drag, key };
}
