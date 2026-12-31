// The live view of a hold search without its canvas: shapes, the order and pace of the show, and the words
// (live-recognition-shapes.js, -show.js, -words.js). Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { POINTS, evenly, holdOf, matchRing, meltRing } from '../../src/Blocwerk.Web/wwwroot/js/live-recognition-shapes.js';
import { BOX, OUTLINE, PULL, createShow } from '../../src/Blocwerk.Web/wwwroot/js/live-recognition-show.js';
import { createArrows } from '../../src/Blocwerk.Web/wwwroot/js/live-recognition-arrows.js';
import { spokenFor, wordsFor } from '../../src/Blocwerk.Web/wwwroot/js/live-recognition-words.js';

const square = [[0, 0], [10, 0], [10, 10], [0, 10]];
const near = (a, b, within = 1e-6) => assert.ok(Math.hypot(a[0] - b[0], a[1] - b[1]) <= within, `${a} is not ${b}`);
const sent = (id, x = .5, y = .5, more = {}) => ({ id, x, y, w: .1, h: .08, v: false, t: false, s: null, i: null, c: null, ...more });
const traced = (id, x, y, more = {}) => sent(id, x, y, { t: true, s: [-.05, -.04, .05, -.04, 0, .04], c: 'red', ...more });
const pulled = (id, x, y, m = 'sure') => traced(id, x, y, { p: [0, .05], m });
const update = (stage, total, holds, directions = 0, goesOn = false) => ({ stage, total, directions, goesOn, shapes: holds.map(h => holdOf(h, 1000, 800)) });
const many = (n, make) => Array.from({ length: n }, (_, i) => make(i, (i % 40) / 40, Math.floor(i / 40) / 40));

/** Runs the show from `from` to `to` in frames; answers the ids whose outline was finished meanwhile. */
function play(show, from, to) {
    const finished = [];
    for (let now = from; now <= to; now += 16) {
        finished.push(...show.advance(now).outlined.map(s => s.id));
    }

    return finished;
}

test('points are spread evenly along a ring, from its first point', () => {
    const ring = evenly(square, 8);
    [[0, 0], [5, 0], [10, 0], [10, 5], [10, 10], [5, 10], [0, 10], [0, 5]].forEach((p, i) => near(ring[i], p));
});

test('an outline drawn the other way round and started elsewhere still lies point on point with its box', () => {
    const box = evenly(square), turned = [[10, 10], [10, 0], [0, 0], [0, 10]];
    matchRing(box, turned).forEach((p, i) => near(p, box[i], 1e-6));
});

test('the change starts as the box and ends as the outline, also where the outline has a bay', () => {
    const bay = [[0, 0], [10, 0], [10, 10], [5, 2], [0, 10]], from = evenly(square), to = matchRing(from, bay);
    meltRing(from, to, 0).forEach((p, i) => near(p, from[i]));
    meltRing(from, to, 1).forEach((p, i) => near(p, to[i]));
});

test('a hold comes in photo pixels, with its inner rings; one without an outline is a circle', () => {
    const hold = holdOf(traced(3, .5, .5, { i: [[-.01, -.01, .01, -.01, 0, .01]] }), 1000, 800);
    assert.deepEqual(hold.box, [450, 368, 550, 432]);
    near(hold.rings[0][0], [450, 368]);
    assert.equal(hold.rings.length, 2);
    const circle = holdOf(sent(4), 1000, 800);
    assert.equal(circle.rings.length, 1);
    assert.equal(circle.rings[0].length, POINTS);
    circle.rings[0].forEach(p => assert.ok(Math.abs(Math.hypot(p[0] - 500, p[1] - 400) - 50) < 1e-6));
});

test('boxes land first, then each outline; every outline is finished once', () => {
    const show = createShow();
    show.receive(update('Outlining', 3, [sent(0), sent(1, .2), sent(2, .8)]), 0);
    assert.equal(show.shown(BOX, 0), 0);
    assert.deepEqual(play(show, 0, 1200), []);
    assert.equal(show.shown(BOX, 1200), 3);
    assert.equal(show.picture(1200).waiting.length, 3);

    show.receive(update('Outlining', 3, [traced(2, .8), traced(0)]), 1200);
    show.receive(update('Outlining', 3, [traced(2, .8)]), 1210); // sent again after a lost answer
    assert.deepEqual(play(show, 1200, 3000).sort(), [0, 2]);
    assert.equal(show.shown(OUTLINE, 3000), 2);
    assert.equal(show.endedAt, null);
});

for (const count of [1, 400, 1200]) {
    test(`a result that comes all at once is shown in full and soon over: ${count} holds`, () => {
        const show = createShow();
        show.receive(update('Done', count, many(count, traced)), 0);
        play(show, 0, 200);
        assert.equal(show.endedAt, null);
        play(show, 200, 1500);
        assert.ok(show.endedAt !== null && show.endedAt <= 1080, `ended at ${show.endedAt}`);
        assert.equal(show.outlined().length, count);
    });
}

