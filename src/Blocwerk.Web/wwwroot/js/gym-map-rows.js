/* The boulders of a section in the map's card: a plain click shows the boulder in the card. Its page is one more step away, and a
   click for a new tab or window still opens that. */
export function rows(root, tapped, signal) {
    root.addEventListener('click', e => {
        const row = e.target.closest('.gym-map-sheet a.section-boulder');
        if (!row || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) {
            return;
        }
        e.preventDefault(); // the router leaves a prevented click alone
        tapped(new URL(row.href).pathname.split('/').pop(), e.detail === 0);
    }, { signal });
}
