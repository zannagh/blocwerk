/*
 * What the dark layer of the new wall editor (wall-dark.js) draws on a highlighted hold: a line on the hold's own outline
 * and, where it fits, a small sign beside it. A kind has a colour, a kind of line and a sign, so colour is never alone.
 * The signs are those on the chips (WallHighlightBar.razor). All sizes are css pixels, at every zoom.
 */
window.bwWallMarks = (function () {
    'use strict';

    const LOOKS = {
        new: { color: '#4be394', dash: [], sign: 'M12 5v14M5 12h14' },
        moved: { color: '#7cbcff', dash: [7, 3], sign: 'M4 12h15M13 6l6 6-6 6' },
        changed: { color: '#ffc94d', dash: [2, 3], sign: 'M3 14c3-8 6-8 9-2s6 6 9-2' },
        lost: { color: '#ffffff', dash: [2, 4], sign: 'M8 9a4 4 0 1 1 5.5 3.7c-1 .4-1.5 1.1-1.5 2.3M12 19.5v.01' },
    };
    const SIGN = 17;
    /** A hold smaller than this on screen gets no sign: it would hide the hold. */
    const SMALLEST = 15;
    const EDGE = 'rgba(10, 10, 20, 0.85)';
    let signs = null;

    /** The outline of one hold, given as a path in canvas pixels. */
    function outline(g, path, kind, ratio, small) {
        const look = LOOKS[kind], width = small ? 1.5 : 2.2;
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

    /**
     * The signs of the holds, largest first; one that would touch another is left out.
     * @param places One { kind, x, y, w, h } per hold: its box in css pixels of the canvas.
     */
    function drawSigns(g, places, ratio, width, height) {
        signs ||= Object.fromEntries(Object.entries(LOOKS).map(([kind, look]) => [kind, new Path2D(look.sign)]));
        const taken = [];
        const fits = places.filter(p => Math.min(p.w, p.h) >= SMALLEST && p.x < width && p.y < height && p.x + p.w > 0 && p.y + p.h > 0);
        fits.sort((a, b) => Math.min(b.w, b.h) - Math.min(a.w, a.h));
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
            g.fillStyle = LOOKS[p.kind].color;
            g.fill();
            g.lineWidth = 1.5;
            g.strokeStyle = EDGE;
            g.stroke();
            g.transform(11 / 24, 0, 0, 11 / 24, 3, 3);
            g.lineWidth = 4;
            g.lineCap = 'round';
            g.lineJoin = 'round';
            g.stroke(signs[p.kind]);
        }
    }

    return { outline: outline, signs: drawSigns };
})();
