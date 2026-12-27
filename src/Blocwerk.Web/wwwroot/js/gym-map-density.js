/*
 * How closely a floor is set decides how large its dots may be zoomed out (the rule is written down in
 * docs/gym-map-density.md, for the app to take as it is).
 *
 *   spacing  = the 10th percentile of the distances from each dot to its nearest neighbour, in floor units: how close
 *              the closer tenth of the dots stand. (Not the mean room per dot: boulders stand in rows and clumps.)
 *   cap      = max(MIN_RADIUS, SHARE * spacing * s) pixels: a dot is at most 64 % as wide as the room it has to its neighbour,
 *              and never smaller than MIN_RADIUS, so each stays a visible mark.
 *   large    = a dot carries its grade and can be tapped only when its cap lets it be a large one (LARGE_RADIUS).
 *
 * A sparse floor is not changed by it: its cap lies above the dot the zoom would give. Zooming in makes the room grow
 * with the scale, so a dense floor's dots grow and get their grades as soon as there is room for them.
 */
export const MIN_RADIUS = 1.5; // pixels
export const SHARE = 0.32; // of the spacing: two dots of this radius, spacing apart, leave a gap of a third of the spacing
export const LARGE_RADIUS = 9; // pixels: the smallest cap at which dots are large (grade, tap)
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

/* The widest radius, in pixels, a dot may have at s pixels per unit on a floor with this spacing. */
export function capAt(s, spacing) {
    return Number.isFinite(spacing) ? Math.max(MIN_RADIUS, SHARE * spacing * s) : Infinity;
}

/* Whether dots are large (with their grade, tappable) at s on a floor with this spacing. */
export function largeAt(s, spacing, largeFrom) {
    return s >= largeFrom && capAt(s, spacing) >= LARGE_RADIUS;
}
