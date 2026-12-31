// The words under the photo while its holds are searched (live-recognition.js). No DOM; test/js/live-recognition-words.
import { BOX, OUTLINE, PULL } from './live-recognition-show.js';

const LEAVE = 'You can leave this page meanwhile.';
const holdsOf = n => n === 1 ? '1 hold' : `${n} holds`;
const volumesOf = n => n === 1 ? '1 volume' : `${n} volumes`;
/** What was found: the holds, and the volumes beside them where there are any (they are not counted as holds). */
const foundOf = show => show.volumes ? `${holdsOf(show.total)} and ${volumesOf(show.volumes)}` : holdsOf(show.total);

/** What the arrows at the end are worth: how many of those drawn are a guess or a "?". Nothing to say without one. */
function doubtOf({ unsure, none }) {
    const guess = unsure === 1 ? '1 arrow is a guess (dashed)' : `${unsure} arrows are a guess (dashed)`;
    const untold = `${none}${unsure ? '' : none === 1 ? ' pull direction' : ' pull directions'} could not be told (?)`;
    return !unsure && !none ? '' : `${[unsure && guess, none && untold].filter(Boolean).join(', ')}.`;
}

/** The holds the model has not answered for: the view is let go after a while, and the search for directions can fail. */
const answeredBy = show => show.shapes().filter(s => s.pull).length;
const missingIn = show => Math.max(0, show.directions - answeredBy(show));
const missingFor = show => {
    const n = missingIn(show);
    return !n ? '' : show.goesOn
        ? `Pull directions for ${holdsOf(n)} are still being worked out. Open the editor a little later to see those found.`
        : `Pull directions are still missing for ${holdsOf(n)}.`;
};

/** What is left to say under a finished photo: directions that are missing, then what the arrows on it are worth. */
function endOf(show, canEdit, marks) {
    const own = canEdit ? 'You can add pull directions yourself.' : '';
    return [missingFor(show), answeredBy(show) ? doubtOf(marks) : own].filter(Boolean).join(' ');
}

/**
 * The line for a show at `now`: `state` ('', 'done', 'lost', 'none'), `icon`, the words, the count, and how far the bars
 * are (null: under way, nobody knows how far); the third only where pull directions are suggested. `canEdit`: the viewer
 * may go on with the holds. `marks`: how many arrows are drawn as a guess, and how many as a "?".
 */
export function wordsFor(show, now, lost, canEdit = false, marks = { unsure: 0, none: 0 }) {
    const total = show.total, ended = show.endedAt !== null;
    const drawn = show.still ? show.plainPicture() : 0;
    const boxes = show.still ? (drawn >= BOX ? total : 0) : show.shown(BOX, now);
    const outlines = show.still ? (drawn >= OUTLINE ? total : 0) : show.shown(OUTLINE, now);
    const arrows = show.still ? (drawn >= PULL ? show.directions : 0) : show.shown(PULL, now);
    const count = (n, all = total) => show.still ? { n: all, of: 'holds' } : { n, of: `of ${all}` };
    if (ended && !total) {
        return { state: 'none', icon: 'warn', say: 'No holds found on this photo', more: 'It may be too dark or blurred. Try one taken straight on, in good light.', count: null, bars: [0, 0] };
    }

    if (ended) {
        const bars = show.directions ? [1, 1, 1 - missingIn(show) / show.directions] : [1, 1];
        return { state: 'done', icon: 'done', say: `${foundOf(show)} found`, more: endOf(show, canEdit, marks), count: null, bars };
    }

    const bars = [show.foundAt === null ? null : 1, total ? outlines / total : 0];
    if (show.directions) {
        bars.push(arrows / show.directions);
    }

    if (lost) {
        return { state: 'lost', icon: 'warn', say: 'Connection lost', more: 'Trying again. Your photo is still being worked on.', count: null, bars };
    }

    if (!total || boxes < total) {
        return { state: '', icon: 'find', say: 'Looking for holds', more: LEAVE, count: total && !show.still ? { n: boxes, of: 'found' } : null, bars };
    }

    if (outlines >= total && show.directions) {
        return { state: '', icon: 'pull', say: 'Finding pull directions', more: LEAVE, count: count(arrows, show.directions), bars };
    }

    return outlines >= total && show.stage === 'Saving'
        ? { state: '', icon: 'outline', say: 'Saving the holds', more: LEAVE, count: count(outlines), bars }
        : { state: '', icon: 'outline', say: 'Tracing outlines', more: LEAVE, count: count(outlines), bars };
}

/** What a screen reader hears, once per step instead of with every count. */
export function spokenFor(show, lost) {
    if (show.endedAt !== null) {
        const missing = missingFor(show);
        return !show.total ? 'No holds found on this photo.' : `${missing ? '' : 'Done. '}${foundOf(show)} to look over.${missing && ` ${missing}`}`;
    }

    if (lost) {
        return 'Connection lost. Trying again.';
    }

    if (show.directions) {
        return `${foundOf(show)} found. Finding pull directions.`;
    }

    return show.total ? `${foundOf(show)} found. Tracing the outlines.` : 'Looking for holds on your photo.';
}
