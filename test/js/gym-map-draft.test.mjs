// gym-map-draft.js with gym-map-naming.js, -steps.js and -form.js: each method, its undo, the limits and the two forms.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Draft, toServer } from '../../src/Blocwerk.Web/wwwroot/js/gym-map-draft.js';

const rect = (x, y, u, v) => [[x, y], [u, y], [u, v], [x, v]].map(([a, b]) => ({ x: a, y: b }));
const floor = (id, name, more) => ({ id, name, width: 20, height: 10, walls: [], sections: [], labels: [], ...more });
const gym = [{ id: 'slab', name: 'Slab', boulders: 2 }, { id: 'cave', name: 'Cave', boulders: 0 }, { id: 'roof', name: 'Roof', boulders: 0 }];
const server = () => ({
    floors: [
        floor('g', 'Ground', {
            outline: rect(0, 0, 20, 10),
            walls: [{ id: 'w', points: [{ x: 1, y: 1 }, { x: 1, y: 5 }] }],
            sections: [{ id: 'slab', points: rect(2, 2, 6, 6) }, { id: 'cave', name: 'Grotto', points: rect(8, 2, 12, 6) }],
            labels: [{ id: 'l', text: 'Bar', x: 15, y: 5 }],
        }),
        floor('u', 'Upstairs'),
    ],
});

function draft(document = server()) {
    const changes = [];
    const made = new Draft(document, { sections: gym, changed: () => changes.push(1) });
    return { d: made, changes };
}

const tap = (d, ...points) => points.map(p => d.addPoint({ p, kind: '' })).at(-1);

/* Does it, checks it, takes it back to what it was and does it again. */
function undoable(d, act, check) {
    const before = JSON.stringify(toServer(d));
    assert.ok(act().said, 'the change is told');
    check();
    const after = JSON.stringify(toServer(d));
    d.undo();
    assert.equal(JSON.stringify(toServer(d)), before);
    d.redo();
    assert.equal(JSON.stringify(toServer(d)), after);
}

test('gym-map-draft: the server\'s document comes back as it went in', () => {
    const { d, changes } = draft();
    assert.deepEqual(toServer(d), server());
    assert.deepEqual(d.floor.outline[2], [20, 10]);
    assert.equal(changes.length, 0);
});

test('gym-map-draft: an empty map starts with a floor', () => {
    assert.equal(draft({ floors: [] }).d.floor.name, 'Ground floor');
});

test('gym-map-draft: a name is the draft\'s own or the one of now, and only a different one is stored', () => {
    const { d } = draft();
    assert.deepEqual(d.drawn().sections.map(s => [s.name, s.lines[0][0]]), [['Slab', '2 boulders'], ['Grotto', '0 boulders']]);
    d.pick('section', 'cave');
    const question = d.rename();
    assert.equal(question.value, 'Grotto');
    undoable(d, () => d.saveName(question, ' Cave '), () => assert.ok(!('name' in toServer(d).floors[0].sections[1])));
    assert.equal(d.saveName(question, 'slab').refused, 'There is a section “slab” already');
    assert.ok(d.saveName(question, 'ROOF').refused, 'a section off the map has its name too');
    assert.ok(d.saveName(question, 'x'.repeat(65)).refused);
    assert.ok(d.saveName(question, '  ').refused);
});

test('gym-map-draft: an outline and a wall line are drawn, point by point back and forth', () => {
    const { d, changes } = draft();
    d.showFloor('u');
    d.setTool('outline');
    tap(d, [1, 1], [9, 1], [9, 9]);
    d.undo();
    assert.equal(d.drawing.points.length, 2);
    d.redo();
    assert.equal(changes.length, 0, 'a drawing is not the document');
    undoable(d, () => d.addPoint({ p: [1, 1], kind: 'start' }), () => assert.equal(d.floor.outline.length, 3));
    assert.deepEqual(d.chosen, { kind: 'outline' });
    assert.equal(changes.length, 3);
    undoable(d, () => d.redrawOutline(), () => assert.equal(d.floor.outline, null));
    d.setTool('wall');
    tap(d, [-3, 2], [30, 2]);
    undoable(d, () => d.finish(), () => assert.deepEqual(d.floor.walls[0].points, [[0, 2], [20, 2]]));
});

