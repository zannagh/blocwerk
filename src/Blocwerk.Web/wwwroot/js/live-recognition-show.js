// What the live view of a hold search shows when (live-recognition.js): turns the pieces that arrive into boxes,
// outlines and arrows, one after the other, and never falls far behind the results. No DOM; test/js/live-recognition-show.

export const BOX = 1, OUTLINE = 2, PULL = 3;

const LENGTH = { [BOX]: 430, [OUTLINE]: 620, [PULL]: 460 };  // milliseconds one of them takes
const SLOT = 34;                                // between the start of one and of the next
const LAG = 1100, LAG_AT_END = 800;             // the show may be this far behind the results, not more

/** One attempt at one photo. `now` is the show's own clock in milliseconds; it stands still while the page is hidden. */
export function createShow({ still = false } = {}) {
    const holds = new Map();
    let stage = 'Detecting', total = 0, directions = 0, goesOn = false, slot = 0, foundAt = null, endedAt = null;

    const done = () => stage === 'Done';
    const all = () => [...holds.values()];
    const counted = () => all().filter(h => !h.shape.volume);

    function plan(hold, level, now, atOnce) {
        hold.planned = level;
        if (atOnce) {
            [hold.level, hold.steps] = [level, []];
            return;
        }

        slot = Math.max(now, slot + SLOT);
        const start = Math.max(slot, hold.free);
        hold.steps.push({ level, start, length: LENGTH[level] });
        hold.free = start + LENGTH[level];
    }

    /** Everything still to be shown is squeezed towards `now` until it ends in time; what is moving keeps its place. */
    function hurry(now, limit) {
        const end = all().reduce((last, h) => h.steps.length ? Math.max(last, h.free) : last, now);
        if (end - now <= limit) {
            return;
        }

        const f = limit / (end - now), pull = t => now + (t - now) * f;
        for (const h of holds.values()) {
            h.steps.forEach(step => { step.start = pull(step.start); step.length *= f; });
            h.free = h.free > now ? pull(h.free) : h.free;
        }

        slot = Math.max(now, pull(slot));
    }

    /**
     * Pieces from the server; one that came before is replaced, never shown twice. `atOnce`: they are taken over without
     * playing them, for somebody who comes back to a search that is under way.
     */
    function receive({ stage: next, total: found, directions: wanted = 0, goesOn: more = false, shapes }, now, atOnce = false) {
        [stage, total, directions, goesOn] = [next, found, wanted, more];
        const byPlace = shapes.map(shape => {
            const hold = holds.get(shape.id) ?? { level: 0, planned: 0, steps: [], free: 0 };
            hold.shape = shape;
            holds.set(shape.id, hold);
            return hold;
        }).sort((a, b) => a.shape.x + a.shape.y - b.shape.x - b.shape.y);
        if (foundAt === null && stage !== 'Detecting') {
            foundAt = atOnce ? -Infinity : now;
        }

        const skip = atOnce || still;
        byPlace.filter(h => h.planned < BOX).forEach(h => plan(h, BOX, now, skip));
        // Where nothing was traced (outlines are switched off), every hold is the circle it is stored as.
        (done() ? all() : byPlace).filter(h => h.planned < OUTLINE && (h.shape.traced || done())).forEach(h => plan(h, OUTLINE, now, skip));
        byPlace.filter(h => h.planned === OUTLINE && h.shape.pull).forEach(h => plan(h, PULL, now, skip));
        if (!skip) {
            hurry(now, done() ? LAG_AT_END : LAG);
        }
    }

    /** Moves on to `now`; answers the holds whose outline or arrow is finished since the last call, to be drawn for good. */
    function advance(now) {
        const outlined = [], directed = [];
        for (const h of holds.values()) {
            while (h.steps.length && now >= h.steps[0].start + h.steps[0].length) {
                h.level = h.steps.shift().level;
                if (h.level > BOX) {
                    (h.level === OUTLINE ? outlined : directed).push(h.shape);
                }
            }
        }

        if (done() && endedAt === null && all().every(h => !h.steps.length)) {
            endedAt = now;
        }

        return { outlined, directed };
    }

    /** What to draw at `now` besides the finished outlines and arrows: the boxes that wait, and what moves with how far it is. */
    function picture(now) {
        const waiting = [], moving = [];
        for (const h of holds.values()) {
            const step = h.steps[0];
            if (step && now >= step.start) {
                moving.push({ shape: h.shape, level: step.level, p: (now - step.start) / step.length });
            } else if (h.level === BOX) {
                waiting.push(h.shape);
            }
        }

        return { waiting, moving };
    }

    /** How many holds (volumes are not counted) have their box, outline or arrow on the photo; one that is half way there counts. */
    function shown(level, now) {
        const landed = step => step && step.level >= level && now > step.start + step.length * .5;
        return counted().filter(h => h.level >= level || landed(h.steps[0])).length;
    }

    /** With reduced motion there are plain pictures, each shown when its part is complete: 0 nothing, 1 boxes, 2 outlines, 3 arrows. */
    function plainPicture() {
        return !holds.size ? 0 : done() && all().some(h => h.shape.pull) ? PULL : done() || all().every(h => h.shape.traced) ? OUTLINE : BOX;
    }

    return {
        receive, advance, picture, shown, plainPicture,
        shapes: () => all().map(h => h.shape),
        outlined: () => all().filter(h => h.level >= OUTLINE).map(h => h.shape),
        directed: () => all().filter(h => h.level === PULL).map(h => h.shape),
        busy: () => all().some(h => h.steps.length),
        get still() { return still; },
        get stage() { return stage; },
        get total() { return total; },
        get volumes() { return holds.size - counted().length; },
        get directions() { return directions; },
        get goesOn() { return goesOn; },
        get foundAt() { return foundAt; },
        get endedAt() { return endedAt; },
    };
}
