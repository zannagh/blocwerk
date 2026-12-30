// The words under the photo while its holds are searched (live-recognition.js). No DOM; test/js/live-recognition-words.
import { BOX, OUTLINE } from './live-recognition-show.js';

const LEAVE = 'You can leave this page meanwhile.';
const holdsOf = n => n === 1 ? '1 hold' : `${n} holds`;

/**
 * The line for a show at `now`: `state` ('', 'done', 'lost', 'none'), `icon`, the words, the count, and how far the two bars
 * are (null: under way, nobody knows how far). `canEdit`: the viewer may go on with the holds.
 */
export function wordsFor(show, now, lost, canEdit = false) {
    const total = show.total, ended = show.endedAt !== null;
    const drawn = show.still ? show.plainPicture() : 0;
    const boxes = show.still ? (drawn >= BOX ? total : 0) : show.shown(BOX, now);
    const outlines = show.still ? (drawn >= OUTLINE ? total : 0) : show.shown(OUTLINE, now);
    const count = n => show.still ? { n: total, of: 'holds' } : { n, of: `of ${total}` };
    if (ended && !total) {
        return { state: 'none', icon: 'warn', say: 'No holds found on this photo', more: 'It may be too dark or blurred. Try one taken straight on, in good light.', count: null, bars: [0, 0] };
    }

    if (ended) {
        return { state: 'done', icon: 'done', say: `${holdsOf(total)} found`, more: canEdit ? 'You can add pull directions yourself.' : '', count: null, bars: [1, 1] };
    }

    const bars = [show.foundAt === null ? null : 1, total ? outlines / total : 0];
    if (lost) {
        return { state: 'lost', icon: 'warn', say: 'Connection lost', more: 'Trying again. Your photo is still being worked on.', count: null, bars };
    }

    if (!total || boxes < total) {
        return { state: '', icon: 'find', say: 'Looking for holds', more: LEAVE, count: total && !show.still ? { n: boxes, of: 'found' } : null, bars };
    }

    return outlines >= total && show.stage === 'Saving'
        ? { state: '', icon: 'outline', say: 'Saving the holds', more: LEAVE, count: count(outlines), bars }
        : { state: '', icon: 'outline', say: 'Tracing outlines', more: LEAVE, count: count(outlines), bars };
}

/** What a screen reader hears, once per step instead of with every count. */
export function spokenFor(show, lost) {
    if (show.endedAt !== null) {
        return show.total ? `Done. ${holdsOf(show.total)} to look over.` : 'No holds found on this photo.';
    }

    if (lost) {
        return 'Connection lost. Trying again.';
    }

    return show.total ? `${holdsOf(show.total)} found. Tracing the outlines.` : 'Looking for holds on your photo.';
}