test('gym-map-draft: lines that would cross are refused', () => {
    const { d } = draft();
    d.showFloor('u');
    d.setTool('section');
    assert.ok(tap(d, [0, 0], [4, 4], [4, 0], [0, 4]).refused);
    assert.ok(d.finish().asks, 'three points are left, and they close');
    d.drawing.points = [[0, 0], [4, 4], [4, 0], [0, 4]];
    assert.ok(d.finish().refused);
});

test('gym-map-draft: a drawn section takes a new name or a section that is off the map', () => {
    const { d } = draft();
    d.setTool('section');
    tap(d, [13, 1], [18, 1], [18, 8]);
    const question = d.finish();
    assert.deepEqual(question.offMap, [{ id: 'roof', name: 'Roof', boulders: 0 }]);
    assert.ok(d.saveName(question, 'Cave').said, 'Cave is called Grotto here, so its old name is free');
    d.undo();
    undoable(d, () => d.saveName(question, 'Arch'), () => assert.equal(d.floor.sections.at(-1).name, 'Arch'));
    d.undo();
    undoable(d, () => d.place('roof', question.points), () => assert.deepEqual(d.offMap(), []));
});

test('gym-map-draft: a section with boulders asks and may only leave the map; the rest is deleted', () => {
    const { d } = draft();
    d.pick('section', 'slab');
    assert.deepEqual(d.remove(), { asks: 'delete', id: 'slab', name: 'Slab', boulders: 2 });
    undoable(d, () => d.takeOffMap('slab'), () => assert.ok(d.offMap().some(s => s.id === 'slab')));
    // One the gym has without a boulder is deleted at once.
    d.pick('section', 'cave');
    assert.equal(d.remove().said, 'Grotto deleted');
    assert.deepEqual(d.offMap().map(x => x.id), ['slab', 'roof']);
    d.setTool('section');
    tap(d, [14, 2], [18, 2], [18, 6]);
    d.saveName(d.finish(), 'Arch');
    d.pick('section', d.floor.sections.at(-1).id);
    assert.equal(d.remove().said, 'Arch deleted');
    d.pick('wall', 'w');
    undoable(d, () => d.remove(), () => assert.equal(d.floor.walls.length, 0));
    d.pick('label', 'l');
    undoable(d, () => d.remove(), () => assert.equal(d.floor.labels.length, 0));
});

test('gym-map-draft: labels are added inside the floor and changed', () => {
    const { d } = draft();
    undoable(d, () => d.saveName(d.askLabel([99, -1]), 'Desk'), () => assert.deepEqual(d.floor.labels[1].at, [20, 0]));
    d.pick('label', 'l');
    undoable(d, () => d.saveName(d.rename(), 'Café'), () => assert.equal(d.floor.labels[0].text, 'Café'));
});

test('gym-map-draft: points are added and removed, not below a shape\'s least', () => {
    const { d } = draft();
    d.pick('section', 'slab');
    undoable(d, () => d.insertPoint(1, [4, 2]), () => assert.equal(d.shape.points.length, 5));
    d.pick('section', 'slab');
    d.point = 1;
    undoable(d, () => d.removePoint(), () => assert.equal(d.shape.points.length, 4));
    d.shape.points.pop();
    d.point = 0;
    assert.deepEqual(d.removePoint(), {});
});

test('gym-map-draft: floors are added, renamed, put in order and deleted', () => {
    const { d } = draft();
    undoable(d, () => d.saveName(d.addFloor(), 'Loft'), () => assert.deepEqual([d.floor.name, d.tool], ['Loft', 'outline']));
    assert.equal(d.saveName(d.addFloor(), 'ground').refused, 'Two floors can\'t have the same name.');
    undoable(d, () => d.saveName(d.renameFloor('u'), 'Top'), () => assert.equal(d.document.floors[1].name, 'Top'));
    undoable(d, () => d.moveFloorUp('u'), () => assert.equal(d.document.floors[0].id, 'u'));
    assert.equal(d.removeFloor('g').refused, 'Delete or move its 2 sections first');
    undoable(d, () => d.removeFloor('u'), () => assert.equal(d.document.floors.length, 2));
});

