/*
 * What the dark layer of the new wall editor (wall-dark.js) draws on a highlighted hold: a line on the hold's own outline
 * and, where it fits, a small sign beside it or a number on it. A look has a colour, a kind of line and a sign, so colour is never alone
 * (WallHighlightLook.cs, for the chips too). All sizes are css pixels, at every zoom.
 */
window.bwWallMarks = (function () {
    'use strict';

    const SIGN = 17;
    /** A number needs a hold this large, and this much room around its middle. */
    const NUMBER_ON = 24;
    const NUMBER = 18;
    /** A hold smaller than this on screen gets no sign: it would hide the hold. */
    const SMALLEST = 15;
    const EDGE = 'rgba(10, 10, 20, 0.85)';
    const signs = new Map();

    /** The outline of one hold, given as a path in canvas pixels. */
    function outline(g, path, look, ratio, small) {
        const width = small ? 1.5 : 2.2;
        g.lineJoin = 'round';
        g.lineCap = 'butt';
        g.setLineDash([]);
        g.strokeStyle = EDGE;
        g.lineWidth = (width + 1.6) * ratio;
        g.stroke(path);
        g.setLineDash(look.dash.map(d => d * ratio));
        g.strokeStyle = look.color;
        g.lineWidth = width * ratio;
        g.stroke(path);
    }

    /** The hold in the look's colour; the photo shows through. */
    function paint(g, path, look) {
        g.globalAlpha = 0.72;
        g.fillStyle = look.color;
        g.fill(path, 'evenodd');
        g.globalAlpha = 1;
    }

    /** Holds that stay dark: one thin line for all of them. */
    function faint(g, path, look, ratio) {
        g.globalAlpha = 0.42;
        g.lineWidth = ratio;
        g.lineCap = 'butt';
        g.setLineDash(look.dash.map(d => d * ratio));
        g.strokeStyle = look.color;
        g.stroke(path);
        g.globalAlpha = 1;
    }

    const onScreen = (p, width, height) => p.x < width && p.y < height && p.x + p.w > 0 && p.y + p.h > 0;
    const largestFirst = (a, b) => Math.min(b.w, b.h) - Math.min(a.w, a.h);

    /** The numbers in the middle of the holds from `from` px on, largest hold first; one that would touch another is left out. */
    function drawNumbers(g, places, ratio, width, height, from = NUMBER_ON) {
        const taken = [], fits = places.filter(p => p.number && Math.min(p.w, p.h) >= from && onScreen(p, width, height));
        if (!fits.length) {
            return;
        }

        fits.sort(largestFirst);
        g.setTransform(ratio, 0, 0, ratio, 0, 0);
        g.setLineDash([]);
        g.font = '700 14px ' + getComputedStyle(document.body).fontFamily;
        g.textAlign = 'center';
        g.textBaseline = 'middle';
        g.lineJoin = 'round';
        g.lineWidth = 3.5;
        g.strokeStyle = EDGE;
        g.fillStyle = '#fff';
        for (const p of fits) {
            const x = p.x + (p.w / 2), y = p.y + (p.h / 2);
            if (!taken.some(t => Math.abs(t[0] - x) < NUMBER && Math.abs(t[1] - y) < NUMBER)) {
                taken.push([x, y]);
                g.strokeText(p.number, x, y);
                g.fillText(p.number, x, y);
            }
        }
    }

    function signOf(look) {
        if (!signs.has(look.sign)) {
            signs.set(look.sign, new Path2D(look.sign));
        }

        return signs.get(look.sign);
    }

    /**
     * The signs of the holds, largest first; one that would touch another is left out.
     * @param places One { look, x, y, w, h } per hold: its box in css pixels of the canvas.
     */
    function drawSigns(g, places, ratio, width, height) {
        const taken = [];
        const fits = places.filter(p => p.look.sign && Math.min(p.w, p.h) >= SMALLEST && onScreen(p, width, height));
        fits.sort(largestFirst);
        g.setLineDash([]);
        for (const p of fits) {
            // On the upper right of the outline: with a round hold the corner of its box is already beside it.
            const x = p.x + (p.w * 0.86) - (SIGN / 2), y = p.y + (p.h * 0.14) - (SIGN / 2);
            if (taken.some(t => Math.abs(t[0] - x) < SIGN && Math.abs(t[1] - y) < SIGN)) {
                continue;
            }

            taken.push([x, y]);
            g.setTransform(ratio, 0, 0, ratio, x * ratio, y * ratio);
            g.beginPath();
            g.arc(SIGN / 2, SIGN / 2, SIGN / 2, 0, 2 * Math.PI);
            g.fillStyle = p.look.color;
            g.fill();
            g.lineWidth = 1.5;
            g.strokeStyle = EDGE;
            g.stroke();
            g.transform(11 / 24, 0, 0, 11 / 24, 3, 3);
            g.lineWidth = 4;
            g.lineCap = 'round';
            g.lineJoin = 'round';
            g.stroke(signOf(p.look));
        }
    }

    return { outline: outline, paint: paint, faint: faint, signs: drawSigns, numbers: drawNumbers };
})();
