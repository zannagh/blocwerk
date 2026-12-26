// visitor-pill.js: a tap on a marked button says what needs an account, and the pill goes again without taking the focus along.
import { test, beforeEach, mock } from 'node:test';
import assert from 'node:assert/strict';

const listeners = new Map();
let focused, hovered;

const element = (attributes = {}) => {
    const classes = new Set();
    const self = {
        isConnected: true,
        hidden: false,
        textContent: '',
        parts: [],
        classList: { add: c => classes.add(c), remove: c => classes.delete(c), contains: c => classes.has(c) },
        getAttribute: name => attributes[name] ?? null,
        focus: () => { focused = self; },
        contains: other => other === self || self.parts.includes(other),
        matches: () => hovered,
        closest: selector => (selector === '[data-visitor]' && attributes['data-visitor']) || (selector === '.visitor-pill-close' && attributes.close) ? self : null,
    };
    return self;
};

const text = element();
const more = element();
const closeButton = element({ close: true });
const link = element();
const box = element({ 'data-wall': 'true' });
box.parts = [text, more, closeButton, link];
box.querySelector = selector => (selector === '.visitor-pill-text' ? text : more);

globalThis.document = {
    addEventListener: (type, listen) => listeners.set(type, listen),
    querySelector: () => box,
    get activeElement() { return focused; },
};

mock.timers.enable({ apis: ['setTimeout'] });
await import('../../src/Blocwerk.Web/wwwroot/js/visitor-pill.js');

const tap = target => {
    let prevented = false;
    listeners.get('click')({ target, preventDefault: () => { prevented = true; } });
    return prevented;
};
const escape = () => listeners.get('keydown')({ key: 'Escape' });
const shown = () => box.classList.contains('open');
const log = element({ 'data-visitor': 'log' });
const comment = element({ 'data-visitor': 'comment' });

beforeEach(() => {
    escape();
    focused = null;
    hovered = false;
});

test('a tap says what needs an account, and a wall that its admins then let you in', () => {
    assert.equal(tap(log), true);
    assert.ok(shown());
    assert.equal(text.textContent, "Create an account or sign in to log this climb. The wall's admins then let you in.");
    assert.equal(more.hidden, false);
    assert.equal(focused, log);
});

test('it goes after eight seconds, and a second tap starts the time again with the other words', () => {
    tap(log);
    mock.timers.tick(5000);
    tap(comment);
    mock.timers.tick(7999);
    assert.ok(shown());
    assert.match(text.textContent, /to comment\./);
    mock.timers.tick(1);
    assert.ok(!shown());
    assert.equal(text.textContent, '');
    assert.equal(more.hidden, true);
});

test('it stays while it has the focus or the pointer is over it', () => {
    tap(log);
    focused = link;
    mock.timers.tick(20000);
    assert.ok(shown());
    focused = log;
    hovered = true;
    mock.timers.tick(20000);
    assert.ok(shown());
    hovered = false;
    mock.timers.tick(8000);
    assert.ok(!shown());
});

test('Escape closes it and gives the focus back only from inside', () => {
    tap(log);
    focused = link;
    escape();
    assert.ok(!shown());
    assert.equal(focused, log);

    tap(log);
    const elsewhere = element();
    focused = elsewhere;
    escape();
    assert.equal(focused, elsewhere);
});

test('its close button and a tap outside close it, a tap inside does not', () => {
    tap(log);
    tap(link);
    assert.ok(shown());
    tap(closeButton);
    assert.ok(!shown());
    tap(log);
    assert.equal(tap(element()), false);
    assert.ok(!shown());
});
