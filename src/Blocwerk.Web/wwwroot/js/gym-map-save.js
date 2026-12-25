/*
 * Stores the builder's draft: a while after the last change, one save at a time, the newest state wins. No DOM.
 * send(revision) answers { stored, revision, changedBy, changedAt, refused } and throws when the server is not reached;
 * tell(state, answer) hears 'saved', 'saving', 'retry', 'stale' (somebody else was first) and 'refused'.
 */
export class Saver {
    constructor({ send, revision, tell, wait = 800, again = 3000, limit = 10000 }) {
        Object.assign(this, { send, revision, tell, wait, again, limit, state: 'saved', dirty: false, sending: null, other: null, timer: 0 });
    }

    say(state, answer) {
        if (state !== this.state) {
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
        let answer;
        let late;
        try {
            const tooLate = new Promise((_, fail) => { late = setTimeout(fail, this.limit); });
            answer = await Promise.race([this.send(this.revision), tooLate]);
        } catch {
            this.dirty = true;
            this.say('retry');
            this.later(this.again);
            return;
        } finally {
            clearTimeout(late);
        }
        if (!answer.stored) {
            this.dirty = true;
            this.other = answer.refused ? null : answer;
            this.say(answer.refused ? 'refused' : 'stale', answer);
            return;
        }
        this.revision = answer.revision;
        if (this.dirty) {
            this.later(this.wait);
        } else {
            this.say('saved');
        }
    }

    /* Saves now; true when nothing is left to save. */
    async flush() {
        await this.save();
        await this.save();
        return !this.dirty;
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
        this.say('saved');
    }

    dispose() {
        clearTimeout(this.timer);
        this.dirty = false;
    }
}
