/*
 * Asks before a page with unsaved changes is left (UnsavedHoldsGuard.razor.cs). A link and the back button are caught
 * here, because an enhanced navigation is the browser's own and Blazor's NavigationLock does not hear of it. A reload
 * or a closed tab is the browser's to ask about (unsaved-guard.js).
 *
 * The back button cannot be stopped, only answered: second-entry.js keeps the page there and tells of each press.
 */
import { guard } from './unsaved-guard.js';

const QUESTION = 'Unsaved hold changes will be discarded. Leave anyway?';

let page = null;
let question = QUESTION;
let on = false;
let asking = false;
/** Ends the wait for an answer that cannot come any more. */
let giveUp = null;

/** The session with the server is over, and the changes with it. */
const isOver = () => !!window.blocwerkCircuitFailed?.() || window.blocwerkConnection?.status() === 'rejected';

/** Whether the page may be left. Without a connection the page cannot show its question, so the browser does. */
async function mayLeave() {
    if (window.blocwerkConnection && !window.blocwerkConnection.isUp()) {
        return window.confirm(question);
    }

    asking = true;
    const over = new Promise(done => { giveUp = () => done('over'); });
    const answer = await Promise.race([page.invokeMethodAsync('AskToLeave').catch(() => 'failed'), over]);
    if (answer === 'over') {
        return false;       // forget() has cleared the rest
    }

    asking = false;
    return answer === 'failed' ? window.confirm(question) : answer;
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
        letGo();
        if (link.isConnected) {
            link.click();
        } else {
            location.assign(to.href);
        }
    }
}

async function onBack() {
    if (isOver() || (!asking && await mayLeave())) {
        letGo();
        window.bwSecondEntry.leave();
    }
}

/** Something can be lost now; `helper` shows the question, in `words` where the browser has to. */
export function hold(helper, words = QUESTION) {
    page = helper;
    question = words;
    on = true;
    guard(true);
    window.addEventListener('click', onClick, true);
    window.bwSecondEntry.watch(onBack);
}

/** The session is another one from now on: its editor is closed, and an open question is gone with the old one. */
function forget() {
    giveUp?.();
    giveUp = null;
    asking = false;
    page = null;
    letGo();
}

window.addEventListener('bw-circuit-closed', forget);

/** Nothing can be lost any more, or it was agreed to. */
export function letGo() {
    on = false;
    guard(false);
    window.bwSecondEntry.release();
}
