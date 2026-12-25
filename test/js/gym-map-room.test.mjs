// gym-map-room.js: the handles' size and the labels that have room. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { handleSize, shownLabels } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-room.js';

const at = s => ({ s, toS: ([x, y]) => [x * s, y * s] });
const mushroom = [[10.3, 12.6], [14.6, 11.8], [16.8, 15.5], [15.2, 20], [11, 20.6], [9, 16.5]];
const floor = (...labels) => ({ outline: [[1, 1], [25, 1], [25, 33], [1, 33]], walls: [{ points: [[18, 33], [18, 28.5]] }], labels });
const names = labels => labels.map(l => l.text);

test('gym-map-room: handles have their full size where there is room, and get smaller before they cover a side', () => {
    assert.equal(handleSize(at(14), mushroom, true), 8);
    const small = handleSize(at(4.4), mushroom, true);
    assert.ok(small < 5 && small >= 3.5, `${small}`);
    assert.equal(handleSize(at(0.5), mushroom, true), 3.5);
    assert.equal(handleSize(at(14), [[2, 5], [20, 5]], false), 8);
});

test('gym-map-room: a label that lies over a newer one waits for more zoom, the chosen one never', () => {
    const [entrance, changing] = [{ id: 'a', text: 'Entrance', at: [12.6, 31] }, { id: 'b', text: 'Changing', at: [17, 31] }];
    const both = floor(entrance, changing);
    assert.deepEqual(names(shownLabels(at(30), both)), ['Entrance', 'Changing']);
    assert.deepEqual(names(shownLabels(at(9), both)), ['Changing']);
    assert.deepEqual(names(shownLabels(at(9), both, 'a')), ['Entrance']);
});

test('gym-map-room: a line through a label hides it only while the floor is small', () => {
    const crossed = floor({ id: 'a', text: 'Changing', at: [18, 30] });
    assert.deepEqual(names(shownLabels(at(4.4), crossed)), []);
    assert.deepEqual(names(shownLabels(at(4.4), crossed, 'a')), ['Changing']);
    assert.deepEqual(names(shownLabels(at(14), crossed)), ['Changing']);
});
