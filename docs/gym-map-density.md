# Gym map: dots and pills on a crowded floor

The rule for how large the boulders' dots are and where the sections' pills (name with the number of boulders under it) stand,
zoomed out. The web has it in `gym-map-density.js` (dots), `gym-map-pill-space.js` (the visitors' pills) and `gym-map-pills.js`
(the signed-in map's words); the app takes the same numbers and the same order. `s` is pixels per floor unit.

## Dots

1. **Spacing.** For the dots of the floor shown, take each dot's distance to its nearest other dot, in floor units (dots on the
   same spot are left out). The spacing is the 10th percentile of these distances: the value that 10 % of the dots stand closer
   than. (The mean room per dot is not used: boulders stand in rows and clumps, and a mean lets the clumps chain.) A floor with
   fewer than two dots has no spacing and no cap.
2. **Release.** `whole` is the scale at which the whole floor fits the screen. The cap is lifted at
   `release = clamp(2 * whole, 21, 70)` pixels per unit: zoomed in to twice the whole floor, every dot is large, as it was
   before the cap, on any floor. (A crowded floor often fits at more than 21 px per unit, so `s >= 21` alone would not be zoomed in.)
3. **Cap.** Below the release `cap = max(1.5, 0.32 * spacing * s)` pixels, the radius a dot may have at most. Two dots of the cap
   radius that stand `spacing` apart have a gap of 36 % of the spacing between them. 1.5 px is the least: a dot stays a visible
   mark. Over the last 40 % before the release the cap gives way to the large dot's 13 px, smoothly, so no dot jumps; from the
   release on there is no cap.
4. **Radius.** `radius = min(radiusAt(s), cap)`, where `radiusAt` is the radius the zoom gives (2.75 px up to 10 px per unit,
   growing smoothly to 13 px at 21 px per unit and beyond). A sparse floor is not changed: its cap lies above `radiusAt`.
5. **Words.** A dot carries its grade and can be tapped when `s >= 21` and either `s >=` the release or `cap >= 9` (room for the
   grade). Below that it is a small mark without text; the dots of an open section or of a filter are tappable with at least 7 px.
   Zooming in always brings the grades, however closely the gym set its boulders (very close large dots touch, and a tap takes the nearest).

The numbers: `MIN_RADIUS` 1.5, `SHARE` 0.32, `LARGE_RADIUS` 13, percentile 0.1, `LARGE_FROM` 21, `ZOOMED_IN` 2, `RELEASE_MOST` 70, `ROOM` 9, `READABLE` 7.

6. **The whole floor** has the names and numbers alone: the small marks show from 1.15 times the whole floor's scale
   (`MARKS_FROM`). Dots that can be tapped (large ones, those of an open section or of a filter) always show.

## Pills

While a section is open on the signed-in map, its own name and number show in full at any zoom, where they cover no dot, and the
other sections' names are gone. Without an open section the names fade as the zoom brings the dots.

No pill leaves the floor's outline. The signed-in map also keeps them clear of the legend and the buttons over it, and writes no numbers
on a canvas lower than 260 px (a phone on its side).

A section's number always stands in its own section or right beside it, never in another section's box.

1. The section with the larger box (width times height of its shape) is placed first. Pills never cover each other.
2. A pill tries, in this order: the number under the name; the number **beside the name** (for a thin band: the name, then
   the number to its right, in the band); then the same two one step up or down, by 0.8 of its height each step, up to three
   steps either way (0, +1, -1, +2, -2, +3, -3), as long as the pill's middle stays within its section's box, half a pill's
   height more. Where the section's shape is known (the visitors' drawing sends it) the middle must be in the shape or at most half a pill's
   height from it: a winding section's box covers much that is not the section. 3 px are kept free around a pill.
3. If no place is clear for name and number together, **the number of the smaller section goes first**: the name alone is
   tried at the same places. If even that finds none, the name stays where it is, without its number.
4. The signed-in map reaches the same, in this order, at places searched around the section's heart (larger sections first):
   a. the name with its number (under it, or on one line "Name · 25"), inside the section's shape;
   b. the same sticking out of the shape, but only where its box enters no other section's shape;
   c. the name alone, inside the shape, then sticking out;
   d. the number alone.
   So the number of a section is kept wherever it can stand in or beside its own section, as on the visitors' drawing.

Pills may lie over dots that are not tappable; over dots that are tappable they do not.
