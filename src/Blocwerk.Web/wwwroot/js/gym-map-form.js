/*
 * A gym's map in two forms. The server's has points as {x, y} and leaves out what is absent. The builder's has them as
 * [x, y], as the drawing scripts want them, and null where nothing is.
 */

import { floorNamed } from './gym-map-naming.js';

const pairs = points => points?.map(p => [p.x, p.y]) ?? null;
const places = points => points?.map(([x, y]) => ({ x, y }));
const given = fields => Object.fromEntries(Object.entries(fields).filter(([, value]) => value !== null && value !== undefined));

/* A map without a floor gets its first: there is always one to draw on. */
export function fromServer(document) {
    if (!document.floors.length) {
        return { floors: [floorNamed('Ground floor')], removed: [] };
    }
    return {
        removed: (document.removed ?? []).map(r => ({ sectionId: r.sectionId, moveTo: r.moveTo ?? null })),
        floors: document.floors.map(f => ({
            id: f.id,
            name: f.name,
            width: f.width,
            height: f.height,
            outline: pairs(f.outline),
            walls: f.walls.map(w => ({ id: w.id, points: pairs(w.points) })),
            sections: f.sections.map(s => ({ id: s.id, name: s.name ?? null, points: pairs(s.points) })),
            labels: f.labels.map(l => ({ id: l.id, text: l.text, at: [l.x, l.y] })),
        })),
    };
}

/* What is stored of a draft: while something is being dragged, the map as it was before. */
export function toServer(draft) {
    const removed = draft.stored.removed.map(r => given(r));
    return {
        ...(removed.length ? { removed } : {}),
        floors: draft.stored.floors.map(f => given({
            id: f.id,
            name: f.name,
            width: f.width,
            height: f.height,
            outline: places(f.outline),
            walls: f.walls.map(w => ({ id: w.id, points: places(w.points) })),
            sections: f.sections.map(s => given({ id: s.id, name: s.name, points: places(s.points) })),
            labels: f.labels.map(l => ({ id: l.id, text: l.text, x: l.at[0], y: l.at[1] })),
        })),
    };
}
