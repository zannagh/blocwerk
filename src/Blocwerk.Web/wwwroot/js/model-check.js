/*
 * The page that checks a scan's 3D model (WallModelCheck). Its answers stay in the browser's history entry, so a reload
 * brings them back and a copied address answers for nobody. The entry goes with the tab; nothing is stored on the device.
 */
const KEY = 'bwModelCheck';

const here = path => location.pathname.toLowerCase() === path.toLowerCase();

/** The answers kept in this entry, as the server wrote them; the server checks them before it believes them. */
export function read(path) {
    const kept = here(path) && history.state && history.state[KEY];
    return typeof kept === 'string' ? kept : null;
}

/** Keeps the answers. A late one may come after a link has already led elsewhere: that entry is not ours. */
export function write(path, answers) {
    if (here(path)) {
        // Blazor keeps its own place in the entry.
        history.replaceState(Object.assign({}, history.state, { [KEY]: answers }), '');
    }
}

/** Brings a piece into view and puts the focus on its answer, on the first of the two, or else on its button. */
export function showPiece(id) {
    const piece = document.getElementById(id);
    const answer = piece && (piece.querySelector('input:checked') || piece.querySelector('input') || piece.querySelector('button'));
    if (!answer) {
        return;
    }

    answer.focus({ preventScroll: true });
    // At once: the page changes with the focus, and Safari gives up a smooth scroll then.
    piece.scrollIntoView({ block: 'nearest' });
}

/** Brings what a refusal said into view: the button that was pressed is far below it. */
export function showNotice() {
    document.querySelector('.check-notice')?.scrollIntoView({ block: 'nearest' });
}