test('gym-map-draft: another document takes the draft\'s place in one step', () => {
    const { d } = draft();
    undoable(d, () => d.replace({ floors: [floor('n', 'New')] }, 'Their map'), () => assert.equal(d.floor.name, 'New'));
});

test('gym-map-draft: a tool change drops the unfinished drawing, letting go drops the choice', () => {
    const { d } = draft();
    d.setTool('wall');
    tap(d, [3, 3]);
    assert.equal(d.setTool('move').said, 'The unfinished drawing is gone');
    d.pick('wall', 'w');
    d.letGo();
    assert.equal(d.chosen, null);
});

test('gym-map-draft: the server\'s limits, with its sentences', () => {
    const times = n => Array.from({ length: n }, (_, i) => i);
    const { d } = draft({
        floors: times(20).map(i => floor(`f${i}`, `${i}`, {
            walls: times(100).map(n => ({ id: `w${n}`, points: [] })),
            labels: times(100).map(n => ({ id: `l${n}`, text: 'a', x: 0, y: 0 })),
        })),
    });
    const long = times(200).map(i => [i / 100, 0]);
    assert.equal(d.addFloor().refused, 'A map needs at least one floor and at most 20.');
    assert.equal(d.askLabel([1, 1]).refused, 'A floor can have at most 100 labels.');
    d.setTool('wall');
    assert.equal(tap(d, [1, 1]).refused, 'A floor can have at most 100 wall lines.');
    d.setTool('section');
    d.drawing = { points: long, gone: [] };
    assert.equal(tap(d, [5, 5]).refused, 'A shape can have at most 200 points.');
    d.floor.outline = long;
    d.setTool('outline');
    assert.equal(d.insertPoint(1, [0, 0]).refused, 'A shape can have at most 200 points.');
    assert.ok(d.saveName({ of: 'floor' }, 'x'.repeat(41)).refused);
    assert.ok(d.saveName({ of: 'label' }, 'x'.repeat(41)).refused);
});

test('gym-map-draft: 100 steps are kept', () => {
    const { d } = draft();
    for (let i = 0; i < 105; i++) {
        d.saveName(d.renameFloor('u'), `Floor ${i}`);
    }
    assert.equal(d.undos.length, 100);
});

test('gym-map-draft: while something is dragged the stored map is the one before; revert and keep end it', () => {
    const { d, changes } = draft();
    d.begin();
    d.floor.labels[0].at = [1, 1];
    assert.equal(toServer(d).floors[0].labels[0].x, 15);
    d.revert();
    assert.deepEqual([d.floor.labels[0].at, changes.length, d.canUndo], [[15, 5], 0, false]);
    d.begin();
    assert.deepEqual(d.keep('Nothing'), {});
    d.begin();
    d.floor.labels[0].at = [1, 1];
    assert.deepEqual([d.keep('Moved').said, changes.length, toServer(d).floors[0].labels[0].x], ['Moved', 1, 1]);
});

const SAME = 'Two points can\'t be in the same place.';

test('gym-map-draft: no two points of a shape in one place, and a closed one needs room inside', () => {
    const { d } = draft();
    d.setTool('section');
    tap(d, [14, 2], [18, 2]);
    assert.equal(tap(d, [14, 2]).refused, SAME);
    tap(d, [16, 2]);
    assert.equal(d.finish().refused, 'A section needs some room inside.');
    d.setTool('wall');
    tap(d, [14, 4], [15, 4], [16, 4]);
    assert.equal(d.finish().said, 'Wall line drawn');
    d.pick('section', 'slab');
    assert.equal(d.insertPoint(1, [2, 2]).refused, SAME);
    d.shape.points.splice(1, 3, [4, 4], [8, 8], [6, 6.1]);
    d.shape.points[3] = [9, 2];
    d.point = 3;
    assert.equal(d.removePoint().refused, 'A section needs some room inside.');
});

