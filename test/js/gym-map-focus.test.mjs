// gym-map-focus.js: the focus follows the map's card where it stands in the list's place. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { CardFocus } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-focus.js';

function page({ beside = true } = {}) {
    const root = new EventTarget();
    const node = (name, place) => ({
        name, isConnected: true, hidden: false,
        closest: selector => (selector === place ? {} : null),
        focus() {
            if (!this.hidden) {
                globalThis.document.activeElement = this;
                root.dispatchEvent(Object.assign(new Event('focusin'), { on: this }));
            }
        },
    });
    // An Event's target is its dispatcher: the fake says who was focused.
    const listen = root.addEventListener.bind(root);
    root.addEventListener = (type, handler, options) => listen(type, e => handler({ target: e.on ?? globalThis.document.activeElement }), options);
    const nodes = {
        card: node('card', '.gym-list-page'), other: node('other', '.gym-list-page'), close: node('close', '.gym-map-sheet'), info: node('info', null), filter: node('filter', '.gym-map-float'),
    };
    root.querySelector = selector => (selector === '.gym-map-close' ? nodes.close : selector.includes('carousel-beside') ? nodes.info
        : selector.includes('"s1"') ? nodes.other : null);
    globalThis.document = { activeElement: null };
    const focus = new CardFocus(root, () => beside, new AbortController().signal);
    return { root, focus, ...nodes, at: () => document.activeElement?.name ?? null };
}

test('gym-map-focus: from the list into the card, and back to what opened it', () => {
    const { focus, card, at } = page();
    card.focus();
    focus.follow(true, 's1');
    assert.equal(at(), 'close');
    focus.follow(false, 's1');
    assert.equal(at(), 'card');
});

test('gym-map-focus: a card opened on the map leads to its section in the list, or to the page that shows', () => {
    for (const [hidden, expected] of [[false, 'other'], [true, 'info']]) {
        const { focus, close, other, at } = page();
        other.hidden = hidden;
        focus.follow(true, 's1');
        assert.equal(at(), null, 'nobody was in the list: the focus stays');
        close.focus();
        focus.follow(false, 's1');
        assert.equal(at(), expected);
    }
});

test('gym-map-focus: a mouse moves no focus, though its press focuses what it hits', () => {
    const { root, focus, card, close, at } = page();
    root.dispatchEvent(new Event('pointerdown'));
    card.focus();
    focus.follow(true, 's1');
    assert.equal(at(), 'card');
    close.focus();
    focus.follow(false, 's1');
    assert.equal(at(), 'close');
    // A key counts again, on what the mouse had focused too.
    card.focus();
    root.dispatchEvent(new Event('keydown'));
    focus.follow(true, 's1');
    assert.equal(at(), 'close');
});

test('gym-map-focus: the filter closed by a key gives the focus back to its button', () => {
    const { focus, filter, close, at } = page();
    filter.focus();
    focus.follow(true, null);
    assert.equal(at(), 'filter', 'opening it moves nothing');
    close.focus();
    focus.follow(false, null);
    assert.equal(at(), 'filter');
});

test('gym-map-focus: a tap on the map and a phone\'s card move no focus', () => {
    const tapped = page();
    tapped.card.focus();
    tapped.root.dispatchEvent(new Event('pointerdown'));
    tapped.focus.follow(true, 's1');
    assert.equal(tapped.at(), 'card');
    const phone = page({ beside: false });
    phone.card.focus();
    phone.focus.follow(true, 's1');
    assert.equal(phone.at(), 'card');
});
