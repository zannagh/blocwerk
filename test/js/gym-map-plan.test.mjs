// gym-map-plan.js: a visitor's drawing zoomed and panned by its viewBox, on a fake svg. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';

Object.assign(globalThis, {
    devicePixelRatio: 1,
    requestAnimationFrame: step => { step(performance.now() + 1000); return 1; },
    cancelAnimationFrame() {},
    matchMedia: () => ({ matches: true }),
    ResizeObserver: class { observe() {} disconnect() {} },
});
const { mount } = await import('../../src/Blocwerk.Web/wwwroot/js/gym-map-plan.js');

const node = (attributes = {}, dataset = {}) => {
    const attrs = { ...attributes };
    return Object.assign(new EventTarget(), {
        dataset, style: {}, attrs,
        setAttribute(name, value) { attrs[name] = value; },
        removeAttribute(name) { delete attrs[name]; },
        toggleAttribute(name, on) { if (on) { attrs[name] = ''; } else { delete attrs[name]; } },
    });
};

/* A drawing of a 60x40 floor on a stage of 610x410 pixels, so 10 px to a unit. */
function drawn({ cropped = false } = {}) {
    const word = node({}, { at: '10 10' });
    const dot = node({}, { at: '20 20', fluid: '0.4' });
    const button = Object.assign(node(), { hidden: true });
    const svg = Object.assign(node({ viewBox: '-0.5 -0.5 61 41' }, { view: cropped ? '5 5 20 20' : '-0.5 -0.5 61 41', whole: '-0.5 -0.5 61 41' }), {
        getBoundingClientRect: () => ({ left: 0, top: 0, width: cropped ? 200 : 610, height: cropped ? 200 : 410, right: 610, bottom: 410 }),
        setPointerCapture() {},
        closest: selector => (selector === '.gym-pages' ? null : { querySelector: () => button }),
        querySelectorAll: selector => (selector.includes('fluid') && !selector.includes('not') ? [dot] : selector.includes('not') ? [word] : []),
        querySelector: () => null,
    });
    const plan = mount(svg);
    plan.view.resize();
    return { svg, word, dot, button, view: plan.view, svgNode: svg };
}

const box = svg => svg.attrs.viewBox.split(' ').map(Number);

test('gym-map-plan: the drawing starts on its own box, and its page keeps its height', () => {
    const { svg, button } = drawn();
    assert.deepEqual(box(svg), [-0.5, -0.5, 61, 41]);
    assert.equal(svg.style.aspectRatio, '61 / 41');
    assert.equal(svg.style.touchAction, 'pan-y');
    assert.equal(button.hidden, true);
});

test('gym-map-plan: a drawing of a section\'s piece has its button from the start, and starts on the piece', () => {
    const { svg, button } = drawn({ cropped: true });
    assert.deepEqual(box(svg).map(Math.round), [5, 5, 20, 20]);
    assert.equal(button.hidden, false);
});

test('gym-map-plan: zoomed in the drawing is away, touch moves it, and the words keep their size', () => {
    const { svg, word, view } = drawn();
    view.zoomAt([300, 200], 2);
    view.draw();
    assert.equal(svg.style.touchAction, 'none');
    assert.ok(box(svg)[2] < 40);
    assert.equal(word.attrs.transform.includes('scale(0.5'), true);
    view.fly(view.home, false);
    view.draw();
    assert.equal(svg.style.touchAction, 'pan-y');
    assert.equal(word.attrs.transform, undefined);
});

test('gym-map-plan: there is a limit to zooming in, and one out', () => {
    const { view } = drawn();
    view.zoomAt([300, 200], 1000);
    assert.ok(view.s <= view.most && view.most >= 90);
    view.zoomAt([300, 200], 1e-6);
    assert.ok(view.s >= view.least - 1e-9);
});

test('gym-map-plan: a dot is a few pixels zoomed out and grows into the large one, the grade showing from as far in', () => {
    const { svg, dot, view } = drawn();
    const pixels = () => Number(/scale\(([\d.]+)\)/.exec(dot.attrs.transform)[1]) * 0.4 * view.s;
    assert.ok(Math.abs(pixels() - 2.75) < 0.01);
    assert.equal(svg.attrs['data-large'], undefined);
    view.zoomAt([300, 200], 1.3);
    view.draw();
    assert.ok(pixels() > 2.75);
    view.zoomAt([300, 200], 10);
    view.draw();
    assert.ok(Math.abs(pixels() - 13) < 0.01);
    assert.equal(svg.attrs['data-large'], '');
});
