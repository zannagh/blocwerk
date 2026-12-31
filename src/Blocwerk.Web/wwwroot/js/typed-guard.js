/*
 * Asks before the tab is closed or reloaded while a form holds typed input. Each form has its own listener, so that
 * one form being done with does not take away another's question (or the wall editor's, unsaved-guard.js).
 */
export function create() {
    const ask = (e) => {
        if (window.blocwerkConnection?.status() === 'rejected' || window.blocwerkCircuitFailed?.()) {
            return;
        }

        e.preventDefault();
        e.returnValue = '';
    };

    return {
        set: (on) => (on ? window.addEventListener('beforeunload', ask) : window.removeEventListener('beforeunload', ask)),
    };
}
