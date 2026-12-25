/*
 * The highlights of the new wall editor (WallHighlightBar.razor, WallHighlightWalk.razor): their entries in the Layers
 * panel, the chips of the one that is on, and the walk through its holds. Which there are, with their chips and words,
 * stands in the bar's data-highlights.
 *
 * What is highlighted is known only here: it is written to the dark layer's data-highlight and data-quiet. Which holds a
 * chip has comes from the dark layer's data-kinds, and is read again whenever the server changes it. The server is told
 * of a step of the walk, which selects the hold, and of a highlight whose holds it sends on demand; of no other.
 */
window.bwWallHighlight = (function () {
    'use strict';

    const bars = new WeakMap();
    /** The walk goes along rows of this height, there and back, in the overlay's 0..100 units. */
    const ROW = 11;
    /** Where the chips, the card and the options lie on the photo, as in wall-editor-phone.css. */
    const PHONE = window.matchMedia('(max-width: 720px)');
    const GAP = 8;

    const canvasOf = bar => bar.stage.querySelector('.wall-dark');
    const holdOf = (bar, id) => bar.stage.querySelector('svg.hold-overlay [data-hold="' + id + '"]');

    /** The highlight that is on, as the server describes it. Another photo may not offer it. */
    const named = (bar, key) => key ? JSON.parse(bar.root.dataset.highlights || '[]').find(h => h.key === key) : undefined;

    /** The chips that are bright now, and their holds. */
    function shown(bar) {
        const canvas = canvasOf(bar);
        const all = canvas ? JSON.parse(canvas.getAttribute('data-kinds') || '{}') : {};
        const highlight = named(bar, bar.on);
        const chips = (highlight ? highlight.chips : []).filter(chip => (all[chip.key] || []).length > 0), kinds = chips.map(chip => chip.key);
        if (bar.only && !kinds.includes(bar.only)) {
            bar.only = null;                    // its last hold is settled
        }

        const lit = bar.only ? [bar.only] : chips.filter(chip => !chip.off).map(chip => chip.key);
        const quiet = bar.only ? [] : chips.filter(chip => chip.off).map(chip => chip.key);
        const kindOf = new Map();
        lit.forEach(kind => all[kind].forEach(id => kindOf.set(id, kind)));
        return { highlight: highlight, lit: lit, quiet: quiet, kindOf: kindOf };
    }

    function write(canvas, name, value) {
        if (canvas && (canvas.getAttribute(name) || '') !== value) {
            if (value) {
                canvas.setAttribute(name, value);
            } else {
                canvas.removeAttribute(name);
            }
        }
    }

    /**
     * The hold of the walk was answered: "Keep", another colour, or it was removed. A highlight that says so goes on to the next
     * hold by itself, one press for each; the way back still leads to the answered ones. Not with another tool than Select, such as
     * Paint: a step picks Select and moves the photo. Whether it went on.
     */
    function goOn(bar, now) {
        now.kindOf.forEach((_, id) => bar.answered.delete(id));         // undone: it is open again
        if (!now.highlight?.answered || now.highlight.pending || !bar.current || now.kindOf.has(bar.current) || bar.answered.has(bar.current)) {
            return false;
        }

        bar.answered.add(bar.current);
        bar.back = false;
        return now.kindOf.size > 0 && !!bar.stage.querySelector('.photo-editor[data-hold-drag]') && step(bar, 1);
    }

    function show(bar) {
        const now = shown(bar), canvas = canvasOf(bar);
        if (goOn(bar, now)) {
            return;                             // the step has shown it
        }

        renumber(bar, now);
        write(canvas, 'data-highlight', now.lit.join(' '));
        write(canvas, 'data-quiet', now.quiet.join(' '));
        const on = !!now.highlight, chips = bar.root.querySelector('.wall-chips');
        chips.hidden = !on;
        if (on) {
            chips.setAttribute('aria-label', now.highlight.name);
            const legend = chips.querySelector('.wall-chips-legend');
            legend.hidden = !now.highlight.legend || !!now.highlight.pending;
            legend.textContent = now.highlight.legend || '';
        }

        chips.querySelectorAll('[data-only]').forEach(chip => {
            chip.hidden = on && !now.highlight.chips.some(c => c.key === chip.dataset.only);
            chip.setAttribute('aria-pressed', String(chip.dataset.only === bar.only));
            // Nothing of it is on the photo now, not even a faint outline.
            const away = !now.lit.includes(chip.dataset.only) && !now.quiet.includes(chip.dataset.only);
            chip.toggleAttribute('data-dim', away);
            chip.querySelector('.visually-hidden').hidden = !away;
        });
        bar.root.querySelectorAll('input[type=radio]').forEach(radio => { radio.checked = radio.value === (now.highlight ? now.highlight.key : ''); });
        const walk = bar.stage.querySelector('.wall-walk');
        if (walk) {
            walk.hidden = !on;
            tell(bar, walk, now);
            keepInSight(bar, walk);
        }
    }

    /**
     * On a phone, after a step: the hold comes to the middle between the chips and the card. One near the wall's edge only as
     * far as the photo reaches: the photo's edge stays at the chips or the card, so there is never more emptiness than under
     * them. The card moves up when the picked hold's options need more lines, a moment after the step.
     */
    function keepInSight(bar, walk) {
        const hold = PHONE.matches && bar.stepped && !walk.hidden && holdOf(bar, bar.current)?.getBoundingClientRect();
        if (!hold) {
            return;
        }

        const view = bar.stage.querySelector('.photo-viewport'), photo = view.firstElementChild;
        const top = Math.max(view.getBoundingClientRect().top, bar.root.querySelector('.wall-chips').getBoundingClientRect().bottom) + GAP;
        const bottom = walk.getBoundingClientRect().top - GAP;
        const wall = photo.getBoundingClientRect(), middle = ((hold.top + hold.bottom) - (top + bottom)) / 2;
        const by = Math.max(wall.top - top, Math.min(wall.bottom - bottom, middle));
        if (Math.abs(by) < 1) {
            return;
        }

        window.bwWallPhone.shift(view, by);
    }

    /** The number of the walk's hold among the highlighted ones; one that is not of them has that of the next one. */
    function renumber(bar, now) {
        const i = bar.current ? order(bar, new Set([...now.kindOf.keys(), bar.current])).findIndex(p => p.id === bar.current) : -1;
        bar.at = i >= 0 ? i : bar.at;
    }

    /** What is known about the hold the walk is at, or what is true of every hold of its chip. */
    function lineAbout(bar, chip) {
        const canvas = canvasOf(bar), list = name => JSON.parse(canvas.getAttribute(name) || '{}')[chip.key] || [];
        return JSON.parse(bar.root.dataset.notes || '{}')[bar.current]
            || chip.says.replace('{0}', () => list('data-numbers')[list('data-kinds').indexOf(bar.current)]);
    }

    /** The two lines between previous and next. */
    function tell(bar, walk, now) {
        const count = now.kindOf.size, kind = now.kindOf.get(bar.current);
        const chip = key => now.highlight.chips.find(c => c.key === key);
        const what = !now.highlight ? '' : bar.only ? chip(bar.only).word : now.highlight.word;
        const pending = now.highlight && now.highlight.pending;
        const past = !kind && bar.answered.has(bar.current) && (count > 0 || bar.back);
        const first = pending ? now.highlight.name : kind ? (bar.at + 1) + ' of ' + count : past ? 'Answered' : count + (count === 1 ? ' hold ' : ' holds ') + what;
        const second = pending ? pending : kind ? lineAbout(bar, chip(kind)) : past ? now.highlight.answered
            : count ? 'Go through them one by one' : 'Nothing is left to look at';
        const [b, span] = [walk.querySelector('b'), walk.querySelector('span')];
        if (b.textContent !== first || span.textContent !== second) {
            b.textContent = first;
            span.textContent = second;
        }

        walk.querySelectorAll('[data-step]').forEach(button => { button.disabled = count === 0 && !(button.dataset.step < 0 && [...bar.answered].some(id => holdOf(bar, id))); });
    }

    /** These holds in the order of the walk, with their boxes in the overlay's units; else the highlighted ones. */
    function order(bar, ids) {
        const places = [];
        for (const id of ids || shown(bar).kindOf.keys()) {
            const box = holdOf(bar, id)?.getBBox();
            if (box) {
                const x = box.x + (box.width / 2), y = box.y + (box.height / 2);
                places.push({ id: id, x: x, y: y, size: Math.max(box.width, box.height), row: Math.floor(y / ROW) });
            }
        }

        return places.sort((a, b) => a.row - b.row || (a.row % 2 ? b.x - a.x : a.x - b.x));
    }

    /** Where a step leads: forward to a highlighted hold, back also to one that was answered on this walk. */
    function target(bar, way) {
        const open = [...shown(bar).kindOf.keys()], places = order(bar, new Set([...open, ...bar.answered]));
        const lit = new Set(open), i = places.findIndex(p => p.id === bar.current), n = places.length;
        if (i >= 0) {
            const ahead = places.map((_, k) => places[(((i + (way * (k + 1))) % n) + n) % n]);
            return ahead.find(p => way < 0 || lit.has(p.id));
        }

        // A hold that was removed is gone from the row: the one after it has its place now.
        const row = places.filter(p => lit.has(p.id)), next = bar.at < 0 ? (way > 0 ? 0 : -1) : way > 0 ? bar.at : bar.at - 1;
        return row[((next % row.length) + row.length) % row.length];
    }

    /** One step of the walk; whether there was a hold to go to. */
    function step(bar, way) {
        const place = target(bar, way);
        if (!place) {
            return false;
        }

        [bar.current, bar.back] = [place.id, way < 0];
        const zoom = Math.min(6, Math.max(2, 24 / Math.max(place.size, 0.8)));
        window.bwViewport.centerOn(bar.stage.querySelector('.photo-viewport'), place.x / 100, place.y / 100, zoom);
        bar.stepped = true;
        show(bar);
        bar.server.invokeMethodAsync('WalkTo', place.id).catch(() => { /* the connection is away: the photo moved all the same */ });
        return true;
    }

    function choose(bar, on, only) {
        const asks = [bar.on, on].some(key => named(bar, key)?.onDemand) && bar.on !== on;
        [bar.on, bar.only, bar.at, bar.current, bar.stepped] = [on, only, -1, null, false];
        bar.answered.clear();
        show(bar);
        if (asks) {
            // The connection is away: nothing would come. The holds of the highlight before stay as they are until the next one.
            bar.server.invokeMethodAsync('Choose', on).catch(() => {
                if (on && bar.on === on) {
                    bar.on = null;
                    show(bar);
                }
            });
        }
    }

    /** A key turns a highlight on, or off. */
    function toggle(root, key) {
        const bar = bars.get(root);
        if (bar) {
            choose(bar, bar.on === key ? null : key, null);
        }
    }

    function onClick(bar, e) {
        const button = e.target.closest('[data-only], [data-stop], [data-step]');
        if (button && button.dataset.step) {
            step(bar, Number(button.dataset.step));
        } else if (button && button.dataset.only) {
            choose(bar, bar.on, bar.only === button.dataset.only ? null : button.dataset.only);
        } else if (button) {
            choose(bar, null, null);
        } else if (bar.on) {
            // A tap on a highlighted hold: the walk goes on from there.
            const id = e.target.closest('svg.hold-overlay [data-hold]')?.dataset.hold;
            const i = id ? order(bar).findIndex(p => p.id === id) : -1;
            if (i >= 0) {
                [bar.at, bar.current] = [i, id];
                show(bar);
            }
        }
    }

    /** The photo stands in the middle of a wide stage; the chips and the heat map's scale begin where it does (wall-editor-new.css). */
    function followPhoto(stage) {
        const photo = stage.querySelector('.photo-viewport');
        const sizes = new ResizeObserver(() => {
            const all = stage.getBoundingClientRect(), own = photo.getBoundingClientRect();
            stage.style.setProperty('--photo-left', Math.max(0, own.left - all.left) + 'px');
            stage.style.setProperty('--photo-right', Math.max(0, all.right - own.right) + 'px');
        });
        sizes.observe(stage);
        sizes.observe(photo);
    }

    function attach(root, server) {
        const stage = root && root.closest && root.closest('.editor-stage');
        if (!stage || bars.has(root)) {
            return;
        }

        const bar = { root: root, stage: stage, server: server, on: null, only: null, at: -1, current: null, stepped: false, answered: new Set(), back: false, subject: root.dataset.subject };
        bars.set(root, bar);
        // On the stage, in the capture phase: a hold's own click handler may end the event.
        const click = e => root.isConnected ? onClick(bar, e) : stage.removeEventListener('click', click, true);
        stage.addEventListener('click', click, true);
        // Whoever moves the photo by hand has it their way until the next step.
        stage.addEventListener('pointerdown', () => { bar.stepped = false; }, true);
        root.addEventListener('change', e => {
            if (e.target.type === 'radio') {
                choose(bar, e.target.value || null, null);
            }
        });
        new MutationObserver(() => {
            if (bar.subject !== root.dataset.subject) {
                [bar.subject, bar.at, bar.current] = [root.dataset.subject, -1, null];
                bar.answered.clear();
            }

            show(bar);
        }).observe(root, { childList: true, attributes: true, attributeFilter: ['data-subject', 'data-highlights', 'data-notes'] });
        const canvas = canvasOf(bar);
        if (canvas) {
            new MutationObserver(() => show(bar)).observe(canvas, { attributes: true, attributeFilter: ['data-kinds', 'data-numbers'] });
        }

        const walk = stage.querySelector('.wall-walk'), tools = stage.parentElement.querySelector('.bw-toolbar');
        if (walk && tools) {
            // A frame later: the card has its new place then (wall-phone.js writes --options-h for the same change).
            new ResizeObserver(() => requestAnimationFrame(() => keepInSight(bar, walk))).observe(tools);
        }

        followPhoto(stage);
        show(bar);
    }

    return { attach: attach, toggle: toggle };
})();
