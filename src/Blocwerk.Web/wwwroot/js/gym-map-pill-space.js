/*
 * The pills of a visitor's drawing do not cover each other (docs/gym-map-density.md, the same rule as the signed-in map's
 * words): the pill of the larger section keeps its place; the pill of a smaller one moves up or down until it is clear of the
 * others, and when it cannot, its number goes first (the name stays), so that the number of a section is never hidden by the
 * name of another.
 */
const STEPS = [0, 1, -1, 2, -2, 3, -3]; // in pill heights: where a pill may move to
const GAP = 3; // pixels kept free around a pill

const boxOf = node => {
    const r = node.getBoundingClientRect();
    return { left: r.left - GAP, right: r.right + GAP, top: r.top - GAP, bottom: r.bottom + GAP };
};
const meets = (a, b) => a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top;
const moved = (b, dy) => ({ ...b, top: b.top + dy, bottom: b.bottom + dy });

/* pills: the g.gym-plan-pill nodes, already sized for the zoom; s: pixels per floor unit (a shift is in floor units). */
export function spreadPills(pills, s) {
    const items = pills.map(node => ({ node, area: Number(node.dataset.area) || 0 })).sort((a, b) => b.area - a.area);
    for (const { node } of items) {
        node.style.translate = '';
        node.removeAttribute('data-no-count');
    }
    const shown = items.filter(({ node }) => node.getBoundingClientRect().width > 0);
    const placed = [];
    for (const item of shown) {
        const name = boxOf(item.node.querySelector('.gym-plan-pill-bg'));
        const count = item.node.querySelector('.gym-plan-count-bg');
        const countBox = count ? boxOf(count) : null;
        const height = name.bottom - name.top;
        for (const withCount of countBox ? [true, false] : [false]) {
            const boxes = withCount ? [name, countBox] : [name];
            const dy = STEPS.map(k => k * height * 0.8).find(d => boxes.every(b => !placed.some(p => meets(moved(b, d), p))));
            if (dy !== undefined) {
                item.node.style.translate = dy ? `0 ${dy / s}px` : '';
                item.node.toggleAttribute('data-no-count', !withCount);
                placed.push(...boxes.map(b => moved(b, dy)));
                break;
            }
            if (!withCount || !countBox) {
                // Nowhere clear: it stays where it is, without its number.
                item.node.toggleAttribute('data-no-count', true);
                placed.push(name);
            }
        }
    }
}
