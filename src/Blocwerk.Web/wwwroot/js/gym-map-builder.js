/*
 * A gym's map as its people edit it (GymMapBuilder.razor): puts the draft on the canvas with its bars and cards, stores
 * it, and asks before something unsaved is left.
 */
import { Draft, toServer } from './gym-map-draft.js';
import { Build } from './gym-map-build.js';
import { BuildUi, WIDE } from './gym-map-build-ui.js';
import { Saver } from './gym-map-save.js';
import { Publishing } from './gym-map-publish.js';
import { Trace } from './gym-map-trace.js';
import { hold, letGo } from './leave-guard.js';

const QUESTION = 'Your last changes to the map are not saved. Leave anyway?';

export function mount(root, dotnet, loaded) {
    let ui = null;
    let saver = null;
    const draft = new Draft(loaded.document, { sections: loaded.sections, changed: () => saver.changed() });
    ui = new BuildUi(root, draft, matchMedia(WIDE));
    const leaving = { invokeMethodAsync: () => ui.mayLeave() };
    let held = false;
    saver = new Saver({
        revision: loaded.revision,
        content: () => toServer(draft),
        // A call made while the connection is down is not answered: that is known at once, without sending.
        send: async (revision, document, unanswered) => {
            const answer = await ui.pub.call('Save', document, revision, unanswered);
            if (answer.stored) {
                ui.pub.stored(answer.changes);
            }
            return answer;
        },
        tell: (state, answer) => {
            ui.saved(state, answer);
            if (held !== (state !== 'saved')) {
                held = !held;
                if (held) {
                    hold(leaving, QUESTION);
                } else {
                    letGo();
                }
            }
        },
    });
    const pub = new Publishing(ui, dotnet, loaded);
    const trace = new Trace(ui, pub, loaded.pictures);
    const whole = root.querySelector('[data-part="whole"]');
    const build = new Build({ root, canvas: root.querySelector('canvas'), lens: root.querySelector('[data-part="lens"]') }, draft, {
        answered: answer => ui.answered(answer),
        render: () => ui.render(),
        away: on => { whole.hidden = !on; },
        covered: () => ui.covered,
        shut: () => ui.escape(),
        escape: () => ui.escape(),
        under: id => trace.under(id),
    });
    Object.assign(ui, { build, saver, pub, trace, theirs: () => pub.call('Latest') });
    whole.addEventListener('click', () => build.fit());
    ui.saved('saved');
    ui.render();
    return {
        dispose() {
            saver.dispose();
            pub.dispose();
            build.dispose();
            if (held) {
                letGo();
            }
        },
    };
}
