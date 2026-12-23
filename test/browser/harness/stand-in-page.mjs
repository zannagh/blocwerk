// Pages without a browser, for the tests of the harness itself. WebKit really crashes now and then, and it did so in the
// middle of the tests that only made a crash up. Here a test alone says what is lost, and when, and what the console shows.
import vm from 'node:vm';
import { watchForCrash } from './worker.mjs';

/**
 * As much of Playwright's page as worker.mjs asks for. `documentOf(n)` describes the n-th document it loads:
 * `ready` (its worker gets ready), `guard` (a promise of what the page's own guard decides).
 */
export class StandInPage {
    #listeners = new Map();
    #documentOf;
    #document;
    #session = new Map();

    constructor(documentOf = () => ({ ready: true })) {
        this.#documentOf = documentOf;
        this.loads = 0;
        this.#open();
        watchForCrash(this);
    }

    on(event, listener) {
        this.#listeners.set(event, [...(this.#listeners.get(event) ?? []), listener]);
    }

    waitForEvent(event) {
        return new Promise(resolve => this.on(event, resolve));
    }

    /** The console shows this text. */
    says(text) {
        this.#emit('console', { text: () => text });
    }

    url() {
        return 'http://stand-in/walls';
    }

    async reload() {
        this.#open();
        this.#emit('load');
    }

    /** The page's guard notes its reload and reloads; what was asked of the old document is lost with it. */
    async reloadsItself() {
        this.#session.set('bw-sw-guard-reload', String(this.loads));
        await this.reload();
    }

    evaluate(fn, argument) {
        const { globals, gone } = this.#document;
        return Promise.race([vm.runInNewContext(`(${fn})`, globals)(argument), gone]);
    }

    #emit(event, value) {
        (this.#listeners.get(event) ?? []).forEach(listener => listener(value));
    }

    #open() {
        this.#document?.leave(new Error('Execution context was destroyed'));
        this.loads++;
        const { ready, guard } = this.#documentOf(this.loads);
        const { promise: gone, reject: leave } = Promise.withResolvers();
        gone.catch(() => {});
        this.#document = {
            gone,
            leave,
            globals: {
                navigator: {
                    serviceWorker: {
                        ready: ready ? Promise.resolve({}) : new Promise(() => {}),
                        controller: ready ? {} : null,
                        getRegistration: async () => undefined
                    }
                },
                window: { bwSwGuard: { first: guard ?? Promise.resolve('alive') } },
                sessionStorage: { getItem: key => this.#session.get(key) ?? null },
                setTimeout
            }
        };
    }
}

const TABLET = 'blocwerk-kiosk';
const MEMBER = '.AspNetCore.Cookies';
const FORM = '.AspNetCore.Antiforgery.stand-in';

/** A wall's tablet with its cookies, and the server's answers to the two steps of acting as a member (kiosk.mjs). */
export class StandInTablet extends StandInPage {
    #jar = new Map([[TABLET, 'the tablet']]);
    #forms = 0;
    #shown = null;

    /** Set by a test: runs right before the form is sent, once. */
    beforeForm = () => {};

    request = {
        post: async (url, { form }) => {
            const before = this.beforeForm;
            this.beforeForm = () => {};
            await before();
            const accepted = this.#jar.get(FORM) === form.__RequestVerificationToken;
            if (accepted) {
                this.#jar.set(MEMBER, form.userId);
            }
            return { ok: () => accepted };
        }
    };

    get member() {
        return this.#jar.get(MEMBER);
    }

    async goto(url) {
        if (url.startsWith('/kiosk/users/') && !this.#jar.has(FORM)) {
            this.#jar.set(FORM, `form ${++this.#forms}`);
        }
        this.#shown = this.#jar.get(FORM);
        await this.reload();
    }

    context() {
        return { cookies: async () => Array.from(this.#jar, ([name, value]) => ({ name, value })) };
    }

    locator() {
        const shown = this.#shown;
        const form = { first: () => form, waitFor: async () => {}, locator: () => form, inputValue: async () => shown };
        return form;
    }

    loseMember() {
        this.#jar.delete(MEMBER);
    }

    loseForm() {
        this.#jar.delete(FORM);
    }

    replaceForm() {
        this.#jar.set(FORM, 'another');
    }
}

/** Runs `step` and gives the beginnings of the lines it logged, up to the first colon. */
export async function loggedBy(step) {
    const lines = [];
    const log = console.log;
    console.log = text => lines.push(String(text).split(':')[0]);
    try {
        await step();
    } finally {
        console.log = log;
    }
    return lines;
}
