/*
 * How closely a floor is set decides how large its dots may be zoomed out (the rule is written down in
 * docs/gym-map-density.md, for the app to take as it is).
 *
 *   spacing  = the 10th percentile of the distances from each dot to its nearest neighbour, in floor units: how close
 *              the closer tenth of the dots stand. (Not the mean room per dot: boulders stand in rows and clumps.)
 *   cap      = max(MIN_RADIUS, SHARE * spacing * s) pixels: a dot is at most 64 % as wide as the room it has to its neighbour,
 *              and never smaller than MIN_RADIUS, so each stays a visible mark.
 *   release  = the zoom at which the cap is lifted, whatever the spacing: twice the scale that shows the whole floor
 *              (at least LARGE_FROM, at most RELEASE_MOST). From there every dot is large, with its grade, as it was before
 *              the cap: zoomed in is what the reader asked for, and the dots then touch only where the gym set them touching.
 *   large    = a dot carries its grade and can be tapped from LARGE_FROM on while its cap (as eased) leaves room for it (ROOM),
 *              which it does from the release on: the grade shows with the dot it belongs to, so it does not pop in.
 *
 * The cap gives way to the large dot over the last 40 % before the release, smoothly, so no dot jumps. A sparse floor is
 * not changed by it: its cap lies above the dot the zoom would give.
 */
export const MIN_RADIUS = 1.5; // pixels
export const SHARE = 0.32; // of the spacing: two dots of this radius, spacing apart, leave a gap of a third of the spacing
export const LARGE_RADIUS = 13; // pixels: the radius of a large dot (grade, tap)
export const LARGE_FROM = 21; // pixels per unit of the floor: dots are large from here at the earliest
export const ZOOMED_IN = 2; // times the scale of the whole floor: from here the cap is lifted
export const RELEASE_MOST = 70; // pixels per unit: the zoom (the map's most is 90) by which the cap is lifted on any floor
export const MARKS_FROM = 1.15; // times the scale of the whole floor: from here the small marks show
export const ROOM = 9; // pixels: the cap at which a dot has room for its grade before the release
const EASING = 0.6; // the cap gives way from this share of the release scale
const CLOSEST = 0.1; // the share of the dots that stand closer than the spacing

/* The spacing of dots at [[x, y], ...]; Infinity for fewer than two. */
export function spacingOf(places) {
    if (places.length < 2) {
        return Infinity;
    }
    const nearest = places.map(([x, y], i) => {
        let least = Infinity;
        places.forEach(([u, v], j) => {
            if (j !== i) {
                least = Math.min(least, Math.hypot(u - x, v - y));
            }
        });
        return least;
    }).filter(d => d > 0).sort((a, b) => a - b);
    return nearest.length ? nearest[Math.floor(nearest.length * CLOSEST)] : Infinity;
}

/* The scale from which the cap is lifted, on a floor whose whole shows at whole pixels per unit (0 if not known). */
export function releaseAt(whole = 0) {
    return Math.max(LARGE_FROM, Math.min(ZOOMED_IN * whole, RELEASE_MOST));
}

/* The widest radius, in pixels, a dot may have at s pixels per unit on a floor with this spacing. */
export function capAt(s, spacing, whole = 0) {
    const release = releaseAt(whole);
    if (!Number.isFinite(spacing) || s >= release) {
        return Infinity;
    }
    const base = Math.max(MIN_RADIUS, SHARE * spacing * s);
    const t = Math.min(1, Math.max(0, (s - EASING * release) / ((1 - EASING) * release)));
    // The cap gives way to the large dot as the zoom nears the release, so the dots do not jump there.
    return base + (LARGE_RADIUS - base) * t * t * (3 - 2 * t);
}

/* Whether the small marks show: not on the whole floor, which has the names and numbers alone. They come with zooming in. */
export function marksAt(s, whole = 0) {
    return !whole || s > whole * MARKS_FROM;
}

/* Whether dots are large (with their grade, tappable) at s. */
export function largeAt(s, spacing, whole = 0) {
    return s >= LARGE_FROM && capAt(s, spacing, whole) >= ROOM;
}