test('gym-map-draft: the map\'s sections and points are counted as the server does', () => {
    const { d } = draft();
    const square = [[0, 0], [1, 0], [1, 1]];
    d.floor.sections.push(...Array.from({ length: 198 }, (_, i) => ({ id: `s${i}`, name: `S${i}`, points: null })));
    assert.equal(d.saveName({ of: 'section', points: square }, 'One more').refused, 'The map can have at most 200 sections.');
    assert.equal(d.place('roof', square).refused, 'The map can have at most 200 sections.');
    assert.ok(d.place('slab', square).said, 'one that is on the map takes no room');
    d.document.floors[0].walls = Array.from({ length: 15 }, (_, i) => ({ id: `w${i}`, points: Array(200).fill([1, 1]) }));
    d.setTool('wall');
    assert.equal(tap(d, [3, 3]).refused, 'The map can have at most 3000 points.');
    d.pick('section', 'slab');
    assert.equal(d.insertPoint(1, [2, 0]).refused, 'The map can have at most 3000 points.');
});

test('gym-map-draft: a floor without a drawn section goes, and its sections stay off the map', () => {
    const { d } = draft();
    d.takeOffMap('slab');
    assert.equal(d.removeFloor('g').refused, 'Delete or move its 1 section first');
    d.takeOffMap('cave');
    d.showFloor('u');
    undoable(d, () => d.removeFloor('g'), () => assert.deepEqual(d.offMap().map(x => x.id), ['slab', 'cave', 'roof']));
});

test('gym-map-draft: a map without a floor, put in its place, has one to draw on', () => {
    const { d } = draft();
    d.replace({ floors: [] }, 'Theirs');
    assert.equal(d.drawn().name, 'Ground floor');
});

test('gym-map-draft: while a drag is on, nothing else changes the map', () => {
    const { d } = draft();
    d.takeOffMap('cave');
    d.begin();
    d.floor.labels[0].at = [1, 1];
    assert.deepEqual([d.undo(), d.redo(), d.takeOffMap('slab')], [{}, {}, {}]);
    assert.equal(d.keep('Label moved').said, 'Label moved');
    d.undo();
    d.undo();
    assert.deepEqual(toServer(d), server());
});

test('gym-map-draft: a wall line may end where it began, and nothing else may be twice', () => {
    const { d } = draft();
    d.setTool('wall');
    tap(d, [3, 8], [5, 8], [5, 9]);
    assert.ok(tap(d, [5, 8]).refused);
    assert.equal(tap(d, [3, 8]).said, 'Wall line drawn');
    assert.deepEqual(toServer(d).floors[0].walls[1].points.map(p => [p.x, p.y]), [[3, 8], [5, 8], [5, 9], [3, 8]]);
    tap(d, [1, 1], [2, 1], [2, 2]);
    assert.equal(d.addPoint({ p: [1, 1], kind: 'start' }).said, 'Wall line drawn');
});

test('gym-map-draft: a deleted section of the gym is listed, its name is free, and undo takes it back', () => {
    const { d } = draft();
    undoable(d, () => d.removeSection('slab', 'cave'), () => {
        assert.deepEqual(toServer(d).removed, [{ sectionId: 'slab', moveTo: 'cave' }]);
        assert.deepEqual(d.offMap().map(x => x.id), ['roof']);
        assert.deepEqual(d.targets('roof').map(x => [x.name, x.floor]), [['Grotto', 'Ground']]);
    });
    d.pick('section', 'cave');
    assert.equal(d.remove().refused, 'Boulders can\'t move to a section that is removed as well.');
    d.setTool('section');
    tap(d, [14, 2], [18, 2], [18, 6]);
    assert.equal(d.saveName(d.finish(), 'Slab').said, 'Slab added');
    d.undo();
    d.undo();
    assert.ok(!('removed' in toServer(d)));
    assert.equal(draft({ ...server(), removed: [{ sectionId: 'roof' }] }).d.offMap().map(x => x.id).join(), '');
});

test('gym-map-draft: another map takes the draft\'s place as one step, or anew without any', () => {
    const { d, changes } = draft();
    const other = server();
    other.floors[0].sections = [{ id: 'slab', name: 'Slab', points: rect(1, 1, 3, 3) }];
    undoable(d, () => d.replace(other, 'Back'), () => assert.ok(!('name' in toServer(d).floors[0].sections[0])));
    const told = changes.length;
    d.load(server());
    assert.deepEqual([d.canUndo, d.canRedo, changes.length], [false, false, told]);
    assert.deepEqual(toServer(d), server());
});
