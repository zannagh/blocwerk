/*
 * Asks before a page with unsaved changes is left (UnsavedHoldsGuard.razor.cs). A link and the back button are caught
 * here, because an enhanced navigation is the browser's own and Blazor's NavigationLock does not hear of it. A reload
 * or a closed tab is the browser's to ask about (unsaved-guard.js).
 *
 * The back button cannot be stopped, only answered: while there is something to lose the page has a second entry of its
 * own address on top of the history, and going back only takes that one away. It is put back before the question shows,
 * so that another press while it is open does not leave the page.
 */
import { guard } from './unsaved-guard.js';

const QUESTION = 'Unsaved hold changes will be discarded. Leave anyway?';
/** A step back in the history that reports nothing is over by then. */
const STEP_MS = 500;

let page = null;
let on = false;
let asking = false;
/** The path the second entry stands for, or null when there is none. */
let entry = null;
let stepped = null;
/** Ends the wait for an answer that cannot come any more. */
let giveUp = null;
let queue = Promise.resolve();

const pushEntry = () => {
    // The mark: after a reload the script starts anew, and this entry is still there.
    history.pushState({ ...history.state, bwUnsaved: true }, '', location.href);
    entry = location.pathname;
};

/** The session with the server is over, and the changes with it. */
const isOver = () => !!window.blocwerkCircuitFailed?.() || window.blocwerkConnection?.status() === 'rejected';

/** Takes the second entry away again, unless the page is another one by now. */
async function dropEntry() {
    const mine = entry === location.pathname;
    entry = null;
    if (mine) {
        await new Promise(done => {
            stepped = done;
            history.back();
            setTimeout(done, STEP_MS);
        });
        stepped = null;
    }
}

/** Whether the page may be left. Without a connection the page cannot show its question, so the browser does. */
async function mayLeave() {
    if (window.blocwerkConnection && !window.blocwerkConnection.isUp()) {
        return window.confirm(QUESTION);
    }

    asking = true;
    const over = new Promise(done => { giveUp = () => done('over'); });
    const answer = await Promise.race([page.invokeMethodAsync('AskToLeave').catch(() => 'failed'), over]);
    if (answer === 'over') {
        return false;       // forget() has cleared the rest
    }

    asking = false;
    return answer === 'failed' ? window.confirm(QUESTION) : answer;
}

async function onClick(e) {
    const link = e.target.closest?.('a[href]');
    if (!on || !link || e.button || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey || link.hasAttribute('download')
        || (link.target && link.target !== '_self')) {
        return;
    }

    const to = new URL(link.href, location.href);
    if (to.origin !== location.origin || to.pathname === location.pathname) {
        return;             // another site: the browser asks; the same page: nothing is lost
    }

    e.preventDefault();
    e.stopImmediatePropagation();
    if (isOver() || (!asking && await mayLeave())) {
        await letGo();
        if (link.isConnected) {
            link.click();
        } else {
            location.assign(to.href);
        }
    }
}

async function onPopState(e) {
    if (stepped) {
        e.stopImmediatePropagation();
        stepped();
        return;
    }

    if (entry === null || entry !== location.pathname) {
        return;
    }

    e.stopImmediatePropagation();
    entry = null;
    if (!on) {
        return;
    }

    pushEntry();
    if (history.length <= 2) {
        return;             // the first page of its tab: there is none to go back to, and nothing is lost
    }

    if (isOver() || (!asking && await mayLeave())) {
        on = false;
        guard(false);
        entry = null;
        history.go(-2);
    }
}

/** Something can be lost now; `helper` shows the question. */
export function hold(helper) {
    page = helper;
    on = true;
    guard(true);
    window.addEventListener('click', onClick, true);
    window.addEventListener('popstate', onPopState, true);
    queue = queue.then(() => {
        if (on && entry === null) {
            if (history.state?.bwUnsaved) {
                entry = location.pathname;
            } else {
                pushEntry();
            }
        }
    });
    return queue;
}

/** The session is another one from now on: its editor is closed, and an open question is gone with the old one. */
function forget() {
    giveUp?.();
    giveUp = null;
    asking = false;
    page = null;
    return letGo();
}

window.addEventListener('bw-circuit-closed', forget);

/** Nothing can be lost any more, or it was agreed to. */
export function letGo() {
    on = false;
    guard(false);
    queue = queue.then(async () => {
        if (!on && entry !== null) {
            await dropEntry();
        }
    });
    return queue;
}
