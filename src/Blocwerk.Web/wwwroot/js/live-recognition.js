// The live view of a hold search (LiveRecognition.razor): the photo with what is found so far drawn over it, and the line
// under it. The page hands over what is new about once a second; between two calls everything here runs by itself. A page
// that hears nothing for a while says that the connection is lost, and goes on when the next call comes.
import { holdOf } from './live-recognition-shapes.js';
import { createShow } from './live-recognition-show.js';
import { createDrawing } from './live-recognition-draw.js';
import { spokenFor, wordsFor } from './live-recognition-words.js';

const SILENCE = 6000;       // without a word for this long the connection counts as lost
const CLOSING = 650;        // the end of the show goes on for this long

const attached = new WeakMap();

/** One view per element: a page whose first call was lost with the connection calls again. */
export function attach(root) {
    attached.get(root)?.dispose();
    const view = createView(root);
    attached.set(root, view);
    return view;
}

function createView(root) {
    const part = name => root.querySelector(`[data-live="${name}"]`);
    const photo = part('photo'), img = part('img'), bars = [part('bar-search'), part('bar-outline'), part('bar-pull')];
    const lessMotion = matchMedia('(prefers-reduced-motion: reduce)');
    let drawing = null, show = createShow({ still: lessMotion.matches }), attempt = null, waiting = [], broken = false, disposed = false;
    let frame = 0, last = 0, now = 0, heard = performance.now(), redraw = true, plain = -1, shownWidth = 0;

    // The count is gone once the page puts its buttons there.
    const put = (el, text) => { if (el && el.textContent !== text) { el.textContent = text; } };

    /** Everything again for the photo's present size, from what the show has reached. */
    function fit() {
        shownWidth = photo.clientWidth;
        if (!drawing || !shownWidth) {
            return;
        }

        drawing.fit(shownWidth, window.devicePixelRatio, show.shapes());
        plain = -1;
        redraw = true;
        if (!show.still) {
            drawing.keep({ outlined: show.outlined(), directed: show.directed() }, show.shapes());
        }
    }

    function startOver() {
        [show, now] = [createShow({ still: lessMotion.matches }), 0];
        root.classList.toggle('still', show.still);
        fit();
    }

    function take(sent) {
        if (attempt !== null && attempt !== sent.attempt) {
            startOver();
        }

        // Somebody who comes back finds what is there already, without the show of it.
        const back = sent.back, knew = show.shapes().length > 0;
        attempt = sent.attempt;
        const shapes = sent.holds.map(h => holdOf(h, img.naturalWidth, img.naturalHeight));
        show.receive({ stage: sent.stage, total: sent.total, directions: sent.directions, goesOn: sent.goesOn, shapes }, now, back);
        redraw = true;
        if (back || (!knew && show.shapes().length)) {
            fit();
        }
    }

    function tell() {
        const lost = performance.now() - heard > SILENCE, marks = drawing && show.endedAt !== null ? drawing.marks(show.shapes()) : undefined;
        const words = wordsFor(show, now, lost, !!root.dataset.canEdit, marks);
        root.dataset.state = words.state;
        root.dataset.icon = words.icon;
        put(part('say'), words.say);
        put(part('more'), words.more);
        put(part('n'), words.count ? String(words.count.n) : '');
        put(part('of'), words.count ? words.count.of : '');
        put(part('spoken'), spokenFor(show, lost));
        bars.forEach((bar, i) => {
            bar.hidden = i >= words.bars.length;
            bar.classList.toggle('busy', words.bars[i] === null);
            bar.style.setProperty('--p', (words.bars[i] ?? 0).toFixed(3));
        });
    }

    function draw() {
        const finished = show.advance(now);
        if (show.still) {
            if (plain !== show.plainPicture()) {
                plain = show.plainPicture();
                drawing.plain(show);
            }

            return;
        }

        drawing.keep(finished, show.shapes());
        const moves = show.foundAt === null || now - show.foundAt < 400 || show.busy() || finished.outlined.length + finished.directed.length > 0
            || (show.endedAt !== null && now - show.endedAt < CLOSING);
        // One frame more after the last one that moved, so that nothing is left half drawn.
        if (moves || redraw) {
            drawing.frame(show, now);
        }

        redraw = moves;
    }

    function tick(real) {
        if (!root.isConnected) {
            view.dispose();
            return;
        }

        // No frames while the tab was hidden: that silence says nothing about the connection.
        if (real - last > 1000) {
            heard = performance.now();
        }

        now += Math.min(100, Math.max(0, real - last));
        last = real;
        if (drawing) {
            draw();
        }

        tell();
        const over = show.endedAt !== null && (show.still || now > show.endedAt + CLOSING);
        root.classList.toggle('settled', over);
        frame = over || disposed ? 0 : requestAnimationFrame(tick);
    }

    function run() {
        if (!frame && !disposed) {
            last = performance.now();
            frame = requestAnimationFrame(tick);
        }
    }

    function ready() {
        if (drawing || disposed || !img.naturalWidth) {
            return;
        }

        drawing = createDrawing(part('kept'), part('live'), img.naturalWidth, img.naturalHeight);
        root.style.setProperty('--ratio', img.naturalWidth / img.naturalHeight);
        fit();
        waiting.forEach(take);
        waiting = [];
        run();
    }

    const failed = () => { broken = true; };
    const resized = new ResizeObserver(() => {
        if (photo.clientWidth !== shownWidth) {
            fit();
            run();
        }
    });
    root.classList.toggle('still', show.still);
    resized.observe(photo);
    img.addEventListener('load', ready);
    img.addEventListener('error', failed);
    if (img.complete) {
        if (img.naturalWidth) { ready(); } else { failed(); }
    }

    const view = {
        /** What is new, or null for a mere sign of life. Answers 'playing', 'hidden', 'ended' or, without a photo, 'broken'. */
        update(sent) {
            heard = performance.now();
            if (sent && drawing) {
                take(sent);
                run();
            } else if (sent) {
                waiting.push(sent);
            }

            return broken ? 'broken' : show.endedAt !== null ? 'ended' : document.hidden ? 'hidden' : 'playing';
        },
        dispose() {
            disposed = true;
            cancelAnimationFrame(frame);
            resized.disconnect();
            img.removeEventListener('load', ready);
            img.removeEventListener('error', failed);
        },
    };
    run();
    return view;
}
