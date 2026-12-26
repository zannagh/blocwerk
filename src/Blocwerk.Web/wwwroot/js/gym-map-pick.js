/* What a tap with the Move tool picks. */
import { edges, inside } from './gym-map-shapes.js';
import { labelAt, nearLine } from './gym-map-drag.js';
import { stairCorners } from './gym-map-layers.js';

const area = points => Math.abs(edges(points, true).reduce((sum, [a, b]) => sum + a[0] * b[1] - b[0] * a[1], 0) / 2);

/*
 * A label first, then a wall line, stairs, the smallest climbing wall or section under the finger, mats last. A tap on the
 * climbing wall that is chosen already picks the section under it.
 */
export function pickAt(build, p) {
    const { draft, view, touch } = build;
    const floor = draft.floor;
    const spot = view.toW(p);
    const label = labelAt(build, p);
    if (label) {
        return { kind: 'label', id: label.id };
    }
    const wall = floor.walls.find(w => nearLine(view, w.points, false, p, touch ? 18 : 9));
    if (wall) {
        return { kind: 'wall', id: wall.id };
    }
    const stairs = [...floor.stairs].reverse().find(s => inside(stairCorners(s), spot));
    if (stairs) {
        return { kind: 'stairs', id: stairs.id };
    }
    const under = (kind, list) => list.filter(s => s.points && inside(s.points, spot)).map(s => ({ kind, id: s.id, size: area(s.points) }));
    const sections = under('section', floor.sections);
    const climbing = under('climbing', floor.climbing);
    const again = draft.picked?.kind === 'climbing' && climbing.some(c => c.id === draft.picked.id) && sections.length;
    const smallest = list => list.sort((a, b) => a.size - b.size)[0];
    const found = smallest(again ? sections : [...sections, ...climbing]) ?? smallest(under('mats', floor.mats));
    return found ? { kind: found.kind, id: found.id } : null;
}