test('however many pieces wait, the show is never more than about a second behind', () => {
    const show = createShow();
    show.receive(update('Outlining', 1200, many(1200, sent)), 0);
    play(show, 0, 1150);
    assert.equal(show.busy(), false);
});

test('somebody who comes back sees what is there at once, and the rest as it comes', () => {
    const show = createShow();
    show.receive(update('Outlining', 2, [traced(0), sent(1, .2)]), 0, true);
    assert.equal(show.busy(), false);
    assert.deepEqual([show.shown(BOX, 0), show.shown(OUTLINE, 0)], [2, 1]);
    show.receive(update('Done', 2, [traced(1, .2)]), 10);
    assert.equal(show.busy(), true);
});

test('without outlines every hold ends as its circle', () => {
    const show = createShow();
    show.receive(update('Outlining', 2, [sent(0), sent(1, .2)]), 0);
    show.receive(update('Done', 2, []), 1000);
    play(show, 1000, 3000);
    assert.equal(show.outlined().length, 2);
    assert.notEqual(show.endedAt, null);
});

test('volumes are drawn but not counted', () => {
    const show = createShow();
    show.receive(update('Done', 1, [traced(0), traced(1, .2, .2, { v: true })]), 0);
    play(show, 0, 2000);
    assert.equal(show.outlined().length, 2);
    assert.equal(show.shown(OUTLINE, 2000), 1);
    assert.equal(wordsFor(show, 2000, false).say, '1 hold and 1 volume found');
});

test('reduced motion: two plain pictures, and no movement in between', () => {
    const show = createShow({ still: true });
    assert.equal(show.plainPicture(), 0);
    show.receive(update('Outlining', 2, [sent(0), sent(1, .2)]), 0);
    assert.deepEqual([show.plainPicture(), show.busy()], [BOX, false]);
    show.receive(update('Outlining', 2, [traced(0)]), 10);
    assert.equal(show.plainPicture(), BOX);
    assert.deepEqual(wordsFor(show, 10, false).count, { n: 2, of: 'holds' });
    show.receive(update('Saving', 2, [traced(1, .2)]), 20);
    assert.equal(show.plainPicture(), OUTLINE);
});

test('the words follow what is on the photo, not what the server knows', () => {
    const show = createShow();
    const say = (now, lost = false) => wordsFor(show, now, lost);
    assert.deepEqual([say(0).say, say(0).count, say(0).bars], ['Looking for holds', null, [null, 0]]);
    show.receive(update('Outlining', 2, [sent(0), sent(1, .2)]), 0);
    assert.deepEqual(say(0).count, { n: 0, of: 'found' });
    play(show, 0, 1000);
    assert.deepEqual([say(1000).say, say(1000).count], ['Tracing outlines', { n: 0, of: 'of 2' }]);
    assert.equal(say(1000, true).state, 'lost');
    show.receive(update('Saving', 2, [traced(0), traced(1, .2)]), 1000);
    assert.equal(say(1000).say, 'Tracing outlines');
    play(show, 1000, 3000);
    assert.equal(say(3000).say, 'Saving the holds');
    show.receive(update('Done', 2, []), 3000);
    show.advance(3000);
    assert.deepEqual([say(3000).state, say(3000).say, say(3000).bars], ['done', '2 holds found', [1, 1]]);
    assert.equal(say(3000).more, '');
    assert.equal(wordsFor(show, 3000, false, true).more, 'You can add pull directions yourself.');
    assert.equal(spokenFor(show, false), 'Done. 2 holds to look over.');
});

test('a suggested direction is a unit vector on the photo, whatever its shape', () => {
    const { pull } = holdOf(traced(1, .5, .5, { p: [.04, .05], m: 'unsure' }), 1000, 800);
    near([pull.x, pull.y], [Math.SQRT1_2, Math.SQRT1_2]);
    assert.equal(pull.mark, 'unsure');
    assert.equal(holdOf(traced(1, .5, .5), 1000, 800).pull, null);
});

test('the arrows come after the outlines, once each, and only then is it over', () => {
    const show = createShow(), say = now => wordsFor(show, now, false);
    show.receive(update('Outlining', 3, many(3, traced)), 0);
    play(show, 0, 3000);
    show.receive(update('Directing', 3, [], 2), 3000);
    assert.deepEqual([say(3000).say, say(3000).count, say(3000).bars], ['Finding pull directions', { n: 0, of: 'of 2' }, [1, 1, 0]]);
    assert.equal(spokenFor(show, false), '3 holds found. Finding pull directions.');
    show.receive(update('Directing', 3, [pulled(0, 0, 0)], 2), 3010);
    assert.deepEqual(show.picture(3300).moving.map(m => m.level), [PULL]);
    assert.deepEqual(show.advance(3600).directed.map(s => s.id), [0]);
    assert.deepEqual([show.shown(PULL, 3600), show.outlined().length, show.endedAt], [1, 3, null]);
    show.receive(update('Done', 3, [pulled(1, .1, 0, 'none')], 2), 3600);
    play(show, 3600, 5000);
    assert.equal(show.directed().length, 2);
    assert.deepEqual([say(5000).state, say(5000).more, say(5000).bars], ['done', '', [1, 1, 1]]);
});

