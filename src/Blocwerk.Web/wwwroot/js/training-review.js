// The administrator's review of training photos: how wide the window is, and the keys A, N, L and U.
const keys = ['a', 'n', 'l', 'u'];

export function start(page) {
    const onKey = event => {
        const key = event.key.toLowerCase();
        const typing = event.target.closest?.('input, textarea, select, [role="dialog"]');
        if (event.repeat || event.metaKey || event.ctrlKey || event.altKey || typing || !keys.includes(key)) {
            return;
        }

        const onScreen = document.querySelector('.review-panel [data-bundle]')?.dataset.bundle ?? null;
        page.invokeMethodAsync('OnKey', key, onScreen).catch(() => {});
    };
    document.addEventListener('keydown', onKey);
    return {
        wide: () => matchMedia('(min-width: 900px)').matches,
        stop: () => document.removeEventListener('keydown', onKey)
    };
}
