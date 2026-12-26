// Climbing walls, mats, stairs and wall thickness in the draft: both forms, drawing, limits and the undo of each.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Draft, toServer } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draft.js';

const rect = (x, y, u, v) => [[x, y], [u, y], [u, v], [x, v]].map(([a, b]) => ({ x: a, y: b }));
const floor = more => ({ id: 'g', name: 'Ground', width: 20, height: 10, walls: [], sections: [], labels: [], ...more });
const stairs = { id: 's', x: 10, y: 5, width: 2, height: 3, turn: 90 };
const full = () => ({
    floors: [floor({
        walls: [{ id: 'w', points: [{ x: 1, y: 1 }, { x: 1, y: 5 }], thickness: 'thick' }],
        climbing: [{ id: 'c', points: rect(2, 2, 6, 6) }],
        mats: [{ id: 'm', points: rect(8, 2, 12, 6) }],
        stairs: [stairs],
    })],
});
const draft = document => new Draft(document);
const tap = (d, ...points) => points.map(p => d.addPoint({ p, kind: '' })).at(-1);

function undoable(d, act, said, check) {
    const before = JSON.stringify(toServer(d));
    assert.equal(act().said, said);
    check();
    const after = JSON.stringify(toServer(d));
    d.undo();
    assert.equal(JSON.stringify(toServer(d)), before);
    d.redo();
    assert.equal(JSON.stringify(toServer(d)), after);
}

test('gym-map-layers-draft: the server\'s document comes back as it went in', () => {
    assert.deepEqual(toServer(draft(full())), full());
    assert.deepEqual(draft(full()).floor.climbing[0].points[2], [6, 6]);
});

test('gym-map-layers-draft: an old map is stored as before, and the builder has empty lists', () => {
    const old = { floors: [floor({ walls: [{ id: 'w', points: rect(1, 1, 4, 4) }] })] };
    const d = draft(old);
    assert.equal(JSON.stringify(toServer(d)), JSON.stringify(old));
    assert.deepEqual([d.floor.climbing, d.floor.mats, d.floor.stairs], [[], [], []]);
});

test('gym-map-layers-draft: climbing walls and mats are drawn without a name, changed and undone', () => {
    for (const [tool, name] of [['climbing', 'Climbing wall'], ['mats', 'Mats']]) {
        const d = draft({ floors: [floor()] });
        d.setTool(tool);
        assert.ok(d.drawsNow);
        tap(d, [1, 1], [5, 1], [5, 5]);
        undoable(d, () => d.addPoint({ p: [1, 1], kind: 'start' }), `${name} drawn`, () => assert.equal(d.floor[tool].length, 1));
        d.pick(tool, d.floor[tool][0].id);
        assert.deepEqual([d.shape.closed, d.shape.name], [true, name]);
        d.insertPoint(1, [3, 1]);
        assert.equal(d.shape.points.length, 4);
        undoable(d, () => d.removePoint(), 'Point removed', () => assert.equal(d.floor[tool][0].points.length, 3));
        undoable(d, () => d.remove(), `${name} deleted`, () => assert.equal(d.floor[tool].length, 0));
        assert.ok(!(tool in toServer(d).floors[0]), 'an empty list is left out');
    }
});

test('gym-map-layers-draft: a flat shape is refused in its own words', () => {
    const d = draft({ floors: [floor()] });
    d.setTool('mats');
    tap(d, [1, 1], [3, 1], [5, 1]);
    assert.equal(d.finish().refused, 'A climbing wall or a mat needs some room inside.');
});

test('gym-map-layers-draft: 100 of each on a floor, and their points count', () => {
    const hundred = make => Array.from({ length: 100 }, (_, i) => make(i));
    const area = i => ({ id: `a${i}`, points: rect(1, 1, 2, 2) });
    const d = draft({ floors: [floor({ climbing: hundred(area), mats: hundred(area), stairs: hundred(i => ({ ...stairs, id: `s${i}` })) })] });
    for (const [tool, said] of [['climbing', 'climbing walls'], ['mats', 'mats']]) {
        d.setTool(tool);
        assert.equal(tap(d, [1, 1]).refused, `A floor can have at most 100 ${said}.`);
    }
    assert.equal(d.addStairs([5, 5]).refused, 'A floor can have at most 100 stairs.');
    assert.equal(d.pointCount, 800);
});

test('gym-map-layers-draft: a wall\'s thickness, normal left out', () => {
    const d = draft(full());
    d.pick('wall', 'w');
    assert.deepEqual(d.setThickness('thick'), {});
    undoable(d, () => d.setThickness(null), 'Thickness changed', () => assert.ok(!('thickness' in toServer(d).floors[0].walls[0])));
    undoable(d, () => d.setThickness('thin'), 'Thickness changed', () => assert.equal(d.drawn().walls[0].thickness, 'thin'));
});

test('gym-map-layers-draft: stairs are put inside the floor and chosen, smaller on a small floor', () => {
    const d = draft({ floors: [floor()] });
    d.setTool('stairs');
    undoable(d, () => d.addStairs([30, -4]), 'Stairs put there', () => assert.equal(d.floor.stairs.length, 1));
    const { x, y, width, height, turn } = d.floor.stairs[0];
    assert.deepEqual([x, y, width, height, turn], [19, 1.8, 2, 3.6, 0]);
    const small = draft({ floors: [floor({ width: 2, height: 8 })] });
    small.addStairs([1, 1]);
    assert.deepEqual([small.tool, small.shape.stairs.width, small.shape.stairs.height], ['move', 1, 1.8]);
    undoable(small, () => small.remove(), 'Stairs deleted', () => assert.equal(small.floor.stairs.length, 0));
});
