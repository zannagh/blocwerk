/*
 * Stores the builder's draft: a while after the last change, one save at a time, the newest state wins. No DOM.
 * send(revision, content, unanswered) answers { stored, revision, changedBy, changedAt, refused } and throws when the server
 * is not reached; content() is what a save stores, unanswered what was sent before without an answer and may be stored.
 * tell(state, answer) hears 'saved', 'saving', 'retry', 'stale' (somebody else was first) and 'refused'.
 */
export class Saver {
    constructor({ send, revision, tell, content = () => null, wait = 800, again = 3000, limit = 10000 }) {
        Object.assign(this, { send, revision, tell, content, wait, again, limit, state: 'saved', dirty: false, sending: null, other: null, timer: 0 });
        Object.assign(this, { sent: new Set(), closed: false });
    }

    say(state, answer) {
        if (!this.closed && state !== this.state) {
            this.state = state;
            this.tell(state, answer);
        }
    }

    later(wait) {
        clearTimeout(this.timer);
        this.timer = setTimeout(() => this.save(), wait);
    }

    changed() {
        this.dirty = true;
        if (!this.other) {
            // While the server is out of reach the bar keeps saying so.
            if (this.state !== 'retry') {
                this.say('saving');
            }
            this.later(this.wait);
        }
    }

    save() {
        clearTimeout(this.timer);
        if (!this.sending && this.dirty && !this.other) {
            this.sending = this.store().finally(() => { this.sending = null; });
        }
        return this.sending ?? Promise.resolve();
    }

    async store() {
        this.dirty = false;
        const content = JSON.stringify(this.content());
        const unanswered = [...this.sent].map(s => JSON.parse(s));
        let answer;
        let late;
        try {
            const tooLate = new Promise((_, fail) => { late = setTimeout(fail, this.limit); });
            answer = await Promise.race([this.send(this.revision, JSON.parse(content), unanswered), tooLate]);
        } catch {
            // The page was left: nothing is tried again, and nobody is told.
            if (this.closed) {
                return;
            }
            this.remember(content);
            this.dirty = true;
            this.say('retry');
            this.later(this.again);
            return;
        } finally {
            clearTimeout(late);
        }
        if (this.closed) {
            return;
        }
        if (!answer.stored) {
            this.dirty = true;
            this.other = answer.refused ? null : answer;
            this.say(answer.refused ? 'refused' : 'stale', answer);
            return;
        }
        this.revision = answer.revision;
        this.sent.clear();
        if (this.dirty) {
            this.later(this.wait);
        } else {
            this.say('saved');
        }
    }

    /* Any of them may have arrived; the first one most likely, so it stays. */
    remember(content) {
        this.sent.add(content);
        if (this.sent.size > 8) {
            this.sent.delete([...this.sent][1]);
        }
    }

    /* Saves now; true when nothing is left to save. */
    async flush() {
        await this.save();
        await this.save();
        return !this.dirty;
    }

    /* Something else than a save heard that somebody was first. */
    behind(answer) {
        this.dirty = true;
        this.other = answer;
        this.say('stale', answer);
    }

    /* Over what the other one saved. */
    keepMine() {
        this.revision = this.other.revision;
        this.other = null;
        this.say('saving');
        return this.save();
    }

    /* The page shows the server's draft now. */
    adopt(revision) {
        clearTimeout(this.timer);
        Object.assign(this, { revision, other: null, dirty: false });
        this.sent.clear();
        this.say('saved');
    }

    dispose() {
        this.closed = true;
        clearTimeout(this.timer);
        this.dirty = false;
    }
}
