/* The list of a gym's sections (GymMapPart.List.cs): a section opens in the list's place, at its top, and the way back finds the
   list where it was. The focus goes to the way back, and from there to the section it was opened by. */
const left = new WeakMap();

const pageOf = root => root.querySelector('.gym-list')?.closest('.wall-page');

/** Before the section is rendered: once it stands there the page is shorter, and the place is lost. */
export function keep(root) {
    const page = pageOf(root);
    if (page) {
        left.set(page, page.scrollTop);
    }
}

export function swap(root, opened, section) {
    const list = root.querySelector('.gym-list');
    const page = pageOf(root);
    if (!page) {
        return;
    }
    if (opened) {
        page.scrollTop = 0;
        list.querySelector('.gym-list-open .gym-map-icon')?.focus({ preventScroll: true });
    } else {
        page.scrollTop = left.get(page) ?? 0;
        left.delete(page);
        list.querySelector(`[data-section="${section}"]`)?.focus({ preventScroll: true });
    }
}
