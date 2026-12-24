/*
 * Asks before the tab is closed or reloaded while there is something to lose: answers of the wall update's review that
 * are still on their way (or could not be saved), or hold changes in the wall editor that are not saved. Once the session
 * with the server is over they are lost already, and a reload is the way out.
 */
const over = () => window.blocwerkConnection?.status() === 'rejected' || !!window.blocwerkCircuitFailed?.();

const ask = (e) => {
    if (over()) {
        return undefined;
    }

    e.preventDefault();
    e.returnValue = '';
    return '';
};

let on = false;

export function guard(enabled) {
    if (enabled === on) {
        return;
    }

    on = enabled;
    if (on) {
        window.addEventListener('beforeunload', ask);
    } else {
        window.removeEventListener('beforeunload', ask);
    }
}