test('the end says what the arrows on the photo are worth, and nothing when none is in doubt', () => {
    const show = createShow({ still: true });
    show.receive(update('Done', 2, [pulled(0, .1, .1, 'unsure'), pulled(1, .5, .5)], 2), 0);
    show.advance(0);
    const more = (unsure, none) => wordsFor(show, 0, false, true, { unsure, none }).more;
    assert.equal(more(0, 0), '');
    assert.equal(more(1, 0), '1 arrow is a guess (dashed).');
    assert.equal(more(0, 1), '1 pull direction could not be told (?).');
    assert.equal(more(2, 2), '2 arrows are a guess (dashed), 2 could not be told (?).');
});

test('directions that did not come in time do not read as finished', () => {
    const show = createShow({ still: true }), end = canEdit => wordsFor(show, 0, false, canEdit, { unsure: 1, none: 0 });
    show.receive(update('Done', 4, [pulled(0, .1, .1, 'unsure'), ...many(4, traced).slice(1)], 4), 0);
    show.advance(0);
    assert.deepEqual(end(true).bars, [1, 1, .25]);
    assert.equal(end(true).more, 'Pull directions are still missing for 3 holds. 1 arrow is a guess (dashed).');
    assert.equal(spokenFor(show, false), '4 holds to look over. Pull directions are still missing for 3 holds.');
});

test('no direction at all in time is said too, with what the viewer can do', () => {
    const show = createShow({ still: true }), end = canEdit => wordsFor(show, 0, false, canEdit);
    show.receive(update('Done', 2, many(2, traced), 1), 0);
    show.advance(0);
    assert.deepEqual(end(false).bars, [1, 1, 0]);
    assert.equal(end(false).more, 'Pull directions are still missing for 1 hold.');
    assert.equal(end(true).more, 'Pull directions are still missing for 1 hold. You can add pull directions yourself.');
});

test('directions the server still works on are not missing, and not promised either', () => {
    const show = createShow({ still: true }), end = marks => wordsFor(show, 0, false, true, marks);
    show.receive(update('Done', 3, many(3, traced), 3, true), 0);
    show.advance(0);
    assert.equal(end().more, 'Pull directions for 3 holds are still being worked out. Open the editor a little later to see those found. You can add pull directions yourself.');
    show.receive(update('Done', 3, [pulled(0, .1, .1, 'unsure'), pulled(1, .5, .5)], 3, true), 0);
    assert.equal(end({ unsure: 1, none: 0 }).more, 'Pull directions for 1 hold are still being worked out. Open the editor a little later to see those found. 1 arrow is a guess (dashed).');
    assert.equal(spokenFor(show, false), '3 holds to look over. Pull directions for 1 hold are still being worked out. Open the editor a little later to see those found.');
});

test('only marks that are drawn are counted, not those left out for want of room', () => {
    const { shapes } = update('Done', 4, [
        pulled(0, .2, .2, 'unsure'), pulled(1, .5, .2, 'none'), pulled(2, .8, .2),
        pulled(3, .2, .95, 'unsure'), pulled(4, .5, .95, 'none'),   // at the photo's lower edge
    ]);
    assert.deepEqual(createArrows(n => n, { width: 1000, height: 800 }).marks(shapes), { unsure: 1, none: 1 });
});

test('with directions reduced motion has a third plain picture, at the end', () => {
    const show = createShow({ still: true });
    show.receive(update('Directing', 1, [pulled(0, .5, .5)], 1), 0);
    assert.equal(show.plainPicture(), OUTLINE);
    show.receive(update('Done', 1, [], 1), 10);
    assert.equal(show.plainPicture(), PULL);
});

test('a photo without holds says so', () => {
    const show = createShow();
    show.receive(update('Done', 0, []), 0);
    show.advance(0);
    assert.equal(wordsFor(show, 0, false).state, 'none');
    assert.equal(spokenFor(show, false), 'No holds found on this photo.');
});

test('the found line names the volumes beside the holds, and only where there are some', () => {
    const show = createShow({ still: true });
    show.receive(update('Outlining', 2, [sent(0), sent(1, .2), sent(2, .4, .4, { v: true })]), 0);
    assert.equal(spokenFor(show, false), '2 holds and 1 volume found. Tracing the outlines.');
    show.receive(update('Done', 2, [sent(3, .6, .6, { v: true })]), 10);
    show.advance(10);
    assert.equal(wordsFor(show, 10, false).say, '2 holds and 2 volumes found');
    assert.equal(spokenFor(show, false), 'Done. 2 holds and 2 volumes to look over.');
});
